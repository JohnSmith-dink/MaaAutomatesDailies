"""Structured progress protocol (@@MAD) and active-run state for the GUI launcher."""

from contextlib import contextmanager
from datetime import datetime, timedelta, timezone
import json
import os
from pathlib import Path
import sys
import threading
import time

from maa_config import STATE_DIR

PREFIX = "@@MAD "
VALID_STEPS = ("maa", "mumu", "game", "login", "daily")
CST = timezone(timedelta(hours=8))


def gui_enabled():
    return os.environ.get("MAA_LAUNCHER_GUI") == "1"


def emit_event(payload, *, stream=None):
    """Emit one @@MAD JSON line when launched from the GUI."""
    if not gui_enabled():
        return
    target = sys.stderr if stream is None else stream
    if target is None:
        return
    try:
        line = PREFIX + json.dumps(payload, ensure_ascii=False, separators=(",", ":"))
        print(line, file=target, flush=True)
    except OSError:
        pass


def emit_progress(step, label, *, done=None, total=None, unit=None, index=None, count=None,
                  state_dir=None, persist=False, stream=None):
    if step not in VALID_STEPS:
        raise ValueError(f"Unknown progress step: {step}")
    payload = {"step": step, "label": label}
    if done is not None:
        payload["done"] = done
    if total is not None and total > 0:
        payload["total"] = total
    if unit:
        payload["unit"] = unit
    if index is not None:
        payload["index"] = index
    if count is not None and count > 0:
        payload["count"] = count
    if persist:
        write_active_run(payload, state_dir=state_dir)
    emit_event(payload, stream=stream)
    return payload


SETUP_ROW_STATES = ("busy", "wait", "user", "ok", "fail")


def emit_setup_row(row, state, note, *, pct=None, stream=None):
    """One line of a first-run status card (MAA / MuMu / game, emulator / game / login)."""
    if state not in SETUP_ROW_STATES:
        raise ValueError(f"Unknown setup row state: {state}")
    payload = {"event": "setup_row", "row": row, "state": state, "note": note}
    if pct is not None:
        payload["pct"] = max(0, min(100, int(pct)))
    emit_event(payload, stream=stream)
    return payload


def emit_error(stage, kind="failure", *, stream=None):
    payload = {"event": "error", "stage": stage or "Unknown", "kind": kind}
    emit_event(payload, stream=stream)
    return payload


def active_run_path(state_dir=None):
    return (Path(state_dir) if state_dir is not None else STATE_DIR) / "active_run.json"


def write_active_run(payload, *, state_dir=None):
    path = active_run_path(state_dir)
    try:
        path.parent.mkdir(parents=True, exist_ok=True)
        data = dict(payload, updated_at=datetime.now(CST).isoformat(timespec="seconds"))
        tmp = path.with_suffix(".tmp")
        tmp.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
        tmp.replace(path)
    except OSError:
        pass


def clear_active_run(*, state_dir=None):
    try:
        active_run_path(state_dir).unlink(missing_ok=True)
    except OSError:
        pass


def read_active_run(*, state_dir=None):
    path = active_run_path(state_dir)
    try:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        return data if isinstance(data, dict) else None
    except (OSError, ValueError):
        return None


@contextmanager
def heartbeat(step, label, *, interval=5.0, state_dir=None, persist=False):
    """Periodically re-emit a progress line during long blocking calls."""
    stop = threading.Event()
    emit_progress(step, label, state_dir=state_dir, persist=persist)

    def loop():
        start = time.monotonic()
        while not stop.wait(interval):
            elapsed = int(time.monotonic() - start)
            emit_progress(step, f"{label}（已等待 {elapsed} 秒）", state_dir=state_dir, persist=persist)

    worker = threading.Thread(target=loop, daemon=True)
    worker.start()
    try:
        yield
    finally:
        stop.set()
        worker.join(timeout=1.0)
