"""Local rules for the frequent requests. A match costs nothing and works offline."""

from dataclasses import dataclass, field
import re

from agent.stages import StageError, clean, find_stage


@dataclass
class Intent:
    tool: str
    args: dict = field(default_factory=dict)


@dataclass
class Reply:
    """A rule matched but the request needs a question back, or it is a help request."""
    text: str


HELP = ("我现在会做这几件事：\n"
        "· 清日常：说“帮我清日常”\n"
        "· 刷图：说“刷1-7用完理智”“CE-6 打3次”“刷狗粮”\n"
        "· 查状态：说“今天日常做完了吗”\n"
        "· 停止：说“停”\n"
        "默认不吃理智药、不碎源石；要用的话请直接说数量，比如“吃2瓶药刷1-7”，我会先让你确认。")

CN_DIGITS = {"零": 0, "〇": 0, "一": 1, "二": 2, "两": 2, "三": 3, "四": 4,
             "五": 5, "六": 6, "七": 7, "八": 8, "九": 9}
NUMBER = r"(\d{1,3}|[零〇一二两三四五六七八九十百]{1,4})"

STOP = re.compile(r"^(停|停止|停下|停下来|暂停|别刷了|不刷了|不要刷了|取消|stop)[!！。.~]*$|停止|别刷了|不刷了", re.I)
STATUS = re.compile(r"状态|做完了[吗没]|清完了[吗没]|完成了[吗没]|做了[吗没]|进度|怎么样了|还剩多少理智|剩多少理智|理智还剩|多少理智")
HELP_RE = re.compile(r"^(帮助|help|\?|？|你能做什么|你会什么|能做什么|怎么用)[?？!！。]*$", re.I)
DAILY = re.compile(r"日常|每日任务")
UNTIL_EMPTY = re.compile(r"用完理智|理智用完|清空理智|理智清空|刷完理智|理智刷完|清理智|刷空|全部理智|所有理智")
TIMES = re.compile(NUMBER + r"\s*(?:次|把|遍|轮|回)")
FIGHT_VERB = re.compile(r"刷|打|肝|跑|搓|作战")
NO_MEDICINE = re.compile(r"(?:不|别|不要|不用|不能)(?:吃|用|喝)?(?:理智)?药")
NO_STONE = re.compile(r"(?:不|别|不要|不用|不能)(?:碎|用|吃)?(?:源)?石")
MEDICINE = re.compile(r"(?:吃|用|喝|嗑)\s*" + NUMBER + r"?\s*(?:瓶|个|支)?\s*(?:理智)?药")
STONE = re.compile(r"(?:碎|用|吃|砸)\s*" + NUMBER + r"?\s*(?:颗|个|块)?\s*(?:源)?石")


def cn_number(text):
    """Parse 1-999 written as digits or as Chinese numerals."""
    if text.isdigit():
        return int(text)
    total, current = 0, 0
    for char in text:
        if char in CN_DIGITS:
            current = CN_DIGITS[char]
        elif char == "十":
            total += (current or 1) * 10
            current = 0
        elif char == "百":
            total += (current or 1) * 100
            current = 0
        else:
            raise ValueError(text)
    return total + current


def _count(pattern, text, negation):
    """None if not mentioned, 0 if refused, a number, or 'ask' when the amount is missing."""
    if negation.search(text):
        return 0
    match = pattern.search(text)
    if not match:
        return None
    if match.group(1) is None:
        return "ask"
    return cn_number(match.group(1))


def parse(text):
    """Return Intent, Reply, or None when no rule matches (then the model may try)."""
    text = clean(text).strip()
    if not text:
        return None
    if HELP_RE.match(text):
        return Reply(HELP)
    if STOP.search(text):
        return Intent("stop")
    if STATUS.search(text):
        return Intent("get_status")
    try:
        stage = find_stage(text)
    except StageError as exc:
        return Reply(str(exc))
    if stage is None:
        if DAILY.search(text):
            return Intent("run_daily")
        return None
    if DAILY.search(text):
        return Reply("一次只做一件事：先说“清日常”，完成后再说“刷" + stage + "”。")
    if not (FIGHT_VERB.search(text) or UNTIL_EMPTY.search(text) or TIMES.search(text)
            or len(text) <= len(stage) + 2):
        return None
    args = {"stage": stage}
    times = TIMES.search(text)
    if times and not UNTIL_EMPTY.search(text):
        args["times"] = cn_number(times.group(1))
    medicine = _count(MEDICINE, text, NO_MEDICINE)
    stone = _count(STONE, text, NO_STONE)
    if medicine == "ask":
        return Reply("要吃几瓶理智药？请直接说数量，比如“吃2瓶药刷" + stage + "”。")
    if stone == "ask":
        return Reply("要碎几颗源石？请直接说数量，比如“碎1颗石头刷" + stage + "”。")
    if medicine:
        args["medicine"] = medicine
    if stone:
        args["stone"] = stone
    return Intent("fight", args)
