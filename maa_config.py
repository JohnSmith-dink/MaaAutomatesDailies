"""Machine-specific settings shared by the daily runner and the MAA updater."""

from dataclasses import dataclass
from datetime import date, datetime, timedelta, timezone
import hashlib
import json
import os
from pathlib import Path
import re


CONFIG_FILE = Path(__file__).with_name("config.local.json")
STATE_DIR = Path(os.environ.get("LOCALAPPDATA", Path.home() / "AppData/Local")) / "MAA-Daily"
CST = timezone(timedelta(hours=8))
VALID_FIGHT_PLANS = ("last", "resource", "1-7", "stage", "custom")
STAGE_PATTERN = re.compile(r"[A-Z0-9]{1,4}(?:-[A-Z0-9]{1,3}){1,2}")

# The 日常 page: which tasks run and the few parameters a player picks there.
# Defaults reproduce daily_tasks.json exactly, so an untouched config changes nothing.
DAILY_TASK_NAMES = {"infrast": "Infrast", "recruit": "Recruit", "fight": "Fight", "mall": "Mall", "award": "Award"}
DRONE_USES = ("Money", "CombatRecord", "_NotUse")


@dataclass(frozen=True)
class Settings:
    maa_dir: Path
    mumu_dir: Path
    instance: str  # MuMu's CLI options and JSON object keys use strings.
    fight_plan: str | None = None
    use_expiring_medicine: bool = False
    daily_options: str = ""  # Canonical JSON of the config's "daily" object; "" when absent.


def current_game_day(now=None):
    now = now or datetime.now(CST)
    return (now.astimezone(CST) - timedelta(hours=4)).date().isoformat()


def is_factory_default_fight(tasks):
    """Return True only when daily_tasks.json Fight matches the shipped defaults."""
    if not isinstance(tasks, dict):
        return False
    fight = tasks.get("Fight")
    if not isinstance(fight, dict):
        return False
    return (
        fight.get("stage") == "1-7"
        and fight.get("stone", 0) == 0
        and fight.get("medicine", 0) == 0
        and fight.get("medicine_expire_days", 0) == 0
    )


def resolve_fight_plan(configured_plan, tasks):
    """Resolve effective fight plan while preserving manually edited daily_tasks.json."""
    if isinstance(configured_plan, str):
        plan = configured_plan.strip().lower()
        if plan in VALID_FIGHT_PLANS:
            return plan
    return "last" if is_factory_default_fight(tasks) else "custom"


def fight_plan_stages(plan, day=None, stage=None):
    """Return (primary_stage, fallback_stages) for a built-in fight plan on the given game day."""
    if plan == "stage":
        if isinstance(stage, str) and STAGE_PATTERN.fullmatch(stage.strip().upper()):
            return stage.strip().upper(), ["1-7"]
        plan = "last"
    if plan == "last":
        return "", ["1-7"]
    if plan == "resource":
        day_str = day or current_game_day()
        weekday = date.fromisoformat(day_str).weekday()  # Mon=0 .. Sun=6
        if weekday in (1, 3, 5, 6):  # Tue, Thu, Sat, Sun: Cargo Escort open
            return "CE-6", ["LS-6", "1-7"]
        return "LS-6", ["1-7"]
    if plan == "1-7":
        return "1-7", []
    return None, []


def apply_daily_options(tasks, options):
    """Apply the 日常 page choices to a copy of tasks, returning (effective_tasks, modified)."""
    effective = {name: dict(params) for name, params in tasks.items()}
    if not isinstance(options, dict):
        return effective, False
    for key, name in DAILY_TASK_NAMES.items():
        if options.get(key) is False:
            effective.pop(name, None)
    infrast = effective.get("Infrast")
    if infrast is not None and options.get("drones") in DRONE_USES:
        infrast["drones"] = options["drones"]
    recruit = effective.get("Recruit")
    times = options.get("recruit_times")
    if recruit is not None and type(times) is int and 1 <= times <= 4:
        recruit["times"] = times
    mall = effective.get("Mall")
    if mall is not None and options.get("mall_buy") is False:
        mall["shopping"] = False
    award = effective.get("Award")
    if award is not None and options.get("award_mail") is True:
        award["mail"] = True
    return effective, effective != tasks


def apply_fight_plan(tasks, *, configured_plan=None, use_expiring_medicine=False, day=None, daily_options=None):
    """Apply 日常 options and the fight plan to a copy of tasks, returning (effective_tasks, plan, fallbacks, modified)."""
    effective, options_modified = apply_daily_options(tasks, daily_options)
    # Resolve against the file as shipped: switching tasks off is not a hand-edited Fight.
    plan = resolve_fight_plan(configured_plan, tasks)
    if plan == "custom" or "Fight" not in effective:
        return effective, plan, [], options_modified
    stage, fallbacks = fight_plan_stages(plan, day=day, stage=(daily_options or {}).get("fight_stage"))
    fight = dict(effective["Fight"])
    fight["stage"] = stage
    fight["stone"] = 0
    fight["medicine"] = 0
    fight["medicine_expire_days"] = 2 if use_expiring_medicine else 0
    fight.pop("expiring_medicine", None)
    effective["Fight"] = fight
    return effective, plan, fallbacks, True


def effective_profile_digest(profile_bytes, effective_tasks, fallback_stages=(), *, modified=False):
    """Compute SHA-256 digest covering the effective task payload (preserving legacy hash when unmodified)."""
    raw_digest = hashlib.sha256(profile_bytes).hexdigest()
    if not modified and not fallback_stages:
        return raw_digest
    payload = {
        "raw_sha256": raw_digest,
        "tasks": effective_tasks,
        "fallbacks": list(fallback_stages),
    }
    return hashlib.sha256(json.dumps(payload, ensure_ascii=False, separators=(",", ":")).encode("utf-8")).hexdigest()


def load_config(path=CONFIG_FILE):
    path = Path(path)
    try:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
    except FileNotFoundError as exc:
        raise ValueError(
            f"Missing {path.name}. Copy config.example.json to {path} and edit the three settings."
        ) from exc
    except (UnicodeDecodeError, json.JSONDecodeError) as exc:
        raise ValueError(f"Invalid UTF-8 JSON in {path}: {exc}") from exc
    if not isinstance(data, dict):
        raise ValueError(f"{path.name} must contain a JSON object.")

    def directory(key):
        value = data.get(key)
        if not isinstance(value, str) or not value.strip():
            raise ValueError(f"Set {key} to an absolute directory path in {path.name}.")
        location = Path(os.path.expandvars(value)).expanduser()
        if not location.is_absolute():
            raise ValueError(f"Set {key} to an absolute directory path in {path.name}.")
        return location.resolve()

    instance = data.get("instance")
    if type(instance) is not int or instance < 0:
        raise ValueError(f"Set instance to a non-negative integer in {path.name}.")
    raw_plan = data.get("fight_plan")
    fight_plan = None
    if isinstance(raw_plan, str) and raw_plan.strip().lower() in VALID_FIGHT_PLANS:
        fight_plan = raw_plan.strip().lower()
    use_expiring = data.get("use_expiring_medicine") is True
    daily = data.get("daily")
    options = json.dumps(daily, ensure_ascii=False, sort_keys=True, separators=(",", ":")) if isinstance(daily, dict) else ""
    return Settings(directory("maa_dir"), directory("mumu_dir"), str(instance), fight_plan, use_expiring, options)


def parse_daily_options(settings):
    """The parsed "daily" object of a Settings, or None."""
    return json.loads(settings.daily_options) if getattr(settings, "daily_options", "") else None
