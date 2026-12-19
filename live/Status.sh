# Sent to sh over stdin. No arguments or user text are interpolated.
export LC_ALL=C
os=$(uname -s) || exit 42
[ "$os" = Linux ] || exit 42
release=$(uname -r) || exit 43
read -r up rest < /proc/uptime || exit 43
printf 'kernel=%s\nuptime=%s\n' "$release" "${up%%.*}"
for unit in mihomo sing-box AdGuardHome hostapd
do
    state=unknown
    if command -v systemctl >/dev/null 2>&1; then
        loaded=$(systemctl --no-pager show -p LoadState --value "$unit.service" 2>/dev/null)
        case "$loaded" in
            not-found) state=missing ;;
            masked) state=masked ;;
            loaded)
                current=$(systemctl --no-pager is-active "$unit.service" 2>/dev/null)
                case "$current" in
                    active|inactive|failed|activating|deactivating|reloading) state=$current ;;
                esac ;;
        esac
    fi
    printf '%s=%s\n' "$unit" "$state"
done
