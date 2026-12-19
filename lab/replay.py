"""Replay the anonymous routing policy of a RouteDeck.PolicyTrial/1 sample."""
import argparse
from dataclasses import dataclass
import json
from pathlib import Path
import re
import sys
from typing import Dict, Tuple

# Import the generator without creating a bytecode cache on disk.
_write_bytecode = sys.dont_write_bytecode
try:
    sys.dont_write_bytecode = True
    if __package__:
        from . import kernel_lab
    else:
        import kernel_lab
finally:
    sys.dont_write_bytecode = _write_bytecode

SCHEMA = "RouteDeck.PolicyTrial/1"
MAX_BYTES = 16384
MAX_SLOTS = 80
FALLBACKS = ("DIRECT", "PROXY")
TARGETS = FALLBACKS + ("REJECT",)
CORE = ((1, "PROXY"), (2, "PROXY"), (3, "PROXY"))
Rule = Tuple[int, str]


@dataclass(frozen=True)
class Policy:
    fallback: str
    rules: Tuple[Rule, ...]


@dataclass(frozen=True)
class Trial:
    before: Policy
    after: Policy
    expected: Tuple[Rule, ...]
    slots: int


def refuse(message):
    raise kernel_lab.Refused(message)


def require_fields(obj, fields, label):
    if type(obj) is not dict or set(obj) != fields:
        refuse(f"{label} 字段无效。")


def read_rules(items, minimum, maximum, label):
    if type(items) is not list or not minimum <= len(items) <= maximum:
        refuse(f"{label} 必须包含 {minimum} 至 {maximum} 项。")
    rules = []
    seen = set()
    for item in items:
        require_fields(item, {"slot", "target"}, label)
        slot, target = item["slot"], item["target"]
        if type(slot) is not int or not 1 <= slot <= MAX_SLOTS or slot in seen:
            refuse(f"{label} 槽位无效或重复。")
        if target not in TARGETS:
            refuse(f"{label} 目标无效。")
        seen.add(slot)
        rules.append((slot, target))
    return tuple(rules)


def read_policy(obj, label):
    require_fields(obj, {"fallback", "rules"}, label)
    if obj["fallback"] not in FALLBACKS:
        refuse(f"{label} 回退目标无效。")
    return Policy(obj["fallback"], read_rules(obj["rules"], 0, 32, label + ".rules"))


def parse(raw, *, allow_demo=False):
    if len(raw) > MAX_BYTES:
        refuse(f"样本超过 {MAX_BYTES} 字节。")
    try:
        obj = json.loads(raw.decode("utf-8-sig"), object_pairs_hook=kernel_lab.unique)
    except kernel_lab.Refused:
        raise
    except (ValueError, RecursionError):
        refuse("样本不是有效的 UTF-8 JSON。")
    require_fields(obj, {"schema", "source", "before", "after", "expected"}, "PolicyTrial/1")
    if obj["schema"] != SCHEMA or obj["source"] not in ("desktop", "demo"):
        refuse("样本版本或来源无效。")
    if obj["source"] == "demo" and not allow_demo:
        refuse("使用 --allow-demo 才可回放演示样本。")
    before = read_policy(obj["before"], "before")
    after = read_policy(obj["after"], "after")
    expected = read_rules(obj["expected"], 3, 16, "expected")
    if expected[:3] != CORE:
        refuse("expected 的前三项必须依次为槽位 1、2、3，目标均为 PROXY。")
    slots = {slot for slot, _ in before.rules + after.rules + expected}
    if slots != set(range(1, len(slots) + 1)):
        refuse("三个列表的槽位并集必须从 1 开始连续编号。")
    return Trial(before, after, expected, len(slots))


def synthesize(policy: Policy) -> Dict[str, bytes]:
    case = dict(schema=kernel_lab.SCHEMA, fallback=policy.fallback,
                targets=[target for _, target in policy.rules])
    configs = kernel_lab.configs(json.dumps(case).encode("ascii"))

    def rename(match):
        index = int(match[1])
        if not 1 <= index <= len(policy.rules):
            refuse("生成的配置包含无法映射的匿名规则。")
        return f"rd{policy.rules[index - 1][0]:03d}.exe".encode("ascii")

    return {engine: re.sub(rb"\brd([0-9]{3})\.exe\b", rename, data)
            for engine, data in configs.items()}


def sing_box_policy(data: bytes) -> Policy:
    try:
        config = json.loads(data.decode("ascii"), object_pairs_hook=kernel_lab.unique)
    except (ValueError, RecursionError):
        refuse("生成的 sing-box JSON 无效。")
    require_fields(config, {"log", "outbounds", "route"}, "sing-box")
    if (type(config["log"]) is not dict or set(config["log"]) != {"disabled"}
            or config["log"]["disabled"] is not True or config["outbounds"] != [
                {"type": "direct", "tag": "DIRECT"}, {"type": "direct", "tag": "PROXY"}
            ]):
        refuse("sing-box 合成出站或日志设置无效。")
    route = config["route"]
    require_fields(route, {"rules", "final"}, "sing-box route")
    if route["final"] not in FALLBACKS or type(route["rules"]) is not list:
        refuse("sing-box 路由或回退无效。")
    rules = []
    for rule in route["rules"]:
        if type(rule) is not dict:
            refuse("sing-box 规则无效。")
        action = rule.get("action")
        if action == "reject" and set(rule) == {"process_name", "action"}:
            target = "REJECT"
        elif (action == "route" and set(rule) == {"process_name", "action", "outbound"}
              and rule["outbound"] in FALLBACKS):
            target = rule["outbound"]
        else:
            refuse("sing-box 路由动作无效。")
        names = rule["process_name"]
        match = (re.fullmatch(r"rd([0-9]{3})\.exe", names[0])
                 if type(names) is list and len(names) == 1 and type(names[0]) is str else None)
        if match is None:
            refuse("sing-box 匿名进程名称无效。")
        rules.append((int(match[1]), target))
    return Policy(route["final"], tuple(rules))


