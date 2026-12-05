"""Per-instance daily history and read-only import of pre-v0.9 run records."""
from datetime import datetime, timedelta, timezone
import json
import logging
from pathlib import Path
import re
import subprocess
import sys
from xml.etree import ElementTree

from maa_config import STATE_DIR, load_config


CST = timezone(timedelta(hours=8))
STAGES = {"Config": "读取配置", "Maa": "更新 MAA", "Emulator": "启动或连接 MuMu",
          "Game": "更新或打开游戏", "StartUp": "唤醒游戏", "Tasks": "执行日常",
          "Recruit": "公招", "Infrast": "基建", "Fight": "作战", "Mall": "信用商店",
          "Award": "领奖", "Visit": "好友访问", "Resources": "核对游戏资源",
          "Shutdown": "关闭模拟器", "Home": "等待游戏首页", "Device": "模拟器连接恢复"}


def problem(stage, detail):
    for match, message in (
        ("player index not found", "MuMu 查询不到指定实例"),
        ("TouchModeNotAvailable", "MuMu 触控服务不可用"),
        ("ScreencapFailed", "MAA 无法读取模拟器画面"),
        ("failed to connect to the selected MuMu device", "MAA 未能连接到 MuMu"),
        ("rate limit exceeded", "GitHub 版本查询被限流"),
        ("did not finish booting", "MuMu 启动超时"),
        ("timeout", "等待设备或服务超时"),
    ):
        if match.lower() in detail.lower():
            return message
    return STAGES.get(stage, stage) + "失败，详见当日日志"


def record(state, attempt, text):
    if not attempt.instance.isdecimal():
        return
    folder = state / "runs" / ("mumu-" + attempt.instance) / attempt.day
    try:
        folder.mkdir(parents=True, exist_ok=True)
        with (folder / "history.jsonl").open("a", encoding="utf-8") as stream:
            stream.write(json.dumps([datetime.now(CST).isoformat(timespec="seconds"), text], ensure_ascii=False) + "\n")
    except OSError as exc:
        logging.getLogger("maa.daily").warning("Could not save run history: %s", exc)


def read_json(path):
    try:
        value = json.loads(path.read_text(encoding="utf-8-sig"))
        return value if isinstance(value, dict) else {}
    except (OSError, ValueError):
        return {}


def from_log(path):
    """Old global logs only qualify if one instance has state for that day."""
    events = []
    detail = []
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        stamp = re.match(r"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d),\d{3} (INFO|WARNING|ERROR) (.*)", line)
        if stamp:
            when, level, msg = stamp.groups()
            when = datetime.fromisoformat(when).astimezone(CST).strftime("%Y-%m-%d %H:%M:%S")
            if "Checking the official MAA stable release" in msg:
                events.append((when, "开始检查版本"))
                detail = []
            elif level == "ERROR" and "Daily run failed" in msg:
                stage = re.search(r"during (\w+)", msg)
                events.append((when, problem(stage[1] if stage else "Tasks", "\n".join(detail))))
            elif msg.startswith("START "):
                events.append((when, "开始" + STAGES.get(msg[6:], msg[6:])))
            elif "需要登录" in msg or "完成首次资源下载和账号登录" in msg:
                events.append((when, "等待登录"))
            elif "MuMu connection recovery:" in msg:
                events.append((when, "连接中断，正在恢复目标实例"))
            detail.append(msg)
        elif "player index not found" in line and events:
            events[-1] = (events[-1][0], "MuMu 查询不到指定实例")
    return events


