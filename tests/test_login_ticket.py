from concurrent.futures import ThreadPoolExecutor
from dataclasses import replace
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import login_ticket as tickets
from maa_config import Settings


class LoginTicketTests(unittest.TestCase):
    def setUp(self):
        workspace = tempfile.TemporaryDirectory()
        self.addCleanup(workspace.cleanup)
        self.root = Path(workspace.name)
        self.state = self.root / "state"
        self.day = "2026-11-29"
        self.settings = Settings(self.root / "maa", self.root / "mumu", "1")
        for folder in (self.settings.maa_dir, self.settings.mumu_dir, self.root / "other"):
            folder.mkdir()
        self.profile = self.root / "daily_tasks.json"
        self.profile.write_bytes(b'\xef\xbb\xbf{"StartUp":{},"Fight":{"stage":"1-7"}}')
        profile = patch.object(tickets, "PROFILE", self.profile)
        profile.start()
        self.addCleanup(profile.stop)

    def issue(self, settings=None):
        return tickets.issue_ticket(self.state, self.day, settings or self.settings)

    def valid(self, token, settings=None, day=None):
        return tickets.valid_ticket(self.state, day or self.day, settings or self.settings, token)

    def test_retry_reuses_token_for_the_same_device_and_resolved_paths(self):
        token = self.issue()
        self.assertRegex(token, r"^[0-9a-f]{32}$")
        equivalent = replace(self.settings, instance="01", maa_dir=self.settings.maa_dir / ".." / "maa")
        self.assertEqual(self.issue(equivalent), token)
        self.assertTrue(self.valid(token, equivalent))
        self.assertTrue((self.state / "runs/mumu-1" / self.day / "notifications/login-ticket.json").is_file())

    def test_changed_installation_profile_instance_and_day(self):
        token = self.issue()
        self.assertFalse(self.valid(token, day="2026-11-30"))
        self.assertFalse(self.valid(token, replace(self.settings, instance="2")))
        for field in ("maa_dir", "mumu_dir"):
            changed = replace(self.settings, **{field: self.root / "other"})
            self.assertFalse(self.valid(token, changed))
            rotated = self.issue(changed)
            self.assertNotEqual(rotated, token)
            self.assertTrue(self.valid(rotated, changed))
            self.assertFalse(self.valid(token))
            token = self.issue()
        # Byte identity follows the worker's checkpoint even for a JSON-only whitespace edit.
        self.profile.write_bytes(self.profile.read_bytes() + b"\n")
        self.assertFalse(self.valid(token))
        self.assertNotEqual(self.issue(), token)

    def test_missing_malformed_or_copied_record_cannot_resume(self):
        self.assertFalse(self.valid("1" * 32))
        self.assertFalse(self.state.exists())
        token = self.issue()
        for value in (None, "", "ab", "A" * 32, "g" * 32, token + "\n"):
            self.assertFalse(self.valid(value))
        for day in ("../2026-11-29", "2026-02-31", "20261129"):
            self.assertFalse(self.valid(token, day=day))
        record = next(self.state.rglob("login-ticket.json"))
        other = tickets.issue_ticket(self.state, "2026-11-30", self.settings)
        next_day = self.state / "runs/mumu-1/2026-11-30/notifications/login-ticket.json"
        next_day.write_bytes(record.read_bytes())
        self.assertFalse(self.valid(token, day="2026-11-30"))
        self.assertFalse(self.valid(other, day="2026-11-30"))
        record.write_bytes(b"{")
        self.assertFalse(self.valid(token))
        self.assertTrue(self.valid(self.issue()))
        self.profile.write_bytes(b'{"Fight":{}}')
        self.assertFalse(self.valid(token))
        with self.assertRaises(ValueError):
            self.issue()

    def test_failed_replacement_preserves_old_record_and_retry_recovers(self):
        token = self.issue()
        changed = replace(self.settings, mumu_dir=self.root / "other")
        with patch.object(tickets.os, "replace", side_effect=PermissionError("busy")), self.assertRaises(OSError):
            self.issue(changed)
        self.assertFalse(list(self.state.rglob("*.tmp")))
        self.assertTrue(self.valid(token))
        self.assertTrue(self.valid(self.issue(changed), changed))

    def test_concurrent_writers_return_the_same_ticket(self):
        with ThreadPoolExecutor(max_workers=3) as pool:
            results = list(pool.map(lambda _: self.issue(), range(3)))
        self.assertEqual(len(set(results)), 1)
        self.assertTrue(self.valid(results[0]))
