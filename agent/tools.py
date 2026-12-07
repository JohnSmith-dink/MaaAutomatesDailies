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


def build_action(tool, args=None):
    """Validate a tool call from the rules or the model and return an Action."""
    args = dict(args or {})
    if tool not in TOOL_NAMES:
        raise ToolError(f"没有「{tool}」这个功能。")
    if tool != "fight":
        if args:
            raise ToolError(f"{tool} 不需要参数。")
        summary = {"run_daily": "清日常", "get_status": "查看状态", "stop": "停止当前任务"}[tool]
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
