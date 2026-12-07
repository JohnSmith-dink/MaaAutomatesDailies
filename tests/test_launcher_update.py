import hashlib
import io
import json
import os
from pathlib import Path
import tempfile
import time
import unittest
from unittest.mock import Mock, patch
from urllib.request import Request

import launcher_update as update


class LauncherUpdateTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.cache = Path(temp.name) / "launcher-updates"
        self.body = b"MZfixture"
        self.digest = hashlib.sha256(self.body).hexdigest()
        self.url = f"{update.RELEASES}/download/v0.6.1/{update.INSTALLER}"
        self.asset = {"name": update.INSTALLER, "size": len(self.body), "digest": "sha256:" + self.digest,
                      "state": "uploaded", "browser_download_url": self.url}
        self.release = {"tag_name": "v0.6.1", "html_url": f"{update.RELEASES}/tag/v0.6.1",
                        "draft": False, "prerelease": False, "assets": [self.asset]}
        self.downloads = 0
        opener = Mock()
        opener.open.side_effect = self.response
        # Keep the mirror manifest out of these tests: they cover the GitHub release path.
        for replacement in (patch.object(update, "CACHE", self.cache),
                            patch.object(update, "build_opener", return_value=opener),
                            patch.object(update, "fetch_verified_manifest", return_value=None)):
            replacement.start()
            self.addCleanup(replacement.stop)

    def response(self, request, timeout):
        if request.full_url == update.LATEST_API:
            body = json.dumps(self.release).encode()
        else:
            self.assertEqual(request.full_url, self.url)
            self.downloads += 1
            body = self.body
        stream = io.BytesIO(body)
        stream.status = 200
        stream.headers = {"Content-Length": str(len(body))}
        return stream

    def check(self, current="0.6.0"):
        return update.check_update(current, time.monotonic() + 10)

    def test_current_or_newer_version_skips_download(self):
        for current in ("0.6.1", "0.10.0"):
            with self.subTest(current=current):
                self.assertEqual(self.check(current), {})
        self.assertEqual(self.downloads, 0)

    def test_untrusted_release_metadata(self):
        for record, invalid in ((self.release, {"prerelease": True}), (self.release, {"draft": True}),
                                (self.asset, {"digest": None}),
                                (self.asset, {"browser_download_url": "https://example.org/app.exe"})):
            with self.subTest(invalid=invalid), patch.dict(record, invalid), self.assertRaises(ValueError):
                self.check()
        self.assertEqual(self.downloads, 0)

    def test_untrusted_redirect(self):
        target = "https://release-assets.githubusercontent.com.example.org/app.exe"
        with self.assertRaises(ValueError):
            update.GitHubRedirects().redirect_request(Request(self.url), None, 302, "", {}, target)

    @unittest.skipUnless(os.name == "nt", "Windows cache uses Windows file locking")
    def test_digest_failure_leaves_no_installer_or_partial(self):
        self.body = b"MZchanged"
        with self.assertRaises(ValueError):
            self.check()
        self.assertEqual(self.downloads, 1)
        self.assertFalse(list(self.cache.rglob("*.exe")))
        self.assertFalse(list(self.cache.rglob("*.part")))

    @unittest.skipUnless(os.name == "nt", "Windows cache uses Windows file locking")
    def test_stable_release_verifies_and_reuses_cache(self):
        path = self.cache / "v0.6.1" / update.INSTALLER
        expected = {"version": "0.6.1", "installer": str(path.resolve()), "sha256": self.digest}
        self.assertEqual(self.check(), expected)
        self.assertEqual(path.read_bytes(), self.body)
        self.assertEqual(self.check(), expected)
        self.assertEqual(self.downloads, 1)
        path.write_bytes(b"MZchanged")
        self.assertEqual(self.check(), expected)
        self.assertEqual(path.read_bytes(), self.body)
        self.assertEqual(self.downloads, 2)
