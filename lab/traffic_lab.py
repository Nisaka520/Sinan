"""Run anonymous process rules against local TCP fixtures on Linux."""
import argparse
from contextlib import contextmanager
import json
import os
from pathlib import Path
import shutil
import socket
import socketserver
import struct
import subprocess
import sys
import tempfile
import threading
import time

import replay

HOST = "127.0.0.1"
ENGINES = ("sing-box", "mihomo")
DROP = ["setpriv", "--no-new-privs", "--bounding-set=-all",
        "--inh-caps=-all", "--ambient-caps=-all", "--"]


class LabError(RuntimeError):
    pass


def namespace():
    return os.readlink("/proc/self/ns/net")


def read_exact(conn, length):
    data = bytearray()
    while len(data) < length:
        chunk = conn.recv(length - len(data))
        if not chunk:
            raise EOFError
        data.extend(chunk)
    return bytes(data)


def client(inbound, target_host, target_port):
    with socket.create_connection((HOST, inbound), timeout=3) as conn:
        conn.sendall(b"\x05\x01\x00")
        if read_exact(conn, 2) != b"\x05\x00":
            raise LabError("SOCKS 握手失败")
        family, kind = (socket.AF_INET6, 4) if target_host == "::1" else (socket.AF_INET, 1)
        wire = (bytes((5, 1, 0, kind)) + socket.inet_pton(family, target_host)
                + struct.pack("!H", target_port))
        try:
            conn.sendall(wire)
            version, result, reserved, address = read_exact(conn, 4)
            if version != 5 or reserved:
                raise LabError("SOCKS 回复格式错误")
            if result:
                return "closed"
            length = {1: 4, 4: 16}.get(address)
            if address == 3:
                length = read_exact(conn, 1)[0]
            if length is None:
                raise LabError("SOCKS 地址类型错误")
            read_exact(conn, length + 2)
            conn.sendall(b"GET /fixture HTTP/1.1\r\nHost: localhost\r\n\r\n")
            with conn.makefile("rb") as response:
                raw = response.read(4096)
        except (EOFError, ConnectionResetError, BrokenPipeError):
            return "closed"
        except socket.timeout:
            return "timeout"
    if not raw:
        return "closed"
    marker = raw.partition(b"\r\n\r\n")[2]
    if marker not in (b"direct", b"proxy"):
        raise LabError("测试回执无效")
    return marker.decode("ascii")


class Listener(socketserver.ThreadingTCPServer):
    daemon_threads = True
    allow_reuse_address = True


class IPv6Listener(Listener):
    address_family = socket.AF_INET6


class Fixture(socketserver.StreamRequestHandler):
    def handle(self):
        self.connection.settimeout(3)
        try:
            if self.server.mode == "proxy":
                host, port = self.server.target
                address = "[::1]" if host == "::1" else host
                authority = f"{address}:{port}".encode("ascii")
                if self.request_line() != b"CONNECT " + authority:
                    return
                self.wfile.write(b"HTTP/1.1 200 Connection established\r\n\r\n")
            if self.request_line() != b"GET /fixture":
                return
            body = self.server.mode.encode("ascii")
            self.server.hits.append(body)
            self.wfile.write(b"HTTP/1.1 200 OK\r\nConnection: close\r\nContent-Length: "
                             + str(len(body)).encode("ascii") + b"\r\n\r\n" + body)
        except (OSError, EOFError):
            return

    def request_line(self):
        first, _, _ = self.rfile.readline(1024).strip().rpartition(b" ")
        for _ in range(32):
            line = self.rfile.readline(1024)
            if line == b"\r\n":
                return first
            if not line or not line.endswith(b"\n"):
                break
        raise EOFError


@contextmanager
def fixture(mode, host=HOST, target=None, port=0):
    listener = IPv6Listener if host == "::1" else Listener
    with listener((host, port), Fixture) as server:
        server.mode, server.target, server.hits = mode, target, []
        thread = threading.Thread(target=server.serve_forever, daemon=True,
                                  kwargs={"poll_interval": 0.05})
        thread.start()
        try:
            yield server
        finally:
            server.shutdown()
            thread.join()


