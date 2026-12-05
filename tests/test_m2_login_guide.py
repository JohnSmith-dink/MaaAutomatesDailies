import contextlib
import io
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

import mad_progress
import run_daily
from daily_notifications import DailyAttempt
from maa_config import Settings


class WaitLoginTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.state = Path(self.tmp.name)
        self.settings = Settings(self.state / "maa", self.state / "mumu", "0")
        self.probe_file = self.state / "login.sig"

    def tearDown(self):
        self.tmp.cleanup()

    def _collect_events(self, stderr_text):
        events = []
        for line in stderr_text.splitlines():
            if line.startswith(mad_progress.PREFIX):
                events.append(json.loads(line[len(mad_progress.PREFIX):]))
        return events

    def test_wait_login_confirms_after_two_consecutive_hits_and_resumes(self):
        attempt = DailyAttempt("2026-06-01")
        probe_results = iter([False, True, False, True, True])
        stderr = io.StringIO()

        now = {"t": 100.0}

        def fake_sleep(dt):
            now["t"] += max(dt, 0.25)

        with mock.patch.dict(os.environ, {"MAA_LAUNCHER_GUI": "1"}, clear=False), \
             mock.patch.object(sys, "stderr", stderr), \
             mock.patch.object(run_daily, "STATE", self.state), \
             mock.patch.object(run_daily, "load_config", return_value=self.settings), \
             mock.patch.object(run_daily, "start_emulator", return_value=(Path("adb.exe"), "127.0.0.1:16384")) as start_em, \
             mock.patch.object(run_daily, "mumu_command") as mumu_cmd, \
             mock.patch.object(run_daily, "bring_game_to_front") as bring_front, \
             mock.patch.object(run_daily, "probe_home", side_effect=lambda *a: next(probe_results)), \
             mock.patch.object(run_daily, "run") as run_fn, \
             mock.patch.object(run_daily.time, "monotonic", side_effect=lambda: now["t"]), \
             mock.patch.object(run_daily.time, "sleep", side_effect=fake_sleep):
            run_daily.wait_login(attempt, self.probe_file)

        start_em.assert_called_once_with(self.settings)
        mumu_cmd.assert_called_once_with(self.settings.mumu_dir, "control", "-v", "0", "show_window")
        bring_front.assert_called_once_with(Path("adb.exe"), "127.0.0.1:16384")
        run_fn.assert_called_once_with(False, attempt)

        events = self._collect_events(stderr.getvalue())
        event_names = [e.get("event") for e in events if "event" in e]
        self.assertIn("login_wait", event_names)
        self.assertIn("login_confirmed", event_names)
        phases = [e.get("phase") for e in events if e.get("event") == "login_wait"]
        self.assertEqual(phases, ["opening", "waiting"])

    def test_manual_probe_miss_emits_feedback_and_cancel_exits(self):
        attempt = DailyAttempt("2026-06-01")
        stderr = io.StringIO()
        calls = {"n": 0}

        def fake_probe(*_args):
            calls["n"] += 1
            if calls["n"] == 1:
                self.probe_file.write_text("probe", encoding="utf-8")
            elif calls["n"] == 2:
                self.probe_file.write_text("cancel", encoding="utf-8")
            return False

        with mock.patch.dict(os.environ, {"MAA_LAUNCHER_GUI": "1"}, clear=False), \
             mock.patch.object(sys, "stderr", stderr), \
             mock.patch.object(run_daily, "STATE", self.state), \
             mock.patch.object(run_daily, "load_config", return_value=self.settings), \
             mock.patch.object(run_daily, "start_emulator", return_value=(Path("adb.exe"), "127.0.0.1:16384")), \
             mock.patch.object(run_daily, "mumu_command"), \
             mock.patch.object(run_daily, "bring_game_to_front"), \
             mock.patch.object(run_daily, "probe_home", side_effect=fake_probe), \
             mock.patch.object(run_daily.time, "sleep"):
            with self.assertRaises(run_daily.LoginRequired):
                run_daily.wait_login(attempt, self.probe_file)

        events = self._collect_events(stderr.getvalue())
        manual_misses = [e for e in events if e.get("event") == "login_probe" and e.get("manual") and not e.get("matched")]
        self.assertEqual(len(manual_misses), 1)
        self.assertFalse(self.probe_file.exists())

    def test_wait_login_timeout_raises_login_required(self):
        attempt = DailyAttempt("2026-06-01")
        now = {"t": 100.0}

        def fake_monotonic():
            return now["t"]

        def fake_sleep(dt):
            now["t"] += max(dt, 1000.0)

        with mock.patch.dict(os.environ, {"MAA_LAUNCHER_GUI": "1"}, clear=False), \
             mock.patch.object(run_daily, "STATE", self.state), \
             mock.patch.object(run_daily, "LOGIN_WAIT_SECONDS", 1800), \
             mock.patch.object(run_daily, "load_config", return_value=self.settings), \
             mock.patch.object(run_daily, "start_emulator", return_value=(Path("adb.exe"), "127.0.0.1:16384")), \
             mock.patch.object(run_daily, "mumu_command"), \
             mock.patch.object(run_daily, "bring_game_to_front"), \
             mock.patch.object(run_daily, "probe_home", return_value=False), \
             mock.patch.object(run_daily.time, "monotonic", side_effect=fake_monotonic), \
             mock.patch.object(run_daily.time, "sleep", side_effect=fake_sleep):
            with self.assertRaises(run_daily.LoginRequired):
                run_daily.wait_login(attempt, self.probe_file)

    def test_gui_login_required_skips_windows_toast_but_scheduled_keeps_it(self):
        @contextlib.contextmanager
        def noop_lock():
            yield

        # 1. GUI run: should NOT call notify_once on LoginRequired
        with mock.patch.dict(os.environ, {"MAA_LAUNCHER_GUI": "1"}, clear=False), \
             mock.patch.object(sys, "argv", ["run_daily.py"]), \
             mock.patch.object(run_daily, "STATE", self.state), \
             mock.patch.object(run_daily, "configure_logging"), \
             mock.patch.object(run_daily, "single_run", side_effect=noop_lock), \
             mock.patch.object(run_daily, "run", side_effect=run_daily.LoginRequired("need login")), \
             mock.patch.object(run_daily, "record"), \
             mock.patch.object(run_daily, "record_failure"), \
             mock.patch.object(run_daily, "notify_once") as notify_gui:
            code = run_daily.main(installed=True)
        self.assertEqual(code, 3)
        notify_gui.assert_not_called()

        # 2. Scheduled run (no MAA_LAUNCHER_GUI): MUST still call notify_once
        env = dict(os.environ)
        env.pop("MAA_LAUNCHER_GUI", None)
        with mock.patch.dict(os.environ, env, clear=True), \
             mock.patch.object(sys, "argv", ["run_daily.py"]), \
             mock.patch.object(run_daily, "STATE", self.state), \
             mock.patch.object(run_daily, "configure_logging"), \
             mock.patch.object(run_daily, "single_run", side_effect=noop_lock), \
             mock.patch.object(run_daily, "run", side_effect=run_daily.LoginRequired("need login")), \
             mock.patch.object(run_daily, "record"), \
             mock.patch.object(run_daily, "record_failure"), \
             mock.patch.object(run_daily, "notify_once") as notify_sched:
            code = run_daily.main(installed=True)
        self.assertEqual(code, 3)
        notify_sched.assert_called_once()
        self.assertEqual(notify_sched.call_args[0][2], "Login")


if __name__ == "__main__":
    unittest.main()
