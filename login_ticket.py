"""Bind a local login-resume token to the game day, installation and task profile."""

from contextlib import contextmanager
from datetime import date
import hashlib
import hmac
import json
import os
from pathlib import Path
import re
import secrets

from daily_notifications import DailyAttempt, notification_folder
from maa_config import Settings
from maa_run import PROFILE


TOKEN_FORMAT = re.compile(r"[0-9a-f]{32}")


def ticket_context(state: Path, day: str, settings: Settings):
    if not isinstance(day, str) or date.fromisoformat(day).isoformat() != day:
        raise ValueError("Invalid game day")
    if not re.fullmatch(r"[0-9]+", str(settings.instance)):
        raise ValueError("Invalid MuMu instance")
    instance = str(int(settings.instance))
    directories = []
    for path in (settings.maa_dir, settings.mumu_dir):
        if not path.is_absolute() or not path.is_dir():
            raise ValueError("Missing MAA or MuMu installation directory")
        directories.append(os.path.normcase(str(path.resolve(strict=True))))

    profile = PROFILE.resolve(strict=True)
    raw = profile.read_bytes()
    tasks = json.loads(raw.decode("utf-8-sig"))
    if not isinstance(tasks, dict) or next(iter(tasks), None) != "StartUp" or not all(
            isinstance(params, dict) for params in tasks.values()):
        raise ValueError("Invalid daily task profile")
    # MaaCore's checkpoint identifies the profile by its original bytes, including task order.
    identity = [day, instance, *directories, os.path.normcase(str(profile)), hashlib.sha256(raw).hexdigest()]
    fingerprint = hashlib.sha256(json.dumps(identity, separators=(",", ":")).encode("utf-8")).hexdigest()
    folder = notification_folder(state, DailyAttempt(day, instance))
    return folder / "login-ticket.json", fingerprint


@contextmanager
def ticket_lock(path, *, create):
    # Serialize writers and prevent replacement while another Windows reader has the JSON open.
    with path.with_suffix(".lock").open("a+b" if create else "rb") as lock:
        if os.name == "nt":
            import msvcrt
            lock.seek(0)
            msvcrt.locking(lock.fileno(), msvcrt.LK_LOCK, 1)
        else:
            import fcntl
            fcntl.flock(lock, fcntl.LOCK_EX)
        yield


def stored_token(path, identity):
    try:
        with path.open("rb") as stream:
            raw = stream.read(4097)
        if len(raw) > 4096:
            return None
        record = json.loads(raw)
    except (FileNotFoundError, ValueError, RecursionError):
        return None
    if not isinstance(record, dict) or record.get("identity") != identity:
        return None
    token = record.get("token")
    return token if isinstance(token, str) and TOKEN_FORMAT.fullmatch(token) else None


def issue_ticket(state: Path, day: str, settings: Settings) -> str:
    path, identity = ticket_context(state, day, settings)
    path.parent.mkdir(parents=True, exist_ok=True)
    with ticket_lock(path, create=True):
        token = stored_token(path, identity)
        if token is not None:
            return token
        token = secrets.token_hex(16)
        staging = path.with_suffix(".tmp")
        staging.unlink(missing_ok=True)
        try:
            with staging.open("xb") as temp:
                temp.write(json.dumps({"identity": identity, "token": token}).encode("ascii"))
                temp.flush()
                os.fsync(temp.fileno())
            os.replace(staging, path)
        finally:
            staging.unlink(missing_ok=True)
        return token


def valid_ticket(state: Path, day: str, settings: Settings, token: str) -> bool:
    if not isinstance(token, str) or not TOKEN_FORMAT.fullmatch(token):
        return False
    try:
        path, identity = ticket_context(state, day, settings)
        with ticket_lock(path, create=False):
            expected = stored_token(path, identity)
        return expected is not None and hmac.compare_digest(expected, token)
    except (OSError, ValueError, RuntimeError):
        return False