def day_report(state, instance, day):
    folder = state / "runs" / ("mumu-" + instance) / day
    success = read_json(folder / "success.json")
    tasks = read_json(folder / "tasks.json")
    events = []
    journal = folder / "history.jsonl"
    if journal.is_file():
        for line in journal.read_text(encoding="utf-8", errors="replace").splitlines():
            try:
                stamp, text = json.loads(line)
                if isinstance(stamp, str) and isinstance(text, str):
                    events.append((stamp, text))
            except (TypeError, ValueError):
                continue
    log = state / "logs" / (day + ".log")
    if folder.is_dir() and log.is_file() and len(list((state / "runs").glob("mumu-*/" + day))) == 1:
        cutoff = events[0][0][:19].replace("T", " ") if events else None
        events = [(s, t) for s, t in from_log(log) if cutoff is None or s < cutoff] + events
    finished = success.get("finished_at")
    if finished:
        state_text = finished[11:19] + " 已完成日常"
        shutdown = success.get("shutdown_finished_at")
        if shutdown:
            state_text += "，" + shutdown[11:19] + " 已收尾"
        else:
            state_text += "，关停待确认"
    elif events:
        stamp, text = events[-1]
        state_text = stamp[11:19] + " " + text + "（未记录完成）"
    else:
        state_text = "暂无运行记录" if not tasks else "已有任务进度，整轮未完成"
    lines = [s[11:19] + "  " + t for s, t in events]
    done = tasks.get("completed") or success.get("completed")
    if done:
        lines.append("已完成：" + "、".join(STAGES.get(n, n) for n in done))
    return day + "  " + state_text, lines


def schedule_status(xml, app, now):
    if isinstance(xml, bytes):
        if xml.startswith((b"\xff\xfe", b"\xfe\xff")):
            xml = xml.decode("utf-16")
        elif b"\x00" in xml[:8]:
            xml = xml.decode("utf-16-le")
        else:
            try:
                xml = xml.decode("utf-8-sig")
            except UnicodeDecodeError:
                xml = xml.decode("oem")
    root = ElementTree.fromstring(xml)
    action = root.find("{*}Actions/{*}Exec")
    if action is None or Path(action.findtext("{*}WorkingDirectory") or "") != app:
        return ""
    if root.findtext("{*}Settings/{*}Enabled") == "false":
        return "每日计划已暂停"
    trigger = root.find("{*}Triggers/{*}CalendarTrigger")
    if trigger is None or trigger.find("{*}ScheduleByDay") is None:
        return ""
    if trigger.findtext("{*}Enabled") == "false":
        return "每日触发器已暂停"
    start = datetime.fromisoformat(trigger.findtext("{*}StartBoundary")).astimezone()
    now = now.astimezone()
    today = (now.astimezone(CST) - timedelta(hours=4)).date()
    # A 02:00 trigger belongs to the previous CN game day. Local Windows
    # time may also differ from Beijing time.
    for offset in (-1, 0, 1):
        date = now.date() + timedelta(days=offset)
        due = datetime.combine(date, start.time()).astimezone()
        if (due.astimezone(CST) - timedelta(hours=4)).date() == today and due.date() >= start.date():
            return ("未到计划时间 " if now < due else "已过计划时间 ") + due.strftime("%H:%M") + "（本地）"
    return ""


def registered_schedule(instance, now):
    try:
        if load_config().instance != instance:
            return ""
        result = subprocess.run(["schtasks.exe", "/query", "/tn", r"\MAA-Arknights-Daily", "/xml"],
                                capture_output=True, timeout=4, creationflags=subprocess.CREATE_NO_WINDOW)
        if result.returncode == 0:
            return schedule_status(result.stdout, Path(__file__).resolve().parent, now)
    except (OSError, ValueError, TypeError, ElementTree.ParseError, subprocess.TimeoutExpired):
        pass
    return ""


def report(state, instance, now, schedule=""):
    if not re.fullmatch(r"0|[1-9][0-9]*", instance):
        raise ValueError("实例编号无效")
    today = (now.astimezone(CST) - timedelta(hours=4)).date()
    reports = [day_report(state, instance, (today - timedelta(days=i)).isoformat()) for i in range(7)]
    if schedule:
        label, lines = reports[0]
        if "暂无运行记录" in label:
            label = label.replace("暂无运行记录", schedule + "，暂无运行记录")
        reports[0] = label, [schedule, *lines]
    return {"summary": reports[0][0], "report": "\n\n".join("\n".join([label, *lines]) for label, lines in reports)}


if __name__ == "__main__":
    now = datetime.now(CST)
    print(json.dumps(report(STATE_DIR, sys.argv[1], now, registered_schedule(sys.argv[1], now)), ensure_ascii=False))
