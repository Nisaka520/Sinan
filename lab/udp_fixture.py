"""Loopback SOCKS5 and synthetic DNS fixtures for the isolated traffic lab."""
from contextlib import contextmanager
import socket
import socketserver
import struct
import threading

HOST = "127.0.0.1"
QUESTION_NAMES = (b"\x09routedeck\x04test\0", b"\x09routefail\x04test\0", b"\x09routeback\x04test\0")
DNS_TYPES = {1: (socket.AF_INET, "192.0.2.1", "192.0.2.2"),
             28: (socket.AF_INET6, "2001:db8::1", "2001:db8::2")}


def address(host, port):
    family = socket.AF_INET6 if host == "::1" else socket.AF_INET
    return bytes((4 if family == socket.AF_INET6 else 1,)) + socket.inet_pton(family, host) + struct.pack("!H", port)


def recv_address(read):
    kind = read(1)
    if kind == b"\x01":
        host = socket.inet_ntop(socket.AF_INET, read(4))
    elif kind == b"\x04":
        host = socket.inet_ntop(socket.AF_INET6, read(16))
    else:
        raise ValueError("预期回环 IP 地址")
    return host, struct.unpack("!H", read(2))[0]


def question(qtype, transaction=0x5244, name=0):
    return (struct.pack("!6H", transaction, 0x0100, 1, 0, 0, 0)
            + QUESTION_NAMES[name] + struct.pack("!HH", qtype, 1))


def answer(query, mode):
    if len(query) != len(question(1)):
        return None
    transaction = struct.unpack("!H", query[:2])[0]
    qtype = struct.unpack("!H", query[-4:-2])[0]
    if qtype not in DNS_TYPES or query[12:-4] not in QUESTION_NAMES:
        return None
    name = QUESTION_NAMES.index(query[12:-4])
    if query != question(qtype, transaction, name):
        return None
    family, direct, proxy = DNS_TYPES[qtype]
    data = socket.inet_pton(family, direct if mode == "direct" else proxy)
    header = struct.pack("!6H", transaction, 0x8180, 1, 1, 0, 0)
    return header + query[12:] + b"\xc0\x0c" + struct.pack("!HHIH", qtype, 1, 0, len(data)) + data


class UDPServer(socketserver.UDPServer):
    allow_reuse_address = True


class UDP6Server(UDPServer):
    address_family = socket.AF_INET6


class DNSHandler(socketserver.BaseRequestHandler):
    def handle(self):
        data, transport = self.request
        prefix = self.server.prefix
        if not data.startswith(prefix):
            return
        reply = answer(data[len(prefix):], self.server.mode)
        if reply is not None:
            self.server.hits.append(data)
            transport.sendto(prefix + reply, self.client_address)


class ControlServer(socketserver.ThreadingTCPServer):
    daemon_threads = True
    allow_reuse_address = True


class Associate(socketserver.StreamRequestHandler):
    def handle(self):
        self.connection.settimeout(5)
        try:
            if self.rfile.read(3) != b"\x05\x01\x00":
                return
            self.wfile.write(b"\x05\x00")
            if self.rfile.read(3) != b"\x05\x03\x00":
                return
            recv_address(self.rfile.read)
            self.wfile.write(b"\x05\x00\x00" + address(HOST, self.server.server_address[1]))
            self.rfile.read(1)
        except (OSError, ValueError, struct.error):
            pass


@contextmanager
def serving(server):
    thread = threading.Thread(target=server.serve_forever, daemon=True,
                              kwargs={"poll_interval": 0.05})
    thread.start()
    try:
        yield
    finally:
        server.shutdown()
        thread.join()


@contextmanager
def fixture(mode, host=HOST, target=None, port=0):
    if mode == "direct":
        listener = UDP6Server if host == "::1" else UDPServer
        with listener((host, port), DNSHandler) as server:
            server.prefix, server.mode, server.hits = b"", mode, []
            with serving(server):
                yield server
    else:
        with ControlServer((HOST, port), Associate) as control:
            with UDPServer(control.server_address, DNSHandler) as relay:
                relay.prefix = b"\0\0\0" + address(*target)
                relay.mode, relay.hits = mode, []
                control.hits = relay.hits
                with serving(control), serving(relay):
                    # Close both sockets when simulating upstream failure.
                    control.relay = relay
                    yield control