def runtime_config(policy, engine, inbound, upstream):
    generated = replay.round_trip(policy)[engine]
    if engine == "sing-box":
        config = json.loads(generated)
        config["inbounds"] = [{"type": "socks", "listen": HOST, "listen_port": inbound}]
        config["outbounds"][1] = {"type": "http", "tag": "PROXY",
                                  "server": HOST, "server_port": upstream}
        return json.dumps(config).encode("ascii")
    # Keep the generated rule list and final MATCH. PROXY selects the loopback fixture.
    rules = generated.decode("ascii").split("rules:\n", 1)[1]
    return f"""mode: rule
log-level: debug
ipv6: true
allow-lan: false
bind-address: "{HOST}"
socks-port: {inbound}
find-process-mode: always
proxies:
  - name: LAB
    type: http
    server: {HOST}
    port: {upstream}
proxy-groups:
  - name: PROXY
    type: select
    proxies:
      - LAB
rules:
{rules}""".encode("ascii")


@contextmanager
def running(engine, binary, payload, config, port, work):
    with (work / "engine.log").open("w+b") as log:
        env = {"PATH": "/usr/bin:/bin", "HOME": str(work), "XDG_CONFIG_HOME": str(work),
               "GOMAXPROCS": "2"}
        config.write_bytes(payload)
        command = (["run", "-c", str(config)] if engine == "sing-box"
                   else ["-d", str(work), "-f", str(config)])
        with subprocess.Popen(DROP + [str(binary), *command], cwd=work, env=env,
                              stdin=subprocess.DEVNULL, stdout=log,
                              stderr=subprocess.STDOUT) as process:
            try:
                deadline = time.monotonic() + 15
                while time.monotonic() < deadline:
                    if process.poll() is not None:
                        break
                    try:
                        with socket.create_connection((HOST, port), timeout=0.1):
                            break
                    except OSError:
                        time.sleep(0.05)
                else:
                    raise LabError(f"{engine} 启动超时")
                if process.poll() is not None:
                    raise LabError(f"{engine} 启动失败")
                yield
            except LabError as error:
                log.seek(0)
                detail = log.read(8192).decode(errors="replace")
                raise LabError(f"{error}\n{detail}") from error
            finally:
                if process.poll() is None:
                    process.terminate()
                    try:
                        process.wait(timeout=3)
                    except subprocess.TimeoutExpired:
                        process.kill()


