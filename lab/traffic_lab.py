"""Run anonymous process rules against local fixtures on Linux."""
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
import udp_fixture

HOST = "127.0.0.1"
ENGINES = ("sing-box", "mihomo")
DROP = ["setpriv", "--no-new-privs", "--bounding-set=-all",
        "--inh-caps=-all", "--ambient-caps=-all", "--"]


class LabError(RuntimeError):
    pass


def namespace():
    return os.readlink("/proc/self/ns/net")


def process_environment(work):
    env = {"HOME": str(work), "XDG_CONFIG_HOME": str(work), "GOMAXPROCS": "2"}
    if os.name == "nt":
        system_root = Path(os.environ["SystemRoot"])
        env.update({"SystemRoot": str(system_root), "TEMP": str(work), "TMP": str(work),
                    "USERPROFILE": str(work), "APPDATA": str(work), "LOCALAPPDATA": str(work),
                    "PYTHONHOME": sys.base_prefix,
                    "PATH": os.pathsep.join((sys.base_prefix, str(system_root / "System32")))})
    else:
        env["PATH"] = "/usr/bin:/bin"
    return env


def process_options():
    return {"creationflags": subprocess.CREATE_NO_WINDOW} if os.name == "nt" else {}


def process_command(*args):
    return list(args) if os.name == "nt" else DROP + list(args)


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


def udp_client(inbound, target_host, target_port, transaction):
    with socket.create_connection((HOST, inbound), timeout=3) as control, socket.socket(type=socket.SOCK_DGRAM) as udp:
        udp.bind((HOST, 0))
        udp.settimeout(0.8)
        control.sendall(b"\x05\x01\x00")
        if read_exact(control, 2) != b"\x05\x00":
            raise LabError("SOCKS UDP 握手失败")
        control.sendall(b"\x05\x03\x00" + udp_fixture.address(*udp.getsockname()))
        try:
            if read_exact(control, 3) != b"\x05\x00\x00":
                return "closed"
            relay, port = udp_fixture.recv_address(lambda length: read_exact(control, length))
            if relay not in (HOST, "0.0.0.0"):
                raise LabError("SOCKS UDP 中继地址不在 IPv4 回环")
            udp.connect((HOST, port))
            prefix = b"\0\0\0" + udp_fixture.address(target_host, target_port)
            qtype = 28 if target_host == "::1" else 1
            query = udp_fixture.question(qtype, transaction)
            udp.send(prefix + query)
            response = udp.recv(4096)
        except (EOFError, ConnectionResetError, ConnectionRefusedError, BrokenPipeError):
            return "closed"
        except socket.timeout:
            return "timeout"
    for mode in ("direct", "proxy"):
        if response == prefix + udp_fixture.answer(query, mode):
            return mode
    raise LabError("DNS 回执与目标或请求不一致")


def available_port(kind=socket.SOCK_STREAM):
    with socket.socket(type=kind) as candidate:
        candidate.bind((HOST, 0))
        return candidate.getsockname()[1]


def resolver_config(engine, listen, upstream):
    if engine == "sing-box":
        return json.dumps({
            "log": {"disabled": True},
            "dns": {"servers": [{"type": "udp", "tag": "fixture", "server": HOST,
                                 "server_port": upstream}], "final": "fixture", "disable_cache": True},
            "inbounds": [{"type": "direct", "listen": HOST, "listen_port": listen, "network": "udp"}],
            "route": {"rules": [{"action": "hijack-dns"}]},
        }).encode("ascii")
    return f"""log-level: info
ipv6: true
dns:
  enable: true
  listen: {HOST}:{listen}
  ipv6: true
  enhanced-mode: redir-host
  nameserver:
    - udp://{HOST}:{upstream}
  default-nameserver:
    - udp://{HOST}:{upstream}
  use-hosts: false
  use-system-hosts: false
""".encode("ascii")


def resolver_probe(port, qtype, transaction, name):
    query = udp_fixture.question(qtype, transaction, name)
    with socket.socket(type=socket.SOCK_DGRAM) as conn:
        conn.connect((HOST, port))
        conn.settimeout(0.4)
        try:
            conn.send(query)
            reply = conn.recv(4096)
        except (socket.timeout, ConnectionRefusedError, ConnectionResetError):
            return "timeout"
    expected = udp_fixture.answer(query, "direct")
    # Engines may re-encode the owner name or adjust header flags.
    if len(reply) < 12:
        raise LabError("内核 DNS 响应太短")
    tx, flags, questions, answers = struct.unpack("!4H", reply[:8])
    if tx == transaction and flags & 0x8000 and flags & 0xF == 2 and answers == 0:
        return "servfail"
    length = 4 if qtype == 1 else 16
    if (tx != transaction or not flags & 0x8000 or flags & 0x000F or
            questions != 1 or answers != 1 or reply[-length:] != expected[-length:]):
        raise LabError(f"内核 DNS 响应不符合预期，ID={tx}，flags={flags:04x}，"
                       f"问答数={questions}/{answers}，类型={qtype}，样本={name}")
    return "answer"


