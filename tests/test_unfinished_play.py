"""A stopped 集成战略 / 生息演算 run must not leave the next run stuck inside it, and a stop is never 做完了."""

import json
from pathlib import Path
import tempfile
import types
import unittest
from unittest.mock import patch

import run_daily

ROOT = Path(__file__).resolve().parents[1]


class UnfinishedPlayTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.state = Path(self.tmp.name)
        patcher = patch.object(run_daily, "STATE", self.state)
        patcher.start()
        self.addCleanup(patcher.stop)
        self.addCleanup(self.tmp.cleanup)
        self.marker = self.state / run_daily.UNFINISHED_PLAY

    def test_only_rogue_and_reclaim_are_marked(self):
        self.assertFalse(run_daily.mark_unfinished_play({"StartUp": {}, "Fight": {"stage": "1-7"}}))
        self.assertFalse(self.marker.exists())
        self.assertTrue(run_daily.mark_unfinished_play(run_daily.rogue_profile("BlackFlow", 0, 20)))
        self.assertEqual(json.loads(self.marker.read_text(encoding="utf-8"))["play"], "集成战略")
        self.assertTrue(run_daily.mark_unfinished_play(run_daily.reclaim_profile(0)))
        self.assertEqual(json.loads(self.marker.read_text(encoding="utf-8"))["play"], "生息演算")
        run_daily.clear_unfinished_play()
        run_daily.clear_unfinished_play()  # Already gone: no error.
        self.assertFalse(self.marker.exists())

    def test_next_run_reopens_the_game_once(self):
        run_daily.mark_unfinished_play(run_daily.rogue_profile("BlackFlow", 0, 20))
        notes = []
        with patch.object(run_daily, "adb_command") as adb:
            self.assertTrue(run_daily.leave_unfinished_play("adb", "127.0.0.1:16416", notes.append))
            adb.assert_called_once_with("adb", "127.0.0.1:16416", "shell", "am", "force-stop", run_daily.PACKAGE)
            self.assertFalse(self.marker.exists())
            self.assertEqual(notes, ["上次集成战略没打完，先重开游戏回到首页"])
            self.assertFalse(run_daily.leave_unfinished_play("adb", "127.0.0.1:16416", notes.append))
            adb.assert_called_once()

    def test_a_broken_marker_still_reopens_the_game(self):
        self.marker.write_text("not json", encoding="utf-8")
        with patch.object(run_daily, "adb_command") as adb:
            self.assertTrue(run_daily.leave_unfinished_play("adb", "s", lambda text: None))
            adb.assert_called_once()
        self.assertFalse(self.marker.exists())

    def oneoff(self, profile, complete):
        attempt = types.SimpleNamespace(settings=types.SimpleNamespace(instance=1, maa_dir="maa"),
                                        day="2026-12-09", stage=None)

        def fake_maa(script, args, attempt, note=None):
            checkpoint = Path(args[args.index("--checkpoint") + 1])
            checkpoint.write_text(json.dumps({"completed": ["StartUp"], "queue_complete": complete}), encoding="utf-8")

        with patch.object(run_daily, "prepare_device", return_value=("adb", "s", {}, False)), \
             patch.object(run_daily, "emit_progress"), \
             patch.object(run_daily, "run_module", side_effect=fake_maa):
            return run_daily.run_oneoff(profile, "开始", "正在打", attempt)

    def test_an_unfinished_rogue_run_keeps_the_marker(self):
        with self.assertRaises(RuntimeError):
            self.oneoff(run_daily.rogue_profile("BlackFlow", 0, 20), False)
        self.assertTrue(self.marker.exists())

    def test_a_finished_rogue_run_clears_the_marker(self):
        self.oneoff(run_daily.rogue_profile("BlackFlow", 0, 20), True)
        self.assertFalse(self.marker.exists())

    def test_a_fight_leaves_an_older_marker_alone(self):
        self.marker.write_text(json.dumps({"play": "集成战略"}), encoding="utf-8")
        self.oneoff({"StartUp": {}, "Fight": {"stage": "1-7"}}, True)
        self.assertTrue(self.marker.exists())

    def test_prepare_device_checks_the_marker_before_opening_the_game(self):
        source = (ROOT / "run_daily.py").read_text(encoding="utf-8")
        body = source[source.index("def prepare_device"):source.index("def run(check")]
        self.assertLess(body.index("leave_unfinished_play(adb, serial, note)"), body.index("open_game(adb, serial)"))


class StopIsNotDoneTests(unittest.TestCase):
    def test_command_reports_a_stop_before_reading_the_exit_code(self):
        source = (ROOT / "windows" / "LauncherWindow.cs").read_text(encoding="utf-8")
        self.assertIn("private const int StoppedExit = -1;", source)
        stop = source.index('if (stopping) throw new CommandFailed(StoppedExit, "已停止。");')
        self.assertLess(stop, source.index("if (process.ExitCode != 0)", stop))


if __name__ == "__main__":
    unittest.main()
