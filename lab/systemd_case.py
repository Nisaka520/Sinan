"""Scenarios executed inside the disposable systemd instance."""
from contextlib import ExitStack
import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import time

import traffic_lab as traffic

STATE = Path("/var/lib/routedeck-guard")
GUARD = ["/usr/bin/python3", "-I", "/usr/local/libexec/routedeck_guard.py"]
UNITS = Path("/etc/systemd/system")
PENDING = STATE / "pending.json"
PORTS = {"sing-box": 12002, "mihomo": 12003}
CONFIGS = {"sing-box": Path("/etc/sing-box/config.json"), "mihomo": Path("/etc/mihomo/config.yaml")}


def insist(condition, message):
    if not condition:
        raise traffic.LabError(message)


def run(command, expected=0):
    result = subprocess.run(command, text=True, capture_output=True, timeout=25)
    insist(result.returncode == expected,
           f"{command[-1]}: expected exit {expected}, got {result.returncode}: {result.stderr.strip()}")
    return result.stdout.strip()


def wait(condition, seconds, description):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if condition():
            return
        time.sleep(0.2)
    raise traffic.LabError(description)


def route(engine, expected):
    def probe():
        try:
            return traffic.client(PORTS[engine], traffic.HOST, 12000) == expected
        except (OSError, EOFError, traffic.LabError):
            return False
    wait(probe, 12, f"{engine} did not use {expected}")


def configuration(engine, fallback):
    return traffic.runtime_config(traffic.replay.Policy(fallback, ()), engine, PORTS[engine], 12001)


def configure_engines():
    for engine, config in CONFIGS.items():
        config.parent.mkdir(mode=0o755)
        if engine == "sing-box":
            check = f"/opt/rd/sing-box check -c {config}"
            start = f"/opt/rd/sing-box run -c {config}"
        else:
            check = f"/opt/rd/mihomo -t -d {config.parent} -f {config}"
            start = f"/opt/rd/mihomo -d {config.parent} -f {config}"
        unit = UNITS / (engine + ".service")
        unit.write_text(f"""[Unit]
Description=RouteDeck lab {engine}

[Service]
Type=exec
Environment=GOMAXPROCS=2
WorkingDirectory={config.parent}
ExecStartPre={check}
ExecStart={start}
NoNewPrivileges=true
""", encoding="ascii")
        (UNITS / "rd-lab.target.wants" / unit.name).symlink_to(Path("..") / unit.name)
        config.write_bytes(configuration(engine, "DIRECT"))
        config.chmod(0o640)
    run(["systemctl", "daemon-reload"])
    run(["systemctl", "start", "sing-box.service", "mihomo.service"])


def candidate(engine, data):
    path = STATE / (engine + ".next")
    with path.open("wb") as stream:
        os.fchmod(stream.fileno(), 0o600)
        stream.write(data)


def guard(*args, expected=0):
    return run([*GUARD, *args], expected)


def prepare():
    configure_engines()
    wait(lambda: guard("status") == "idle timer=ready", 25, "installed timer did not produce a heartbeat")
    for engine in CONFIGS:
        route(engine, "direct")
        candidate(engine, b"[")
        key = guard("arm-config", engine)
        guard("apply", key, expected=2)
        insist(not PENDING.exists(), f"{engine} failed to discard recovered operation")
        route(engine, "direct")
        candidate(engine, configuration(engine, "PROXY"))
        key = guard("arm-config", engine)
        guard("apply", key)
        route(engine, "proxy")
        insist(guard("revert", key) == "restored", f"{engine} manual rollback failed")
        route(engine, "direct")
        insist(CONFIGS[engine].stat().st_mode & 0o777 == 0o640, "config mode changed")
        print(f"{engine} systemctl restart, invalid config rollback, explicit rollback: passed", flush=True)

    engine = "sing-box"
    key = guard("arm-config", engine)
    started = time.monotonic()
    command = ["bash", "-c", '"$@" && exec sleep 120', "controller", *GUARD, "apply", key]
    with subprocess.Popen(command, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                          stderr=subprocess.DEVNULL) as controller:
        try:
            wait(lambda: " verify " in guard("status"), 20, "controller did not apply")
            route(engine, "proxy")
        finally:
            if controller.poll() is None:
                controller.send_signal(signal.SIGHUP)
    insist(controller.returncode == -signal.SIGHUP, "controller did not exit on disconnect")
    wait(lambda: not PENDING.exists(), 102, "production timer did not restore the configuration")
    elapsed = time.monotonic() - started
    insist(89 <= elapsed <= 103, f"unexpected rollback deadline: {elapsed:.1f}s")
    route(engine, "direct")
    print(f"{engine} controller disconnect and shipped 90s timer: passed ({elapsed:.1f}s)", flush=True)

    engine = "mihomo"
    key = guard("arm-config", engine)
    guard("apply", key)
    route(engine, "proxy")
    record = json.loads(PENDING.read_text())
    insist(record["phase"] == "verify", "pending operation missing before restart")
    boot = Path("/proc/sys/kernel/random/boot_id").read_text().strip()
    insist(record["boot"] == boot, "unexpected original boot ID")
    Path("/opt/rd/previous-boot").write_text(boot)
    print(f"{engine} pending operation saved before isolated PID 1 restart", flush=True)


def recovered():
    boot = Path("/proc/sys/kernel/random/boot_id").read_text().strip()
    insist(boot != Path("/opt/rd/previous-boot").read_text(), "lab boot ID did not change")
    wait(lambda: guard("status") == "idle timer=ready", 30, "boot timer did not restore")
    insist(CONFIGS["mihomo"].read_bytes() == configuration("mihomo", "DIRECT"),
           "configuration was not restored on boot")
    route("mihomo", "direct")
    route("sing-box", "direct")
    print("mihomo isolated systemd restart and boot timer: passed", flush=True)


if __name__ == "__main__":
    insist(Path("/etc/os-release").read_text().startswith("ID=routedeck-lab\n")
           and [name for _, name in traffic.socket.if_nameindex()] == ["lo"],
           "requires disposable RouteDeck systemd instance")
    with ExitStack() as stack:
        direct = stack.enter_context(traffic.fixture("direct", port=12000))
        stack.enter_context(traffic.fixture("proxy", target=direct.server_address[:2], port=12001))
        {"prepare": prepare, "recovered": recovered}[sys.argv[1]]()
