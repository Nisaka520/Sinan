# Embedded optional password transport. Only the fixed gateway script follows
# the local header. Neither the header nor a shell command comes from WebView.
import json
import os
import socket
import sys

try:
    import paramiko
except ImportError:
    sys.exit(51)


def run():
    profile = json.loads(sys.stdin.buffer.readline(8192))
    script = sys.stdin.buffer.read(16385)
    if len(script) > 16384:
        return 54
    address, port = profile['address'], profile['port']
    lookup = address if port == 22 else '[%s]:%d' % (address, port)
    with paramiko.SSHClient() as client:
        try:
            client.load_host_keys(os.path.expanduser('~/.ssh/known_hosts'))
            client.set_missing_host_key_policy(paramiko.RejectPolicy())
            if not client.get_host_keys().lookup(lookup):
                return 52
        except Exception:
            return 52
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
            sock.settimeout(5)
            sock.bind((profile['source'], 0))
            sock.connect((address, port))
            try:
                client.connect(address, port=port, username=profile['user'], sock=sock,
                               password=profile.pop('password'), allow_agent=False,
                               look_for_keys=False, timeout=5, banner_timeout=5, auth_timeout=5)
            except paramiko.BadHostKeyException:
                return 52
            except paramiko.AuthenticationException:
                return 53
            stdin, stdout, _ = client.exec_command('sh -s', timeout=10)
            stdin.write(script)
            stdin.channel.shutdown_write()
            reply = stdout.read(8193)
            if len(reply) > 8192 or stdout.channel.recv_exit_status() != 0:
                return 54
            sys.stdout.buffer.write(reply)
            return 0


if __name__ == '__main__':
    try:
        sys.exit(run())
    except Exception:
        sys.exit(55)