def mihomo_policy(data: bytes) -> Policy:
    header = (
        b"mode: rule\nproxy-groups:\n  - name: PROXY\n    type: select\n"
        b"    proxies:\n      - DIRECT\nrules:\n"
    )
    if not data.startswith(header):
        refuse("mihomo 合成配置头无效。")
    lines = data[len(header):].split(b"\n")
    if len(lines) < 2 or lines[-1]:
        refuse("mihomo 规则区无效。")
    final = re.fullmatch(rb"  - MATCH,(DIRECT|PROXY)", lines[-2])
    if final is None:
        refuse("mihomo 必须以唯一的 MATCH 回退结束。")
    rules = []
    for line in lines[:-2]:
        match = re.fullmatch(rb"  - PROCESS-NAME,rd([0-9]{3})\.exe,(DIRECT|PROXY|REJECT)", line)
        if match is None:
            refuse("mihomo 匿名进程规则无效。")
        rules.append((int(match[1]), match[2].decode("ascii")))
    return Policy(final[1].decode("ascii"), tuple(rules))


def round_trip(policy: Policy) -> Dict[str, bytes]:
    configs = synthesize(policy)
    for engine, validate in (("sing-box", sing_box_policy), ("mihomo", mihomo_policy)):
        if engine not in configs or validate(configs[engine]) != policy:
            refuse(f"{engine} 静态往返结果与输入策略不一致。")
    return configs


def report(trial, *, show=False, engine=None, image=None):
    configs = [(stage, round_trip(getattr(trial, stage))) for stage in ("before", "after")]
    print("sing-box 和 mihomo 的 before / after 合成配置均通过静态往返校验。")
    slots = range(1, trial.slots + 1)
    before_rules, after_rules = dict(trial.before.rules), dict(trial.after.rules)
    before_targets = {slot: before_rules.get(slot, trial.before.fallback) for slot in slots}
    after_targets = {slot: after_rules.get(slot, trial.after.fallback) for slot in slots}
    changes = sum(before_targets[slot] != after_targets[slot] for slot in slots)
    print(f"前后目标变化 {changes}/{trial.slots} 个槽位。")
    for stage, policy, rules in (
        ("before", trial.before, before_rules), ("after", trial.after, after_rules)
    ):
        hits = [str(slot) for slot in slots if slot not in rules]
        print(f"{stage} 回退命中 {len(hits)} 个槽位（{policy.fallback}）", end="")
        print("，槽位 " + "、".join(hits) + "。" if hits else "。")
    failures = [(slot, target) for slot, target in trial.expected if after_targets[slot] != target]
    print(f"after 期望不符 {len(failures)}/{len(trial.expected)} 项。")
    for slot, target in failures:
        print(f"槽位 {slot} 期望 {target}，实际 {after_targets[slot]}。")
    if show:
        for stage, payloads in configs:
            for label, data in payloads.items():
                print(f"[{stage} / {label}]\n{data.decode('ascii').rstrip()}")
    if engine:
        for stage, payloads in configs:
            try:
                kernel_lab._check_config(payloads[engine], engine, image)
            except kernel_lab.Refused as exc:
                refuse(f"{stage} · {engine} 检查失败。{exc}")
            print(f"{stage} · {engine} 容器语法检查通过，未验证出口。")
    else:
        print("未启动容器或代理内核。")
    if any(slot <= 3 for slot, _ in failures):
        return 3
    return 1 if failures else 0


def main(argv=None):
    parser = argparse.ArgumentParser(description="枢径匿名策略离线回放。")
    parser.add_argument("sample", type=Path, help="本机 PolicyTrial JSON")
    parser.add_argument("--allow-demo", action="store_true", help="接受内置演示来源")
    parser.add_argument("--show", action="store_true", help="显示前后两组匿名合成配置")
    parser.add_argument("--engine", choices=kernel_lab.ENGINES, help="可选的本地容器语法检查")
    parser.add_argument("--image", help="本机已有的可信镜像 SHA-256 ID")
    opts = parser.parse_args(argv)
    if (opts.engine is None) != (opts.image is None):
        parser.error("--engine 和 --image 必须同时给出。")
    try:
        if str(opts.sample).startswith(("\\\\", "//")) or not opts.sample.is_file():
            refuse("请选择本机样本文件。")
        with opts.sample.open("rb") as file:
            raw = file.read(MAX_BYTES + 1)
        return report(parse(raw, allow_demo=opts.allow_demo), show=opts.show, engine=opts.engine, image=opts.image)
    except kernel_lab.Refused as error:
        print(str(error), file=sys.stderr)
    except (OSError, kernel_lab.subprocess.SubprocessError):
        print("本机样本或容器工具不可用。", file=sys.stderr)
    return 2


if __name__ == "__main__":
    sys.exit(main())
