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
import matrix
import traffic_lab as traffic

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

trial = (root / "lab" / "policy-trial-demo.json").read_bytes()
case_names = ["direct-0", "direct-32", "proxy-0", "proxy-32", "before", "after"]
static = matrix.run(trial, {}, check=lambda *_: (_ for _ in ()).throw(AssertionError("unexpected kernel")))
assert [(row["case"], row["engine"], row["status"]) for row in static] == [
    (case, engine, "static") for case in case_names for engine in lab.ENGINES
]
checked = []
images = {"sing-box": image, "mihomo": "sha256:" + "e" * 64}


def check_case(payload, engine, digest):
    assert payload and digest == images[engine]
    checked.append(engine)
    if len(checked) == 2:
        raise lab.Refused("模拟失败")


results = matrix.run(trial, images, check=check_case)
assert checked == list(lab.ENGINES) * len(case_names)
assert results[1]["status"] == "failed" and results[1]["detail"] == "模拟失败"
assert sum(row["status"] == "passed" for row in results) == 11
with contextlib.redirect_stderr(io.StringIO()):
    try:
        matrix.main(["--sing-box-image", image])
    except SystemExit as exc:
        assert exc.code == 2
    else:
        raise AssertionError("matrix accepted a single image")
print("PASS two-engine matrix, all six cases, isolated failures and image pairing")

policy = matrix.replay.Policy("PROXY", ((1, "DIRECT"), (2, "REJECT"), (3, "PROXY")))
static_configs = matrix.replay.round_trip(policy)
runtime_configs = {engine: traffic.runtime_config(policy, engine, 15000, 15001) for engine in lab.ENGINES}
sing = json.loads(runtime_configs["sing-box"])
assert sing["route"] == json.loads(static_configs["sing-box"])["route"]
assert sing["inbounds"] == [{"type": "socks", "listen": "127.0.0.1", "listen_port": 15000}]
assert sing["outbounds"][1] == {"tag": "PROXY", "type": "http", "server": "127.0.0.1", "server_port": 15001}
clash = runtime_configs["mihomo"].decode("ascii")
assert clash.split("rules:\n")[1] == static_configs["mihomo"].decode("ascii").split("rules:\n")[1]
assert 'bind-address: "127.0.0.1"' in clash and "server: 127.0.0.1" in clash
assert "allow-lan: false" in clash and "external-controller:" not in clash
print("PASS traffic fixtures preserve generated rules and only configure loopback endpoints")

udp_configs = {engine: traffic.runtime_config(policy, engine, 15000, 15001, use_udp=True)
               for engine in lab.ENGINES}
assert json.loads(udp_configs["sing-box"])["outbounds"][1]["type"] == "socks"
udp_clash = udp_configs["mihomo"].decode("ascii")
assert "type: socks5\n    udp: true" in udp_clash and udp_clash.split("rules:\n")[1] == clash.split("rules:\n")[1]
dns = traffic.udp_fixture
for name in range(3):
    for qtype, (family, direct, proxy) in dns.DNS_TYPES.items():
        query = dns.question(qtype, 2345, name)
        for mode, ip in (("direct", direct), ("proxy", proxy)):
            response = dns.answer(query, mode)
            assert response[:2] == query[:2] and response[12:len(query)] == query[12:]
            assert response.endswith(traffic.socket.inet_pton(family, ip))
        assert dns.answer(query[:-1], "direct") is None
        assert dns.answer(query.replace(b"test", b"else"), "proxy") is None
    assert dns.answer(dns.question(15, name=name), "direct") is None
print("PASS UDP config, DNS transaction IDs, A and AAAA fixtures and bounded question parsing")

if os.name == "nt":
    from contextlib import ExitStack
    import shutil
    import socket
    import tempfile
    with tempfile.TemporaryDirectory(prefix="rd-client-check-") as temp:
        work = Path(temp)
        client = work / "rd001.exe"
        shutil.copy2(sys.executable, client)
        with patch.dict(os.environ, {"HTTP_PROXY": "unused", "PYTHONPATH": "unused"}):
            env = traffic.process_environment(work)
            assert "HTTP_PROXY" not in env and "PYTHONPATH" not in env
            result = subprocess.run(traffic.process_command(str(client), "-Bs", "-c", "print('client ready')"),
                                    env=env, cwd=work, capture_output=True, text=True, timeout=6,
                                    **traffic.process_options())
        assert result.returncode == 0 and result.stdout.strip() == "client ready", result
        with ExitStack() as stack:
            listeners = [stack.enter_context(socket.socket(family, socket.SOCK_STREAM))
                         for family in (socket.AF_INET, socket.AF_INET6)]
            for listener, host in zip(listeners, ("127.0.0.1", "::1")):
                listener.bind((host, 0))
                listener.listen(1)
                listener.settimeout(7)
            peers = [listener.getsockname()[:2] for listener in listeners]
            code = ("import socket, sys; "
                    f"streams = [socket.create_connection(peer, timeout=5) for peer in {peers!r}]; "
                    "sys.stdin.buffer.read(1)")
            child = stack.enter_context(subprocess.Popen(
                traffic.process_command(str(client), "-Bs", "-c", code), cwd=work,
                env=env, stdin=subprocess.PIPE, **traffic.process_options()))
            try:
                expected = []
                for listener in listeners:
                    accepted, remote = listener.accept()
                    stack.enter_context(accepted)
                    expected.append((remote[0], remote[1], listener.getsockname()[1]))
                query = (f"@(Get-NetTCPConnection -OwningProcess {child.pid} -State Established | "
                         "Select-Object LocalAddress,LocalPort,RemotePort) | "
                         "ForEach-Object { ConvertTo-Json -Compress -InputObject $_ }")
                results = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", query],
                                         capture_output=True, text=True, check=True, timeout=30,
                                         **traffic.process_options())
                rows = [json.loads(line) for line in results.stdout.splitlines() if line.strip()]
                assert sorted((r["LocalAddress"], r["LocalPort"], r["RemotePort"]) for r in rows) == sorted(expected)
            finally:
                child.stdin.close()
                try:
                    child.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    child.kill()
    print("PASS Windows synthetic client launches with a temporary home")
    print("PASS Windows IPv4 and IPv6 TCP connections match the live anonymous process PID")
print("PASS offline CoreCase validation, two config generators, mocked local-only runner, limits, timeouts and cleanup; no Docker or kernel invoked")
