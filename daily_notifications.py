"""Show at most one Windows alert per game day, instance and failure stage."""

from dataclasses import dataclass
import logging
import os
from pathlib import Path
import subprocess

from maa_config import Settings


@dataclass
class DailyAttempt:
    day: str
    instance: str = "unconfigured"
    stage: str = "Config"
    settings: Settings | None = None
    diagnostic: str = ""


def show_toast(kind, attempt, ticket=None, *, fallback_shown=False):
    powershell = Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    script = Path(__file__).with_name("notify-daily.ps1")
    subprocess.run(
        [powershell, "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script,
         "-Kind", kind, "-GameDay", attempt.day, "-Stage", attempt.stage, "-Instance", attempt.instance,
         *(["-Ticket", ticket] if ticket else []), *(["-FallbackShown"] if fallback_shown else [])],
        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
        creationflags=subprocess.CREATE_NO_WINDOW, timeout=15, check=True,
    )


def notification_folder(state, attempt):
    return state / "runs" / ("mumu-" + attempt.instance) / attempt.day / "notifications"


def notify_once(state, attempt, kind, ticket=None):
    # The runner holds its per-user run lock through delivery, including when
    # a second scheduled or manual attempt is already waiting to retry.
    event = "login" if kind == "Login" else "failed-" + attempt.stage
    marker = notification_folder(state, attempt) / (event + ".sent")
    delivered = None
    try:
        if marker.is_file():
            delivered = marker.read_text(encoding="ascii")
            if not ticket or delivered == ticket:
                return
    except (OSError, UnicodeError):
        # A broken state directory can itself be the reason the daily failed.
        pass
    try:
        content = ticket or ""
        if ticket:
            fallback = "manual:" + ticket
            try:
                if delivered == fallback:
                    show_toast(kind, attempt, ticket, fallback_shown=True)
                else:
                    show_toast(kind, attempt, ticket)
            except subprocess.CalledProcessError as exc:
                if exc.returncode != 4:
                    raise
                content = fallback
        else:
            show_toast(kind, attempt)
        marker.parent.mkdir(parents=True, exist_ok=True)
        marker.write_text(content, encoding="ascii")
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
