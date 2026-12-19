#!/bin/bash
# Test the shipped systemd units in a disposable Linux system instance.
set -euo pipefail

if [[ ${1:-} == --boot ]]; then
    root=$2
    if [[ $$ -ne 1 || $root != /run/rd-systemd.* || $(realpath -- "$root") != "$root" ||
          $(cat /proc/self/cgroup) != "0::/" || $(readlink /proc/self/ns/net) == "$3" ]]; then
        echo "隔离实例未取得独立的进程、网络和 cgroup。" >&2
        exit 2
    fi
    mount --make-rprivate /
    mount --bind "$root" "$root"
    mount --bind /usr "$root/usr"
    mount -o remount,bind,ro "$root/usr"
    mount -t tmpfs -o mode=0755 tmpfs "$root/usr/local"
    install -D -m 0755 "$root/opt/rd/routedeck_guard.py" "$root/usr/local/libexec/routedeck_guard.py"
    mount --bind /proc "$root/proc"
    # A fresh container boot ID is visible only inside this instance.
    mount --bind "$root/opt/rd/boot-id" "$root/proc/sys/kernel/random/boot_id"
    mount -t sysfs -o ro sysfs "$root/sys"
    mount -t cgroup2 none "$root/sys/fs/cgroup"
    mount -t tmpfs -o mode=0755 tmpfs "$root/dev"
    mkdir -p "$root/dev/pts" "$root/dev/shm"
    mknod -m 666 "$root/dev/null" c 1 3
    mknod -m 666 "$root/dev/zero" c 1 5
    mknod -m 666 "$root/dev/random" c 1 8
    mknod -m 666 "$root/dev/urandom" c 1 9
    mknod -m 666 "$root/dev/tty" c 5 0
    ln -s /proc/self/fd "$root/dev/fd"
    ip link set lo up
    export container=routedeck-lab
    cd "$root"
    exec chroot "$root" /lib/systemd/systemd --unit=rd-lab.target --log-target=console --log-level=warning
fi

if [[ $# -ne 2 || $EUID -ne 0 ]]; then
    echo "用法：sudo bash lab/systemd_lab.sh <Linux sing-box 路径> <Linux Mihomo 路径>" >&2
    exit 2
fi

script=$(realpath -- "${BASH_SOURCE[0]}")
repo=$(dirname "$(dirname "$script")")
sing=$(realpath -- "$1")
mihomo=$(realpath -- "$2")
unset DBUS_SYSTEM_BUS_ADDRESS SYSTEMD_BUS_ADDRESS SYSTEMD_BUS_TIMEOUT
if [[ ${RD_SYSTEMD_DELEGATED:-} != 1 ]]; then
    exec systemd-run --wait --pipe --collect --property=Delegate=yes --property=RuntimeMaxSec=270 --setenv=RD_SYSTEMD_DELEGATED=1 /bin/bash "$script" "$sing" "$mihomo"
fi
if [[ $(cat /proc/self/cgroup) != 0::/system.slice/run-*.service ]]; then
    echo "需要 systemd 分配独立的临时服务 cgroup。" >&2
    exit 2
fi

root=$(mktemp -d /run/rd-systemd.XXXXXXXX)
launcher=
stop_instance() {
    if [[ -n $launcher ]]; then
        kill -KILL "$launcher" 2>/dev/null || true
        wait "$launcher" 2>/dev/null || true
        launcher=
    fi
}
cleanup() {
    stop_instance
    rm -rf -- "$root"
}
trap cleanup EXIT

mkdir -p "$root"/{etc/systemd/system/rd-lab.target.wants,usr,proc,sys,dev,run,var/lib,var/log,tmp,root,opt/rd}
chmod 1777 "$root/tmp"
for name in bin sbin lib lib64; do
    ln -s "usr/$name" "$root/$name"
done
printf 'root:x:0:0:root:/root:/bin/bash\nnobody:x:65534:65534:nobody:/nonexistent:/usr/sbin/nologin\n' > "$root/etc/passwd"
printf 'root:x:0:\nnogroup:x:65534:\n' > "$root/etc/group"
printf '[Unit]\nDescription=RouteDeck lab target\n' > "$root/etc/systemd/system/rd-lab.target"
printf 'ID=routedeck-lab\nPRETTY_NAME=RouteDeck-Lab\n' > "$root/etc/os-release"
: > "$root/etc/machine-id"
install -m 0755 "$sing" "$root/opt/rd/sing-box"
install -m 0755 "$mihomo" "$root/opt/rd/mihomo"
install -m 0644 "$repo"/lab/{systemd_case,traffic_lab,udp_fixture,replay,kernel_lab}.py "$root/opt/rd"
install -m 0644 "$repo/linux/routedeck_guard.py" "$root/opt/rd"
install -m 0644 "$repo"/linux/routedeck-rollback.{service,timer} "$root/etc/systemd/system"
ln -s ../routedeck-rollback.timer "$root/etc/systemd/system/rd-lab.target.wants/routedeck-rollback.timer"

inside() {
    nsenter -t "$child" -m -n -p -u -C -r -w -- /usr/bin/env -i PATH=/usr/bin:/usr/sbin:/bin HOME=/root LC_ALL=C "$@"
}
start_instance() {
    host_net=$(readlink /proc/self/ns/net)
    cat /proc/sys/kernel/random/uuid > "$root/opt/rd/boot-id"
    unshare --mount --net --uts --ipc --cgroup --pid --fork --kill-child --mount-proc /bin/bash "$script" --boot "$root" "$host_net" > "$root/boot.log" 2>&1 &
    launcher=$!
    for _ in $(seq 1 100); do
        child=$(cat "/proc/$launcher/task/$launcher/children" 2>/dev/null | awk '{print $1}') || break
        # Only enter after PID 1 has changed its root to the disposable filesystem.
        if [[ -n $child && $(readlink "/proc/$child/root" || true) == "$root" ]] &&
            timeout 2s nsenter -t "$child" -m -n -p -u -C -r -w -- /usr/bin/systemctl is-active --quiet rd-lab.target 2>/dev/null; then
            return
        fi
        sleep 0.15
    done
    cat "$root/boot.log" >&2
    exit 2
}

start_instance
inside /usr/bin/python3 -B /opt/rd/systemd_case.py prepare
stop_instance
start_instance
inside /usr/bin/python3 -B /opt/rd/systemd_case.py recovered
