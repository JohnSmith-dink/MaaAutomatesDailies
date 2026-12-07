"""The 日常 page: task switches and parameters, a chosen stage, and one-off reward runs."""

import json
from pathlib import Path
import tempfile
import types
import unittest

import maa_config
import run_daily
import run_history

ROOT = Path(__file__).resolve().parents[1]
SHIPPED = json.loads((ROOT / "daily_tasks.json").read_text(encoding="utf-8-sig"))


class DailyOptionsTests(unittest.TestCase):
    def test_defaults_change_nothing(self):
        for options in (None, {}, {"infrast": True, "recruit": True, "fight": True, "mall": True, "award": True,
                                   "drones": SHIPPED["Infrast"]["drones"], "recruit_times": SHIPPED["Recruit"]["times"],
                                   "mall_buy": True, "award_mail": False}):
            tasks, modified = maa_config.apply_daily_options(SHIPPED, options)
            self.assertEqual(tasks, SHIPPED)
            self.assertFalse(modified)

    def test_switched_off_tasks_are_left_out(self):
        tasks, modified = maa_config.apply_daily_options(SHIPPED, {"recruit": False, "mall": False})
        self.assertTrue(modified)
        self.assertNotIn("Recruit", tasks)
        self.assertNotIn("Mall", tasks)
        self.assertEqual(next(iter(tasks)), "StartUp")
        self.assertIn("Recruit", SHIPPED)  # The shipped file is never touched.

    def test_parameters(self):
        tasks, _ = maa_config.apply_daily_options(SHIPPED, {"drones": "CombatRecord", "recruit_times": 1,
                                                            "mall_buy": False, "award_mail": True})
        self.assertEqual(tasks["Infrast"]["drones"], "CombatRecord")
        self.assertEqual(tasks["Recruit"]["times"], 1)
        self.assertFalse(tasks["Mall"]["shopping"])
        self.assertTrue(tasks["Award"]["mail"])

    def test_bad_values_are_ignored(self):
        tasks, modified = maa_config.apply_daily_options(SHIPPED, {"drones": "Everything", "recruit_times": 9,
                                                                   "fight": "no", "award_mail": "yes"})
        self.assertEqual(tasks, SHIPPED)
        self.assertFalse(modified)

    def test_fight_off_skips_the_fight_plan(self):
        tasks, plan, fallbacks, modified = maa_config.apply_fight_plan(
            SHIPPED, configured_plan="1-7", daily_options={"fight": False})
        self.assertNotIn("Fight", tasks)
        self.assertEqual(fallbacks, [])
        self.assertTrue(modified)

    def test_chosen_stage_plan(self):
        tasks, plan, fallbacks, _ = maa_config.apply_fight_plan(
            SHIPPED, configured_plan="stage", daily_options={"fight_stage": "ce-6"})
        self.assertEqual(plan, "stage")
        self.assertEqual(tasks["Fight"]["stage"], "CE-6")
        self.assertEqual(fallbacks, ["1-7"])

    def test_chosen_stage_plan_without_a_valid_stage_fights_the_last_stage(self):
        tasks, _, fallbacks, _ = maa_config.apply_fight_plan(
            SHIPPED, configured_plan="stage", daily_options={"fight_stage": "去刷钱"})
        self.assertEqual(tasks["Fight"]["stage"], "")
        self.assertEqual(fallbacks, ["1-7"])


class ConfigTests(unittest.TestCase):
    def write(self, extra):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        path = Path(tmp.name) / "config.local.json"
        data = {"maa_dir": tmp.name, "mumu_dir": tmp.name, "instance": 0}
        data.update(extra)
        path.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
        return path

    def test_daily_object_is_kept_as_canonical_json(self):
        settings = maa_config.load_config(self.write({"daily": {"mall": False, "fight_stage": "CE-6"},
                                                      "fight_plan": "stage"}))
        self.assertEqual(settings.fight_plan, "stage")
        self.assertEqual(settings.daily_options, '{"fight_stage":"CE-6","mall":false}')
        self.assertEqual(maa_config.parse_daily_options(settings), {"fight_stage": "CE-6", "mall": False})

    def test_no_daily_object(self):
        settings = maa_config.load_config(self.write({}))
        self.assertEqual(settings.daily_options, "")
        self.assertIsNone(maa_config.parse_daily_options(settings))


class OneOffTests(unittest.TestCase):
    def test_last_stage_fight(self):
        profile = run_daily.fight_profile("last")
        self.assertEqual(profile["Fight"]["stage"], "")

    def test_award_profile_follows_the_mail_choice(self):
        plain = types.SimpleNamespace(daily_options="")
        mail = types.SimpleNamespace(daily_options='{"award_mail":true}')
        self.assertEqual(run_daily.award_profile(plain), {"StartUp": {}, "Award": {"award": True}})
        self.assertEqual(run_daily.award_profile(mail)["Award"], {"award": True, "mail": True})

    def test_history_tells_reward_runs_from_fights(self):
        with tempfile.TemporaryDirectory() as tmp:
            day = Path(tmp) / "runs" / "mumu-0" / "2026-12-07" / "fights"
            for name, profile in (("100000", {"StartUp": {}, "Award": {"award": True}}),
                                  ("110000", {"StartUp": {}, "Fight": {"stage": "1-7"}})):
                (day / name).mkdir(parents=True)
                (day / name / "profile.json").write_text(json.dumps(profile), encoding="utf-8")
            kinds = [r["kind"] for r in run_history.fight_results(tmp, 0, "2026-12-07")]
        self.assertEqual(kinds, ["award", "fight"])


if __name__ == "__main__":
    unittest.main()