def simulate(engine, binary, work, target_host):
    clients = []
    for index in range(1, 5):
        binary_path = work / f"rd{index:03d}.exe"
        shutil.copy2(sys.executable, binary_path)
        clients.append(binary_path)
    cases = [
        ("before", replay.Policy("DIRECT", ((1, "DIRECT"), (2, "PROXY"), (3, "REJECT"))),
         ("direct", "proxy", "closed", "direct")),
        ("after", replay.Policy("PROXY", ((1, "PROXY"), (2, "REJECT"), (3, "DIRECT"))),
         ("proxy", "closed", "direct", "proxy")),
    ]
    for stage, policy, expected in cases:
        stage_dir = work / stage
        stage_dir.mkdir()
        with fixture("direct", target_host) as direct, fixture("proxy", target=direct.server_address[:2]) as proxy:
            with socket.socket() as candidate:
                candidate.bind((HOST, 0))
                inbound = candidate.getsockname()[1]
            target, upstream = direct.server_address[1], proxy.server_address[1]
            config = runtime_config(policy, engine, inbound, upstream)
            with running(engine, binary, config, stage_dir / "config", inbound, stage_dir):
                def query(executable):
                    command = DROP + [str(executable), "-Bs", str(Path(__file__).resolve()), "--client",
                                      str(inbound), target_host, str(target)]
                    env = {"PATH": "/usr/bin:/bin", "HOME": str(work)}
                    result = subprocess.run(command, env=env, capture_output=True, text=True, timeout=6)
                    if result.returncode:
                        raise LabError(result.stderr.strip() or "测试客户端退出")
                    return result.stdout.strip()

                # Some engines open the listener before the outbound provider is ready.
                deadline = time.monotonic() + 15
                while time.monotonic() < deadline:
                    observed = query(clients[3])
                    if observed == expected[3]:
                        break
                    time.sleep(0.15)
                else:
                    raise LabError(f"{engine} {stage} 默认出口未就绪，最后回执为 {observed}")
                direct.hits.clear()
                proxy.hits.clear()
                actual = tuple(query(program) for program in clients)
                if actual != expected:
                    raise LabError(f"{engine} {stage} 预期 {expected}，实测 {actual}")
                if (len(direct.hits), len(proxy.hits)) != (expected.count("direct"), expected.count("proxy")):
                    raise LabError(f"{engine} {stage} 出口计数与回执不一致")
                family = "IPv6" if target_host == "::1" else "IPv4"
                print(f"{engine} {family} {stage} {' '.join(actual)}", flush=True)
                if stage == "after":
                    proxy.shutdown()
                    proxy.server_close()
                    outcome = query(clients[0])
                    if outcome not in ("closed", "timeout") or len(direct.hits) != expected.count("direct"):
                        raise LabError(f"{engine} 代理故障时意外改走直连")
                    if query(clients[2]) != "direct":
                        raise LabError(f"{engine} 代理故障时直连规则无法使用")
                    print(f"{engine} {family} upstream-unavailable {outcome} direct", flush=True)
                    with fixture("proxy", target=direct.server_address[:2], port=upstream) as restored:
                        after = (query(clients[0]), query(clients[3]))
                        if after != ("proxy", "proxy") or len(restored.hits) != 2:
                            raise LabError(f"{engine} 上游恢复后代理规则与默认代理未恢复")
                    print(f"{engine} {family} upstream-restored proxy proxy", flush=True)


def main():
    if len(sys.argv) == 5 and sys.argv[1] == "--client" and sys.argv[3] in (HOST, "::1"):
        print(client(int(sys.argv[2]), sys.argv[3], int(sys.argv[4])))
        return 0
    parser = argparse.ArgumentParser(description="在 Linux 的隔离网络中测试代理内核的本地 TCP 规则")
    for engine in ENGINES:
        parser.add_argument("--" + engine, type=Path, required=True, help="已核验的 Linux 可执行文件")
    parser.add_argument("--isolated-from", help=argparse.SUPPRESS)
    parser.add_argument("--scratch", type=Path, help=argparse.SUPPRESS)
    args = parser.parse_args()
    if sys.platform != "linux":
        parser.error("请在 Linux 或 WSL2 中执行。")
    if args.isolated_from is None:
        if os.geteuid() != 0:
            parser.error("创建隔离网络与挂载命名空间需要 Linux 管理员权限。")
        with tempfile.TemporaryDirectory(prefix="rd-traffic-") as tmp:
            command = ["unshare", "--net", "--mount", "--pid", "--fork", "--kill-child", "--mount-proc",
                       sys.executable, "-B", str(Path(__file__).resolve()), *sys.argv[1:],
                       "--isolated-from", namespace(), "--scratch", tmp]
            return subprocess.run(command, timeout=220).returncode
    if (args.scratch is None or namespace() == args.isolated_from
            or [name for _, name in socket.if_nameindex()] != ["lo"] or os.getpid() != 1):
        raise LabError("未取得独立网络和进程命名空间。")
    subprocess.run(["ip", "link", "set", "lo", "up"], check=True, timeout=3)
    for engine in ENGINES:
        source = getattr(args, engine.replace("-", "_")).resolve(strict=True)
        binary = args.scratch / engine
        shutil.copyfile(source, binary)
        binary.chmod(0o500)
        for target_host, name in ((HOST, "ipv4"), ("::1", "ipv6")):
            work = args.scratch / f"{engine}-{name}"
            work.mkdir()
            simulate(engine, binary, work, target_host)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (LabError, OSError, subprocess.SubprocessError) as error:
        print(str(error), file=sys.stderr)
        sys.exit(2)
