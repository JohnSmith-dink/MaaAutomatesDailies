"""Show at most one Windows alert per game day, instance and failure stage."""

from dataclasses import dataclass
import logging
import os
from pathlib import Path
import subprocess


@dataclass
class DailyAttempt:
    day: str
    instance: str = "unconfigured"
    stage: str = "Config"


def show_toast(kind, attempt):
    powershell = Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    script = Path(__file__).with_name("notify-daily.ps1")
    subprocess.run(
        [powershell, "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script,
         "-Kind", kind, "-GameDay", attempt.day, "-Stage", attempt.stage, "-Instance", attempt.instance],
        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
        creationflags=subprocess.CREATE_NO_WINDOW, timeout=15, check=True,
    )


def notification_folder(state, attempt):
    return state / "runs" / ("mumu-" + attempt.instance) / attempt.day / "notifications"


def notify_once(state, attempt, kind):
    # The runner holds its per-user run lock through delivery, including when
    # a second scheduled or manual attempt is already waiting to retry.
    event = "login" if kind == "Login" else "failed-" + attempt.stage
    marker = notification_folder(state, attempt) / (event + ".sent")
    try:
        if marker.is_file():
            return
    except OSError:
        # A broken state directory can itself be the reason the daily failed.
        pass
    try:
        show_toast(kind, attempt)
        marker.parent.mkdir(parents=True, exist_ok=True)
        marker.touch()
    except (OSError, KeyError, subprocess.SubprocessError) as exc:
        logging.getLogger("maa.daily").warning("Could not record or deliver the Windows notification: %s", exc)


def clear_resolved(state, attempt):
    # A retry can finish before the user reads the alert. Remove only this
    # instance/day group, without posting a recovery message.
    try:
        markers = list(notification_folder(state, attempt).glob("*.sent"))
        if markers:
            show_toast("Clear", attempt)
            for marker in markers:
                marker.unlink(missing_ok=True)
    except (OSError, KeyError, subprocess.SubprocessError) as exc:
        logging.getLogger("maa.daily").warning("Could not clear the earlier Windows notification: %s", exc)
