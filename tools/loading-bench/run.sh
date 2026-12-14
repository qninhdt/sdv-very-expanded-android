#!/usr/bin/env bash
set -euo pipefail
ulimit -c 0
before=$(realpath "$1")
after=$(realpath "$2")
save=$(realpath "$3")
cd "$(dirname "$0")"
export DOTNET_TieredPGO=0
dotnet build -c Release -v:q
sha256sum "$before" "$after" "$save" "../../smapi/src/SMAPI/bin/Android Release/"{StardewValley,StardewModdingAPI}.dll
run() {
    echo "$1 $2"
    dotnet bin/Release/net11.0/bench.dll "$3" "$save" "$2" "${@:4}"
}
for mode in menu direct; do
    for i in {1..5}; do
        if ((i%2)); then
            run before "$mode" "$before"
            run after "$mode" "$after"
        else
            run after "$mode" "$after"
            run before "$mode" "$before"
        fi
    done
done
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
for state in immediate warm; do
    for variant in before after; do
        echo "$variant $state"
        run "$variant" menu "${!variant}" verify "$state" > "$tmp/$variant"
        grep -E "^(warm|write)" "$tmp/$variant"
        grep -x verified "$tmp/$variant"
        grep -E '^([0-9A-F]{64}|unknown .+)$' "$tmp/$variant" > "$tmp/$variant.check"
        test "$(grep -cE '^[0-9A-F]{64}$' "$tmp/$variant.check")" = 2
    done
    diff -u "$tmp/before.check" "$tmp/after.check"
done
cat "$tmp/after.check"
