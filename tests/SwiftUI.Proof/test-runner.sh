#!/bin/bash
# Exercise the failure path without Xcode or a real device.
set -eu
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cp "$(dirname "$0")/run.sh" "$work/"
cd "$work"
mkdir obj
cat > xcrun <<'STUB'
#!/bin/bash
case "$2" in
    create) echo test-simulator ;;
    launch)
        [[ "$3" == --console ]] || exit 2
        echo 'proof exited before reporting a result' >&2
        exit 1 ;;
    shutdown|delete) echo "$2 $3" >> cleanup ;;
esac
STUB
chmod +x xcrun
if PATH="$work:$PATH" bash run.sh > output 2>&1; then
    echo "Expected a failed scenario." >&2
    exit 1
fi
grep -q 'proof exited before reporting a result' output
grep -q 'Simulator console exited' output
printf 'shutdown test-simulator\ndelete test-simulator\n' | diff - cleanup
