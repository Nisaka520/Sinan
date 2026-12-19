"""RouteDeck offline syntax lab. No container is invoked without both explicit options."""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

SCHEMA = "RouteDeck.CoreCase/1"
ENGINES = {"sing-box": ("/usr/local/bin/sing-box", "check", "-c", "stdin"),
           "mihomo": ("/mihomo", "-t", "-d", "/tmp", "-f", "-")}
HOST = "npipe:////./pipe/docker_engine" if os.name == "nt" else "unix:///var/run/docker.sock"


class Refused(ValueError):
    pass


def unique(pairs):
    obj = dict(pairs)
    if len(obj) != len(pairs):
        raise Refused("样本字段重复。")
    return obj


def parse(raw):
    if len(raw) > 4096:
        raise Refused("样本超过 4096 字节。")
    try:
        obj = json.loads(raw.decode("utf-8-sig"), object_pairs_hook=unique)
    except (UnicodeError, json.JSONDecodeError, RecursionError):
        raise Refused("样本不是有效的 UTF-8 JSON。") from None
    if (type(obj) is not dict or set(obj) != {"schema", "fallback", "targets"}
            or obj["schema"] != SCHEMA or obj["fallback"] not in ("DIRECT", "PROXY")):
        raise Refused("样本格式或默认路径不符合 CoreCase/1。")
    targets = obj["targets"]
    if (type(targets) is not list or len(targets) > 32
            or any(t not in ("DIRECT", "PROXY", "REJECT") for t in targets)):
        raise Refused("目标列表无效或超过 32 条。")
    return obj["fallback"], targets


def configs(raw):
    fallback, targets = parse(raw)
    routes = []
    clash = ["mode: rule", "proxy-groups:", "  - name: PROXY", "    type: select",
             "    proxies:", "      - DIRECT", "rules:"]
    for index, target in enumerate(targets, 1):
        process = f"rd{index:03d}.exe"
        action = (dict(action="reject") if target == "REJECT"
                  else dict(action="route", outbound=target))
        routes.append(dict(process_name=[process], **action))
        clash.append(f"  - PROCESS-NAME,{process},{target}")
    clash.append("  - MATCH," + fallback)
    sing = dict(log=dict(disabled=True),
                outbounds=[dict(type="direct", tag=x) for x in ("DIRECT", "PROXY")],
                route=dict(rules=routes, final=fallback))
    return {"sing-box": json.dumps(sing, indent=2).encode("ascii"),
            "mihomo": ("\n".join(clash) + "\n").encode("ascii")}


def check(raw, engine, image, *, runner=subprocess.run, executable=None):
    if engine not in ENGINES or not re.fullmatch(r"sha256:[a-f0-9]{64}", image or ""):
        raise Refused("请指定内核和本机完整的 sha256 镜像 ID。")
    payload = configs(raw)[engine]
    binary = executable or shutil.which("docker.exe" if os.name == "nt" else "docker")
    if not binary:
        raise Refused("找不到本地 Docker CLI，未运行内核。")
    # Avoid ambient remote contexts, inherited registry credentials and proxy configuration.
    env = {k: v for k, v in os.environ.items()
           if k.upper() in {"PATH", "SYSTEMROOT", "WINDIR", "TMP", "TEMP", "TMPDIR"}}
    settings = dict(env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                    shell=False, check=False)
    with tempfile.TemporaryDirectory(prefix="rd-lab-") as work:
        cid = Path(work) / "container.id"
        base = [binary, "--config", work, "--host", HOST]
        entry, *args = ENGINES[engine]
        cmd = base + [
            "run", "--cidfile", str(cid), "--rm", "--pull=never", "--network=none",
            "--read-only", "--cap-drop=ALL", "--security-opt=no-new-privileges",
            "--user=65534:65534", "--no-healthcheck", "--log-driver=none",
            "--memory=256m", "--cpus=1", "--pids-limit=64",
            "--tmpfs=/tmp:rw,noexec,nosuid,nodev,size=32m,mode=1777",
            "--workdir=/tmp", "--env=HOME=/tmp", "--entrypoint", entry, "-i", image, *args
        ]
        try:
            code = runner(cmd, input=payload, timeout=15, **settings).returncode
        except (subprocess.TimeoutExpired, KeyboardInterrupt):
            cleaned = False
            try:
                with cid.open("rb") as file:
                    token = file.read(66).strip()
                if re.fullmatch(b"[a-f0-9]{64}", token) and cid.stat().st_size <= 65:
                    result = runner(base + ["rm", "--force", token.decode("ascii")],
                                    stdin=subprocess.DEVNULL, timeout=5, **settings)
                    cleaned = result.returncode == 0
            except (OSError, subprocess.SubprocessError):
                pass
            note = "临时容器已清理。" if cleaned else "未确认容器已清理，请检查本机 Docker。"
            raise Refused("校验超时或被中断。" + note) from None
        if code in (125, 126, 127):
            raise Refused(f"容器或入口启动失败（{code}）。请检查本机镜像 ID、入口和 Linux 容器环境。")
        if code:
            raise Refused(f"内核检查未通过（{code}）。请核对内核版本、离线依赖与运行限制。")


def main(argv=None):
    parser = argparse.ArgumentParser(description="枢径离线样本检查。默认只生成合成配置，不运行代理内核。")
    parser.add_argument("sample", type=Path, help="本地 CoreCase JSON")
    parser.add_argument("--show", action="store_true", help="显示生成的两份配置")
    parser.add_argument("--engine", choices=ENGINES, help="显式启用本地容器语法检查")
    parser.add_argument("--image", help="已在本机的可信 Linux 镜像的完整 sha256 ID")
    opts = parser.parse_args(argv)
    if (opts.engine is None) != (opts.image is None):
        parser.error("--engine 和 --image 必须同时给出。")
    try:
        if str(opts.sample).startswith(("\\\\", "//")) or not opts.sample.is_file():
            raise Refused("请选择本机样本文件。")
        with opts.sample.open("rb") as file:
            raw = file.read(4097)
        result = configs(raw)
        print(f"样本结构通过，共 {len(parse(raw)[1])} 条规则。已在内存生成两份合成配置。")
        if opts.show:
            for name, data in result.items():
                print(name, data.decode("ascii"), sep="\n")
        if opts.engine is None:
            print("未启动容器或内核。")
        else:
            check(raw, opts.engine, opts.image)
            print(f"{opts.engine} 校验命令返回成功。未测试连接或实际分流。")
        return 0
    except Refused as error:
        print(str(error), file=sys.stderr)
    except (OSError, subprocess.SubprocessError):
        print("本地文件或容器工具不可用。", file=sys.stderr)
    return 2


if __name__ == "__main__":
    sys.exit(main())
