#!/bin/sh
# Wraps Hearthstone's executable so Battle.net's "Play" starts it through BepInEx (HSFast).
# Re-run after every Hearthstone update (the patcher restores the original binary).
# Run with "uninstall" to restore the original.
set -e
G="$(cd "$(dirname "$0")" && pwd)"
B="$G/Hearthstone.app/Contents/MacOS"

if [ "$1" = "uninstall" ]; then
    [ -f "$B/Hearthstone.real" ] && mv -f "$B/Hearthstone.real" "$B/Hearthstone"
    echo "Restored original Hearthstone"; exit 0
fi

# Already wrapped and the real binary is present: nothing to do.
if [ -f "$B/Hearthstone.real" ] && head -c 2 "$B/Hearthstone" | grep -q '#!'; then
    echo "Already installed"; exit 0
fi

mv -f "$B/Hearthstone" "$B/Hearthstone.real"
cat > "$B/Hearthstone" <<EOF
#!/bin/sh
exec "$G/run_bepinex.sh" "$B/Hearthstone.real" "\$@"
EOF
chmod +x "$B/Hearthstone"
echo "Installed: launch Hearthstone from Battle.net as usual"