def simulate_resolver(engine, binary, work):
    work.mkdir()
    port = available_port(socket.SOCK_DGRAM)
    with udp_fixture.fixture("direct") as upstream:
        server_port = upstream.server_address[1]
        config = resolver_config(engine, port, server_port)
        with running(engine, binary, config, work / "config", None, work):
            verify_dns_answers(port, upstream, name=0)
            print(f"{engine} resolver A AAAA", flush=True)
            upstream.shutdown()
            upstream.server_close()
            outage = tuple(resolver_probe(port, qtype, 31000 + qtype, name=1) for qtype in (1, 28))
            if any(result not in ("timeout", "servfail") for result in outage):
                raise LabError(f"{engine} DNS 上游不可用时返回了地址")
            print(f"{engine} resolver unavailable {' '.join(outage)}", flush=True)
            with udp_fixture.fixture("direct", port=server_port) as restored:
                verify_dns_answers(port, restored, name=2)
            print(f"{engine} resolver restored A AAAA", flush=True)


def verify_dns_answers(port, upstream, name):
    for qtype in (1, 28):
        deadline = time.monotonic() + 12
        transaction = 30000 + name * 100 + qtype
        while time.monotonic() < deadline:
            if resolver_probe(port, qtype, transaction, name) == "answer":
                break
        else:
            raise LabError(f"DNS 类型 {qtype} 未收到回执")
        if not any(hit[12:] == udp_fixture.question(qtype, name=name)[12:] for hit in upstream.hits):
            raise LabError(f"DNS 类型 {qtype} 未到达本地解析上游")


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


