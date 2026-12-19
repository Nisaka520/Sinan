"""Offline assertions. Never contact a Docker daemon or invoke a kernel."""
import contextlib
import io
import json
import os
from pathlib import Path
import subprocess
import sys
from unittest.mock import patch

root = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(root / "lab"))
import kernel_lab as lab

sample = root / "lab" / "corecase-demo.json"
data = sample.read_bytes()
valid = json.loads(data)
image = "sha256:" + "c" * 64
calls = []


def reject(fn, message=""):
    try:
        fn()
    except lab.Refused as exc:
        assert message in str(exc), str(exc)
        return
    raise AssertionError("invalid input accepted")


def simulate(cmd, **kwargs):
    calls.append((cmd, kwargs))
    return subprocess.CompletedProcess(cmd, 0)


def run(raw=data, engine="sing-box", digest=image, runner=simulate):
    lab.check(raw, engine, digest, runner=runner, executable="mock-docker")


with patch.object(lab, "check", side_effect=AssertionError("unexpected subprocess")), \
        contextlib.redirect_stdout(io.StringIO()) as stdout:
    assert lab.main([str(sample)]) == 0
    assert "未启动" in stdout.getvalue()
    assert lab.main([str(sample), "--show"]) == 0
    assert "rd004.exe" in stdout.getvalue()
    for args in (["--engine", "mihomo"], ["--image", image]):
        with contextlib.redirect_stderr(io.StringIO()):
            try:
                lab.main([str(sample)] + args)
            except SystemExit as exc:
                assert exc.code == 2
            else:
                raise AssertionError("single flag accepted")

for bad in [None, [], {}, dict(valid, schema="RouteDeck.Batch/1"),
            dict(valid, extra="secret"), dict(valid, fallback="REJECT"),
            dict(valid, targets="DIRECT"), dict(valid, targets=["PROXY"] * 33),
            dict(valid, targets=[{}]), dict(valid, targets=["x.exe"]),
            dict(valid, targets=["DIRECT\nPROXY"])]:
    reject(lambda: run(json.dumps(bad).encode()))
for raw in (b"", b"\xff", b" " * 4097, b'{"a":1,"a":2}', b"[" * 2000):
    reject(lambda: run(raw))
for bad in ("latest", "", None, "-v", "sha256:" + "d"*63, image+"\n"):
    reject(lambda: run(digest=bad))
reject(lambda: run(engine="unknown"))
assert not calls

for count in (0, 1, 32):
    for fallback in ("DIRECT", "PROXY"):
        seq = (["DIRECT", "PROXY", "REJECT"] * 11)[:count]
        result = lab.configs(json.dumps(dict(valid, fallback=fallback, targets=seq)).encode())
        sing = json.loads(result["sing-box"])
        assert set(sing) == {"log", "outbounds", "route"}
        assert all(x["type"] == "direct" for x in sing["outbounds"])
        assert sing["route"]["final"] == fallback
        assert len(sing["route"]["rules"]) == count
        clash = result["mihomo"].decode().splitlines()
        assert clash[-1] == "  - MATCH," + fallback
        for index, rule in enumerate(sing["route"]["rules"], 1):
            name = f"rd{index:03d}.exe"
            assert rule["process_name"] == [name]
            target = seq[index-1]
            assert (rule["action"] == "reject" and "outbound" not in rule) if target == "REJECT" else (rule["action"] == "route" and rule["outbound"] == target)
            assert f"  - PROCESS-NAME,{name},{target}" in clash

with patch.dict(os.environ, {"DOCKER_HOST": "ignored", "DOCKER_CONTEXT": "ignored", "ALL_PROXY": "ignored"}):
    for engine in lab.ENGINES:
        run(engine=engine)
        cmd, params = calls[-1]
        assert cmd[:2] == ["mock-docker", "--config"] and not Path(cmd[2]).exists()
        assert cmd[3:6] == ["--host", lab.HOST, "run"]
        assert not {"DOCKER_HOST", "DOCKER_CONTEXT", "ALL_PROXY"} & set(params["env"])
        assert params["timeout"] == 15 and not params["shell"]
        assert params["input"] == lab.configs(data)[engine]
        assert params["stdout"] == params["stderr"] == subprocess.DEVNULL
        assert {"--network=none", "--rm", "--pull=never", "--read-only", "--cap-drop=ALL",
                "--security-opt=no-new-privileges", "--user=65534:65534", "--no-healthcheck",
                "--memory=256m", "--cpus=1", "--pids-limit=64", "-i"} <= set(cmd)
        assert not any(x.startswith(("--mount", "-v", "--volume", "-p", "--publish", "--privileged")) for x in cmd)
        assert cmd[cmd.index("--entrypoint")+1] == lab.ENGINES[engine][0]
        assert cmd[cmd.index(image)+1:] == list(lab.ENGINES[engine][1:])


for token in [None, b"bad", b"-f", b"b"*64+b"more", b"a"*64+b"\n"]:
    calls.clear()

    def timeout(cmd, **kwargs):
        if "run" in cmd:
            calls.append((cmd, kwargs))
            if token is not None:
                Path(cmd[cmd.index("--cidfile")+1]).write_bytes(token)
            raise subprocess.TimeoutExpired(cmd, 15)
        return simulate(cmd, **kwargs)

    clean = token == b"a"*64+b"\n"
    reject(lambda: run(runner=timeout), "临时容器已清理" if clean else "未确认")
    assert len(calls) == (2 if clean else 1)
    if clean:
        assert calls[-1][0][-3:] == ["rm", "--force", "a"*64]
        assert calls[-1][1]["timeout"] == 5

for code in (1, 125, 126, 127, 137):
    reject(lambda: run(runner=lambda cmd, **kw: subprocess.CompletedProcess(cmd, code)), str(code))
print("PASS offline CoreCase validation, two config generators, mocked local-only runner, limits, timeouts and cleanup; no Docker or kernel invoked")
