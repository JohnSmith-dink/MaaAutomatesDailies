"""Unit tests for zero-dependency RSA PKCS#1 v1.5 manifest verification and mirror-first fallback."""

import base64
import hashlib
import math
import time
import unittest
from unittest import mock

import launcher_update
import maa_update
import mirror_manifest


def _make_test_rsa_key():
    # Two deterministic 1024-bit primes (product is 2048-bit) for fast pure-Python test signing.
    def is_probable_prime(n):
        if n < 2 or n % 2 == 0:
            return n == 2
        d, s = n - 1, 0
        while d % 2 == 0:
            d //= 2
            s += 1
        for a in (2, 3, 5, 7, 11, 13, 17):
            x = pow(a, d, n)
            if x == 1 or x == n - 1:
                continue
            for _ in range(s - 1):
                x = pow(x, 2, n)
                if x == n - 1:
                    break
            else:
                return False
        return True

    def next_prime(start):
        cand = start | 1
        while not is_probable_prime(cand):
            cand += 2
        return cand

    p = next_prime((1 << 1023) + 123456789)
    q = next_prime((1 << 1023) + 987654321)
    n = p * q
    phi = (p - 1) * (q - 1)
    e = 65537
    assert math.gcd(e, phi) == 1
    d = pow(e, -1, phi)
    return n, e, d


def _sign_pkcs1v15_sha256(payload, n, d):
    k = (n.bit_length() + 7) // 8
    msg = mirror_manifest.canonical_payload_bytes(payload)
    digest_info = mirror_manifest.SHA256_DIGEST_INFO_PREFIX + hashlib.sha256(msg).digest()
    ps = b"\xff" * (k - len(digest_info) - 3)
    em = b"\x00\x01" + ps + b"\x00" + digest_info
    sig_int = pow(int.from_bytes(em, "big"), d, n)
    return base64.b64encode(sig_int.to_bytes(k, "big")).decode("ascii")


class MirrorManifestVerificationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.n, cls.e, cls.d = _make_test_rsa_key()
        cls.keys = {"test-rsa-v1": {"n": format(cls.n, "x"), "e": cls.e}}

    def test_valid_signature_accepted_and_tampering_rejected(self):
        payload = {
            "generated_at": "2026-12-06T00:00:00Z",
            "launcher": {
                "version": "0.16.1",
                "installer_url": "https://mad.kalts.it/dl/mad/v0.16.1/MaaAutomatesDailies-windows-x64.exe",
                "installer_size": 12_000_000,
                "installer_sha256": "a" * 64,
            },
        }
        sig = _sign_pkcs1v15_sha256(payload, self.n, self.d)
        doc = {"payload": payload, "key_id": "test-rsa-v1", "signature": sig}

        verified = mirror_manifest.verify_manifest_document(doc, keys=self.keys)
        self.assertEqual(verified, payload)

        # Tamper payload -> must fail verification
        tampered = {"payload": dict(payload, generated_at="2099-01-01T00:00:00Z"), "key_id": "test-rsa-v1", "signature": sig}
        self.assertIsNone(mirror_manifest.verify_manifest_document(tampered, keys=self.keys))

        # Unknown key_id -> must fail verification
        wrong_key = {"payload": payload, "key_id": "unknown-key", "signature": sig}
        self.assertIsNone(mirror_manifest.verify_manifest_document(wrong_key, keys=self.keys))

    def test_trusted_mirror_url_validation(self):
        self.assertTrue(mirror_manifest.is_trusted_mirror_url("https://mad.kalts.it/dl/mad/v0.16.0/MaaAutomatesDailies-windows-x64.exe"))
        self.assertFalse(mirror_manifest.is_trusted_mirror_url("http://mad.kalts.it/dl/mad/v0.16.0/a.exe"))
        self.assertFalse(mirror_manifest.is_trusted_mirror_url("https://evil.example/dl/mad/a.exe"))
        self.assertFalse(mirror_manifest.is_trusted_mirror_url("https://mad.kalts.it/private/feedback/a.zip"))
        self.assertFalse(mirror_manifest.is_trusted_mirror_url("https://mad.kalts.it/dl/../private/a.zip"))

    def test_launcher_update_prefers_verified_mirror_and_skips_github(self):
        payload = {
            "launcher": {
                "version": "0.17.0",
                "installer_url": "https://mad.kalts.it/dl/mad/v0.17.0/MaaAutomatesDailies-windows-x64.exe",
                "installer_size": 12_150_000,
                "installer_sha256": "b" * 64,
            }
        }
        with mock.patch.object(launcher_update, "fetch_verified_manifest", return_value=payload), \
             mock.patch.object(launcher_update, "fetch") as gh_fetch:
            asset = launcher_update.newer_asset("0.16.0", time.monotonic() + 30)
        gh_fetch.assert_not_called()
        self.assertEqual(asset, ("0.17.0", payload["launcher"]["installer_url"], 12_150_000, "b" * 64))

        # Same or newer installed version -> returns None without hitting GitHub
        with mock.patch.object(launcher_update, "fetch_verified_manifest", return_value=payload), \
             mock.patch.object(launcher_update, "fetch") as gh_fetch2:
            self.assertIsNone(launcher_update.newer_asset("0.17.0", time.monotonic() + 30))
        gh_fetch2.assert_not_called()

    def test_maa_update_prefers_verified_mirror_with_github_fallback(self):
        payload = {
            "maa": {
                "tag": "v5.11.0",
                "name": "MAA-v5.11.0-win-x64.zip",
                "url": "https://mad.kalts.it/dl/maa/v5.11.0/MAA-v5.11.0-win-x64.zip",
                "size": 95_000_000,
                "sha256": "c" * 64,
            }
        }
        with mock.patch.object(maa_update, "fetch_verified_manifest", return_value=payload), \
             mock.patch.object(maa_update, "remote") as gh_remote:
            tag, asset = maa_update.release_info()
        gh_remote.assert_not_called()
        self.assertEqual(tag, "v5.11.0")
        self.assertEqual(asset["browser_download_url"], payload["maa"]["url"])
        self.assertIn("github.com/MaaAssistantArknights", asset["fallback_url"])
        self.assertEqual(asset["digest"], "sha256:" + "c" * 64)


if __name__ == "__main__":
    unittest.main()
