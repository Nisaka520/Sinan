"""Exercise the Linux guard on disk with isolated, real proxy processes."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from contextlib import ExitStack
import fcntl
import importlib.util
import json
import os
from pathlib import Path
import shutil
import signal
import socket
import socketserver
import subprocess
import sys
import tempfile
import threading
import time

import traffic_lab as traffic

SCRIPT = Path(__file__).resolve()
GUARD_SCRIPT = SCRIPT.parents[1] / "linux" / "routedeck_guard.py"


def load_guard():
    spec = importlib.util.spec_from_file_location("guard_under_test", GUARD_SCRIPT)
    guard = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(guard)
    return guard


class Supervisor(socketserver.UnixStreamServer):
    def __init__(self, work, engine, binary, port):
        self.work, self.engine, self.binary, self.port = work, engine, binary, port
        self.process = None
        super().__init__(str(work / "service.sock"), ServiceHandler)

    def stop_engine(self):
        if self.process is not None and self.process.poll() is None:
            self.process.terminate()
            try:
                self.process.wait(timeout=3)
            except subprocess.TimeoutExpired:
                self.process.kill()
                self.process.wait(timeout=3)

    def active(self):
        return self.process is not None and self.process.poll() is None

    def restart(self):
        self.stop_engine()
        if (self.work / "fail-restart").exists():
            return False
        args = ["run", "-c"] if self.engine == "sing-box" else ["-d", str(self.work), "-f"]
        command = traffic.DROP + [str(self.binary), *args, str(self.work / "active.config")]
        env = {"PATH": "/usr/bin:/bin", "HOME": str(self.work), "GOMAXPROCS": "2"}
        with (self.work / "service.log").open("ab") as log:
            self.process = subprocess.Popen(command, cwd=self.work, env=env, stdout=log,
                                            stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL)
        return wait_until(self.listening, 5)

    def listening(self):
        if not self.active():
            return False
        try:
            with socket.create_connection((traffic.HOST, self.port), timeout=0.1):
                return True
        except OSError:
            return False


class ServiceHandler(socketserver.StreamRequestHandler):
    def handle(self):
        self.connection.settimeout(3)
        actions = {b"restart\n": self.server.restart, b"active\n": self.server.active}
        operation = actions.get(self.rfile.readline(32))
        self.wfile.write(b"yes\n" if operation and operation() else b"no\n")


def wait_until(condition, seconds):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if condition():
            return True
        time.sleep(0.1)
    return False


def test_host(work, engine):
    guard = load_guard()
    guard.ROOT = work / "state"
    guard.TARGETS = {engine: work / "active.config"}

    class DiskHost(guard.Local):
        def __init__(self):
            self.journal = guard.ROOT / "pending.json"
            self.pulse = work / "pulse"

        def boot(self):
            return (work / "boot").read_text(encoding="ascii")

        def service(self, action, name):
            if name == guard.TIMER:
                return (work / "timer").exists()
            if name != engine + ".service":
                return False
            with socket.socket(socket.AF_UNIX) as client:
                client.settimeout(9)
                client.connect(str(work / "service.sock"))
                client.sendall(b"restart\n" if action == "restart" else b"active\n")
                return client.recv(16) == b"yes\n"

        def write(self, unit, blob, attrs):
            super().write(unit, blob, attrs)
            if (work / "interrupt-write").exists():
                (work / "interrupt-write").unlink()
                os.kill(os.getpid(), signal.SIGKILL)

    guard.Local = DiskHost
    return guard


def run_case(engine, binary, work, real_deadline):
    work.mkdir(mode=0o700)
    (work / "state").mkdir(mode=0o700)
    (work / "boot").write_text("first-boot", encoding="ascii")
    (work / "timer").touch()
    guard = test_host(work, engine)
    current = work / "active.config"
    candidate = guard.ROOT / (engine + ".next")
    journal = guard.ROOT / "pending.json"
    port = traffic.available_port()

    def call(*arguments, code=0):
        command = [sys.executable, "-B", str(SCRIPT), "--worker", str(work), engine, *arguments]
        process = subprocess.run(command, capture_output=True, text=True, timeout=22)
        if code is None:
            return process
        if process.returncode != code:
            raise traffic.LabError(f"{engine} {arguments[0]}: {process.returncode}, {process.stderr.strip()}")
        return process.stdout.strip()

    def tick_until_restored(seconds=10):
        if not wait_until(lambda: not journal.exists(), seconds):
            raise traffic.LabError(f"{engine}: журнал не очистился после восстановления")

    def set_record(**fields):
        # Adjust only the private test snapshot under the same lock as the CLI.
        lock = os.open(guard.ROOT, os.O_RDONLY | os.O_DIRECTORY)
        try:
            fcntl.flock(lock, fcntl.LOCK_EX)
            host = guard.Local()
            record = host.load()
            host.save({**record, **fields})
        finally:
            os.close(lock)

    with ExitStack() as stack:
        direct = stack.enter_context(traffic.fixture("direct"))
        upstream = stack.enter_context(traffic.fixture("proxy", target=direct.server_address[:2]))
        supervisor = stack.enter_context(Supervisor(work, engine, binary, port))
        stack.callback(supervisor.stop_engine)
        stack.enter_context(traffic.udp_fixture.serving(supervisor))
        target_port = direct.server_address[1]
        upstream_port = upstream.server_address[1]
        configs = [traffic.runtime_config(traffic.replay.Policy(fallback, ()), engine, port, upstream_port)
                   for fallback in ("DIRECT", "PROXY")]
        guard.replace(current, configs[0], 0o640)
        guard.replace(candidate, configs[1])
        assert supervisor.restart(), engine

        def route(expected):
            def probe():
                try:
                    return traffic.client(port, traffic.HOST, target_port) == expected
                except (OSError, EOFError, traffic.LabError):
                    return False
            assert wait_until(probe, 8), (engine, expected)

        tick_cmd = [sys.executable, "-B", str(SCRIPT), "--worker", str(work), engine, "tick"]
        pause = threading.Event()
        stop = threading.Event()

        def schedule():
            with (work / "timer.log").open("ab") as log:
                while not stop.wait(0.5):
                    if not pause.is_set():
                        subprocess.run(tick_cmd, stdout=log, stderr=log, timeout=22, check=False)

        timer = threading.Thread(target=schedule, daemon=True)
        timer.start()
        try:
            assert wait_until(lambda: call("status") == "idle timer=ready", 4)
            route("direct")
            with ThreadPoolExecutor(max_workers=2) as pool:
                jobs = [pool.submit(call, "arm-config", engine, code=None) for _ in range(2)]
                armed = [job.result() for job in jobs]
            assert sorted(result.returncode for result in armed) == [0, 2]
            key = next(result.stdout.strip() for result in armed if result.returncode == 0)
            call("apply", key)
            route("proxy")
            assert call("confirm", key) == "kept"
            assert current.read_bytes() == configs[1] and not journal.exists()
            call("confirm", key, code=2)
            print(engine, "concurrent-arm-confirm-and-stale-id", flush=True)

            guard.replace(candidate, configs[0])
            key = call("arm-config", engine)
            call("apply", key)
            route("direct")
            assert call("revert", key) == "restored"
            route("proxy")
            print(engine, "manual-revert", flush=True)

            key = call("arm-config", engine)
            (work / "interrupt-write").touch()
            call("apply", key, code=-signal.SIGKILL)
            tick_until_restored()
            assert current.read_bytes() == configs[1] and current.stat().st_mode & 0o777 == 0o640
            route("proxy")
            print(engine, "crash-after-config-write", flush=True)

            guard.replace(candidate, b"[")
            key = call("arm-config", engine)
            call("apply", key, code=2)
            assert not journal.exists() and current.read_bytes() == configs[1]
            route("proxy")
            print(engine, "invalid-candidate-recovers", flush=True)

            guard.replace(candidate, configs[0])
            key = call("arm-config", engine)
            call("apply", key)
            (work / "boot").write_text("different-boot", encoding="ascii")
            tick_until_restored()
            route("proxy")
            print(engine, "boot-id-change", flush=True)

            key = call("arm-config", engine)
            call("apply", key)
            route("direct")
            pause.set()
            (work / "fail-restart").touch()
            set_record(until=0)
            pause.clear()
            assert wait_until(lambda: " blocked " in call("status"), 12)
            assert guard.Local().load()["attempts"] == 3 and current.read_bytes() == configs[1]
            (work / "fail-restart").unlink()
            assert call("revert", key) == "restored"
            route("proxy")
            print(engine, "retry-limit-and-manual-recovery", flush=True)

            key = call("arm-config", engine)
            call("apply", key)
            independent_edit = configs[0] + b"\n"
            guard.replace(current, independent_edit, 0o640)
            call("revert", key, code=2)
            assert journal.exists() and current.read_bytes() == independent_edit
            guard.replace(current, configs[0], 0o640)
            assert call("revert", key) == "restored"
            route("proxy")
            print(engine, "external-edit-preserved", flush=True)

            started = time.monotonic()
            key = call("arm-config", engine)
            call("apply", key)
            route("direct")
            if not real_deadline:
                set_record(until=0)
            tick_until_restored(100 if real_deadline else 10)
            assert not real_deadline or 89 <= time.monotonic() - started <= 100
            assert current.read_bytes() == configs[1]
            route("proxy")
            print(engine, "real-deadline" if real_deadline else "expired-snapshot", flush=True)
        finally:
            stop.set()
            timer.join(timeout=24)


def main():
    if not __debug__:
        raise traffic.LabError("实验需要启用 Python 断言")
    if len(sys.argv) >= 5 and sys.argv[1] == "--worker":
        work = Path(sys.argv[2]).resolve(strict=True)
        engine = sys.argv[3]
        if work.parent.parent != Path("/run") or not work.parent.name.startswith("rd-guard-"):
            raise traffic.LabError("实验目录无效")
        if [name for _, name in socket.if_nameindex()] != ["lo"] or engine not in traffic.ENGINES:
            raise traffic.LabError("实验进程需要隔离网络和固定内核")
        guard = test_host(work, engine)
        try:
            guard.main(sys.argv[4:])
        except guard.Refuse as error:
            print(str(error), file=sys.stderr)
            return 2
        return 0
    parser = argparse.ArgumentParser(description="在 Linux 隔离网络中验证真实内核与磁盘回退")
    for engine in traffic.ENGINES:
        parser.add_argument("--" + engine, type=Path, required=True)
    parser.add_argument("--real-deadline", action="store_true", help="等待实际 90 秒截止")
    parser.add_argument("--isolated-from", help=argparse.SUPPRESS)
    parser.add_argument("--scratch", type=Path, help=argparse.SUPPRESS)
    args = parser.parse_args()
    if sys.platform != "linux" or os.geteuid() != 0:
        parser.error("请使用有管理员权限的 Linux 或 WSL2 隔离环境。")
    if args.isolated_from is None:
        with tempfile.TemporaryDirectory(prefix="rd-guard-", dir="/run") as scratch:
            command = ["unshare", "--net", "--mount", "--pid", "--fork", "--kill-child", "--mount-proc",
                       sys.executable, "-B", str(SCRIPT), *sys.argv[1:],
                       "--isolated-from", traffic.namespace(), "--scratch", scratch]
            return subprocess.run(command, timeout=260).returncode
    if (args.scratch is None or traffic.namespace() == args.isolated_from
            or [name for _, name in socket.if_nameindex()] != ["lo"] or os.getpid() != 1):
        raise traffic.LabError("未取得独立网络和进程命名空间")
    subprocess.run(["ip", "link", "set", "lo", "up"], check=True, timeout=3)
    for engine in traffic.ENGINES:
        binary = args.scratch / engine
        source = getattr(args, engine.replace("-", "_")).resolve(strict=True)
        shutil.copyfile(source, binary)
        binary.chmod(0o500)
        run_case(engine, binary, args.scratch / (engine + "-case"), args.real_deadline)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (AssertionError, OSError, subprocess.SubprocessError, traffic.LabError) as error:
        print(str(error), file=sys.stderr)
        sys.exit(2)
