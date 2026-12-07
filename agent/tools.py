"""The assistant's tools. Rules and the language model can only pick one of these."""

from dataclasses import dataclass, field

from agent import guard
from agent.stages import StageError, normalize_stage


# JSON schemas for a tool-calling language model (used from M2 on).
TOOLS = [
    {
        "name": "run_daily",
        "description": "按 MAD 现有设置清一遍日常：基建、公招、信用商店、作战、领奖。今天已清过则不会重复。",
        "input_schema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "fight",
        "description": "单独刷一个关卡。times 不填表示刷到理智用完。默认不吃理智药、不碎源石。",
        "input_schema": {
            "type": "object",
            "properties": {
                "stage": {"type": "string", "description": "关卡代号，如 1-7、CE-6、LS-6"},
                "times": {"type": "integer", "minimum": 1, "maximum": guard.MAX_TIMES},
                "medicine": {"type": "integer", "minimum": 0, "maximum": guard.MAX_ITEMS,
                             "description": "最多使用的理智药数量，玩家明确要求才填"},
                "stone": {"type": "integer", "minimum": 0, "maximum": guard.MAX_ITEMS,
                          "description": "最多使用的源石数量，玩家明确要求才填"},
            },
            "required": ["stage"],
            "additionalProperties": False,
        },
    },
    {
        "name": "award",
        "description": "只领任务奖励（玩家在日常页选了的话也领邮件），一两分钟。",
        "input_schema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "rogue",
        "description": "打集成战略。没给的设置用玩家上次在启动器里选的。",
        "input_schema": {
            "type": "object",
            "properties": {
                "theme": {"type": "string", "enum": ["Phantom", "Mizuki", "Sami", "Sarkaz", "JieGarden", "BlackFlow"]},
                "mode": {"type": "integer", "enum": [0, 1, 4], "description": "0 刷等级，1 刷源石锭，4 凹开局"},
                "runs": {"type": "integer", "minimum": 1, "maximum": 99},
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "reclaim",
        "description": "在沙洲遗闻刷生息演算点数，到时间停。没给的设置用玩家上次在启动器里选的。",
        "input_schema": {
            "type": "object",
            "properties": {
                "mode": {"type": "integer", "enum": [0, 1], "description": "0 进出关卡，1 做道具"},
                "minutes": {"type": "integer", "enum": [60, 120, 240]},
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "get_status",
        "description": "查看今天日常是否完成、是否有任务在跑、定时设置和今天单独刷过的关卡。",
        "input_schema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "stop",
        "description": "停止当前正在运行的任务。",
        "input_schema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
]
TOOL_NAMES = {tool["name"] for tool in TOOLS}


class ToolError(ValueError):
    pass


@dataclass
class Action:
    tool: str
    args: dict = field(default_factory=dict)
    summary: str = ""
    needs_confirmation: bool = False
    confirmed: bool = False

    def command(self):
        """run_daily.py arguments for actions that start MAA, else None."""
        if self.tool == "run_daily":
            return ["run_daily.py"]
        if self.tool == "award":
            return ["run_daily.py", "--award"]
        if self.tool == "rogue":
            return ["run_daily.py", "--rogue", self.args["theme"], "--mode", str(self.args["mode"]),
                    "--runs", str(self.args["runs"])]
        if self.tool == "reclaim":
            return ["run_daily.py", "--reclaim", str(self.args["mode"]), "--minutes", str(self.args["minutes"])]
        if self.tool != "fight":
            return None
        if self.needs_confirmation and not self.confirmed:
            raise ToolError("这一步需要先确认。")
        args = ["run_daily.py", "--fight", self.args["stage"]]
        if self.args.get("times") is not None:
            args += ["--times", str(self.args["times"])]
        if self.args["medicine"]:
            args += ["--medicine", str(self.args["medicine"])]
        if self.args["stone"]:
            args += ["--stone", str(self.args["stone"])]
        if self.needs_confirmation:
            args.append("--confirm-sanity-items")
        return args


# Used when the launcher has no saved choice yet; the same defaults as its pages.
DEFAULT_CHOICES = {"rogue": {"theme": "JieGarden", "mode": 0, "runs": 5}, "reclaim": {"mode": 0, "minutes": 60}}


def _valid_choices(kind):
    import run_daily  # Only the constants; nothing runs here.

    if kind == "rogue":
        return {"theme": lambda v: v in run_daily.ROGUE_THEMES, "mode": lambda v: v in run_daily.ROGUE_MODES,
                "runs": lambda v: type(v) is int and 1 <= v <= run_daily.MAX_ROGUE_RUNS}
    return {"mode": lambda v: v in run_daily.RECLAIM_MODES, "minutes": lambda v: v in run_daily.RECLAIM_MINUTES}


def _play_action(tool, args, last):
    """集成战略 / 生息演算: what the player did not say comes from the launcher's last choice."""
    import run_daily

    checks = _valid_choices(tool)
    unknown = set(args) - set(checks)
    if unknown:
        raise ToolError("不支持这些设置：" + "、".join(sorted(unknown)))
    saved = last.get(tool) if isinstance(last, dict) and isinstance(last.get(tool), dict) else {}
    merged = dict(DEFAULT_CHOICES[tool])
    merged.update({k: v for k, v in saved.items() if k in checks and checks[k](v)})  # Skip broken saved values.
    merged.update(args)
    if tool == "rogue":
        try:
            run_daily.rogue_profile(merged["theme"], merged["mode"], merged["runs"])
        except ValueError as exc:
            raise ToolError(str(exc)) from exc
        summary = (f"集成战略（{run_daily.ROGUE_THEMES[merged['theme']]} · {run_daily.ROGUE_MODES[merged['mode']]}"
                   f" · {merged['runs']} 局）")
        return Action("rogue", merged, summary)
    if not checks["minutes"](merged["minutes"]):
        raise ToolError("生息演算只能刷 1、2 或 4 小时。")
    if not checks["mode"](merged["mode"]):
        raise ToolError("生息演算可以“进出关卡”或“做道具”。")
    summary = f"刷生息演算（{run_daily.RECLAIM_MODES[merged['mode']]} · {merged['minutes'] // 60} 小时）"
    return Action("reclaim", merged, summary)


def build_action(tool, args=None, last=None):
    """Validate a tool call from the rules or the model and return an Action.

    last: the launcher's saved choices, {"rogue": {...}, "reclaim": {...}}, for what was not said.
    """
    args = dict(args or {})
    if tool not in TOOL_NAMES:
        raise ToolError(f"没有「{tool}」这个功能。")
    if tool in ("rogue", "reclaim"):
        return _play_action(tool, args, last)
    if tool != "fight":
        if args:
            raise ToolError(f"{tool} 不需要参数。")
        summary = {"run_daily": "清日常", "award": "领奖励", "get_status": "查看状态", "stop": "停止当前任务"}[tool]
        return Action(tool, {}, summary)
    unknown = set(args) - {"stage", "times", "medicine", "stone"}
    if unknown:
        raise ToolError("刷图不支持这些设置：" + "、".join(sorted(unknown)))
    try:
        stage = normalize_stage(args.get("stage"))
    except StageError as exc:
        raise ToolError(str(exc)) from exc
    times = args.get("times")
    medicine = args.get("medicine") or 0
    stone = args.get("stone") or 0
    try:
        guard.check_counts(times, medicine, stone)
    except guard.GuardError as exc:
        raise ToolError(str(exc)) from exc
    clean = {"stage": stage, "times": times, "medicine": medicine, "stone": stone}
    summary = f"刷 {stage} " + (f"{times} 次" if times else "到理智用完")
    return Action("fight", clean, summary, needs_confirmation=guard.needs_confirmation(medicine, stone))
