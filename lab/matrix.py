"""Check both engines against the same set of anonymous routing policies."""
import argparse
import json
import re
import sys
from pathlib import Path

import replay

lab = replay.kernel_lab


def cases(raw):
    trial = replay.parse(raw, allow_demo=True)
    for fallback in replay.FALLBACKS:
        for count in (0, 32):
            targets = (list(replay.TARGETS) * 11)[:count]
            policy = replay.Policy(fallback, tuple(enumerate(targets, 1)))
            yield f"{fallback.lower()}-{count}", replay.round_trip(policy)
    for stage in ("before", "after"):
        yield stage, replay.round_trip(getattr(trial, stage))


def run(raw, images, check=lab._check_config):
    # Compile every case before starting any engine.
    results = []
    for name, configs in list(cases(raw)):
        for engine, config in configs.items():
            result = {"case": name, "engine": engine, "status": "static"}
            if images:
                try:
                    check(config, engine, images[engine])
                    result["status"] = "passed"
                except (lab.Refused, OSError, lab.subprocess.SubprocessError) as exc:
                    result["status"] = "failed"
                    result["detail"] = str(exc) if isinstance(exc, lab.Refused) else "本机容器工具不可用。"
            results.append(result)
    return results


def main(argv=None):
    parser = argparse.ArgumentParser(description="对两种内核运行同一组合成策略检查。")
    parser.add_argument("--sing-box-image", help="本机 sing-box 镜像的完整 sha256 ID")
    parser.add_argument("--mihomo-image", help="本机 Mihomo 镜像的完整 sha256 ID")
    args = parser.parse_args(argv)
    images = {"sing-box": args.sing_box_image, "mihomo": args.mihomo_image}
    if any(value is not None for value in images.values()):
        if not all(re.fullmatch(r"sha256:[a-f0-9]{64}", value or "") for value in images.values()):
            parser.error("两个镜像参数都需要完整的本机 sha256 ID。")
    else:
        images = {}
    try:
        with Path(__file__).with_name("policy-trial-demo.json").open("rb") as sample:
            results = run(sample.read(replay.MAX_BYTES + 1), images)
    except (lab.Refused, OSError) as exc:
        print(str(exc) if isinstance(exc, lab.Refused) else "示例策略不可读取。", file=sys.stderr)
        return 2
    print(json.dumps(results, ensure_ascii=False, indent=2))
    return 2 if any(row["status"] == "failed" for row in results) else 0


if __name__ == "__main__":
    sys.exit(main())