def runtime_config(policy, engine, inbound, upstream, use_udp=False):
    generated = replay.round_trip(policy)[engine]
    if engine == "sing-box":
        config = json.loads(generated)
        config["inbounds"] = [{"type": "socks", "listen": HOST, "listen_port": inbound}]
        config["outbounds"][1] = {"type": "socks" if use_udp else "http", "tag": "PROXY",
                                  "server": HOST, "server_port": upstream}
        return json.dumps(config).encode("ascii")
    # Keep the generated rule list and final MATCH. PROXY selects the loopback fixture.
    rules = generated.decode("ascii").split("rules:\n", 1)[1]
    outbound = "socks5\n    udp: true" if use_udp else "http"
    return f"""mode: rule
log-level: debug
ipv6: true
allow-lan: false
bind-address: "{HOST}"
socks-port: {inbound}
find-process-mode: always
proxies:
  - name: LAB
    type: {outbound}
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
        env = process_environment(work)
        config.write_bytes(payload)
        command = (["run", "-c", str(config)] if engine == "sing-box"
                   else ["-d", str(work), "-f", str(config)])
        with subprocess.Popen(process_command(str(binary), *command), cwd=work, env=env,
                              stdin=subprocess.DEVNULL, stdout=log,
                              stderr=subprocess.STDOUT, **process_options()) as process:
            try:
                deadline = time.monotonic() + 15
                while port is not None and time.monotonic() < deadline:
                    if process.poll() is not None:
                        break
                    try:
                        with socket.create_connection((HOST, port), timeout=0.1):
                            break
                    except OSError:
                        time.sleep(0.05)
                else:
                    if port is not None:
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


def simulate(engine, binary, work, target_host, use_udp=False):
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
    open_fixture = udp_fixture.fixture if use_udp else fixture
    for stage, policy, expected in cases:
        stage_dir = work / stage
        stage_dir.mkdir()
        with open_fixture("direct", target_host) as direct, open_fixture("proxy", target=direct.server_address[:2]) as proxy:
            inbound = available_port()
            target, upstream = direct.server_address[1], proxy.server_address[1]
            config = runtime_config(policy, engine, inbound, upstream, use_udp)
            with running(engine, binary, config, stage_dir / "config", inbound, stage_dir):
                transaction = 0

                def query(executable):
                    nonlocal transaction
                    option = "--udp-client" if use_udp else "--client"
                    command = process_command(str(executable), "-Bs", str(Path(__file__).resolve()), option,
                                              str(inbound), target_host, str(target))
                    if use_udp:
                        transaction += 1
                        command.append(str(transaction))
                    result = subprocess.run(command, env=process_environment(work), capture_output=True,
                                            text=True, timeout=6, **process_options())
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
                checked = tuple("closed" if use_udp and result == "timeout" else result for result in actual)
                if checked != expected:
                    raise LabError(f"{engine} {stage} 预期 {expected}，实测 {actual}")
                if (len(direct.hits), len(proxy.hits)) != (expected.count("direct"), expected.count("proxy")):
                    raise LabError(f"{engine} {stage} 出口计数与回执不一致")
                family = "IPv6" if target_host == "::1" else "IPv4"
                if use_udp:
                    family += " UDP/DNS"
                print(f"{engine} {family} {stage} {' '.join(actual)}", flush=True)
                if stage == "after":
                    proxy.shutdown()
                    proxy.server_close()
                    if use_udp:
                        proxy.relay.shutdown()
                        proxy.relay.server_close()
                    outcome = (query(clients[0]), query(clients[3]))
                    if (any(result not in ("closed", "timeout") for result in outcome)
                            or len(direct.hits) != expected.count("direct")):
                        raise LabError(f"{engine} 代理故障时意外改走直连")
                    if query(clients[2]) != "direct":
                        raise LabError(f"{engine} 代理故障时直连规则无法使用")
                    print(f"{engine} {family} upstream-unavailable {' '.join(outcome)} direct", flush=True)
                    with open_fixture("proxy", target=direct.server_address[:2], port=upstream) as restored:
                        after = (query(clients[0]), query(clients[3]))
                        # An engine may retry the old UDP transaction after the upstream returns.
                        if use_udp:
                            received = {int.from_bytes(hit[len(restored.relay.prefix):][:2], "big")
                                        for hit in restored.hits}
                            matched = {transaction - 1, transaction} <= received
                        else:
                            matched = len(restored.hits) == 2
                        if after != ("proxy", "proxy") or not matched:
                            raise LabError(f"{engine} 上游恢复后代理规则与默认代理未恢复")
                    print(f"{engine} {family} upstream-restored proxy proxy", flush=True)


def simulate_suite(args, root):
    protocols = ("tcp", "udp", "dns") if args.protocol == "all" else (args.protocol,)
    for engine in ENGINES:
        source = getattr(args, engine.replace("-", "_")).resolve(strict=True)
        binary = source
        if os.name != "nt":
            binary = root / engine
            shutil.copyfile(source, binary)
            binary.chmod(0o500)
        for protocol in protocols:
            if protocol == "dns":
                simulate_resolver(engine, binary, root / f"{engine}-dns")
                continue
            for target_host, name in ((HOST, "ipv4"), ("::1", "ipv6")):
                work = root / f"{engine}-{protocol}-{name}"
                work.mkdir()
                simulate(engine, binary, work, target_host, protocol == "udp")


def main():
    if len(sys.argv) == 5 and sys.argv[1] == "--client" and sys.argv[3] in (HOST, "::1"):
        print(client(int(sys.argv[2]), sys.argv[3], int(sys.argv[4])))
        return 0
    if len(sys.argv) == 6 and sys.argv[1] == "--udp-client" and sys.argv[3] in (HOST, "::1"):
        print(udp_client(int(sys.argv[2]), sys.argv[3], int(sys.argv[4]), int(sys.argv[5])))
        return 0
    parser = argparse.ArgumentParser(description="在 Linux 的隔离网络中测试代理内核的 TCP 与 UDP 规则")
    for engine in ENGINES:
        parser.add_argument("--" + engine, type=Path, required=True, help="已核验的 Linux 可执行文件")
    parser.add_argument("--protocol", choices=("tcp", "udp", "dns", "all"), default="all")
    parser.add_argument("--windows-loopback", action="store_true",
                        help="在 Windows 上仅使用回环和匿名测试进程")
    parser.add_argument("--isolated-from", help=argparse.SUPPRESS)
    parser.add_argument("--scratch", type=Path, help=argparse.SUPPRESS)
    args = parser.parse_args()
    if args.windows_loopback:
        if os.name != "nt":
            parser.error("--windows-loopback 仅支持 Windows。")
        with tempfile.TemporaryDirectory(prefix="rd-win-traffic-") as directory:
            simulate_suite(args, Path(directory))
        return 0
    if sys.platform != "linux":
        parser.error("请在 Linux 或 WSL2 中执行。")
    if args.isolated_from is None:
        if os.geteuid() != 0:
            parser.error("创建隔离网络与挂载命名空间需要 Linux 管理员权限。")
        with tempfile.TemporaryDirectory(prefix="rd-traffic-") as tmp:
            command = ["unshare", "--net", "--mount", "--pid", "--fork", "--kill-child", "--mount-proc",
                       sys.executable, "-B", str(Path(__file__).resolve()), *sys.argv[1:],
                       "--isolated-from", namespace(), "--scratch", tmp]
            return subprocess.run(command, timeout=300).returncode
    if (args.scratch is None or namespace() == args.isolated_from
            or [name for _, name in socket.if_nameindex()] != ["lo"] or os.getpid() != 1):
        raise LabError("未取得独立网络和进程命名空间。")
    subprocess.run(["ip", "link", "set", "lo", "up"], check=True, timeout=3)
    simulate_suite(args, args.scratch)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (LabError, OSError, subprocess.SubprocessError) as error:
        print(str(error), file=sys.stderr)
        sys.exit(2)
