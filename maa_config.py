"""Machine-specific settings shared by the daily runner and the MAA updater."""

from dataclasses import dataclass
import json
import os
from pathlib import Path


CONFIG_FILE = Path(__file__).with_name("config.local.json")
STATE_DIR = Path(os.environ.get("LOCALAPPDATA", Path.home() / "AppData/Local")) / "MAA-Daily"


@dataclass(frozen=True)
class Settings:
    maa_dir: Path
    mumu_dir: Path
    instance: str  # MuMu's CLI options and JSON object keys use strings.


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
    return Settings(directory("maa_dir"), directory("mumu_dir"), str(instance))
