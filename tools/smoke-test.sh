#!/usr/bin/env bash
# End-to-end check: sends tests over a real SRT connection on this machine and measures what arrives, then writes a
# file and checks that too.   tools/smoke-test.sh <path to sisignal>
set -euo pipefail
B=$(realpath "$1"); D=$(mktemp -d); trap 'rm -rf "$D"' EXIT; cd "$D"
O="--size 1280x720 --kbps 4000 --check 7"
P=()
"$B" loop bars-rp219 hlg-bars ball chan-51 sync-late-100 $O & P+=($!)
"$B" loop hevc-main10 mpeg2 fps-50 cc-popon cc-cc3 $O --port 9100 & P+=($!)
"$B" loop bars-rp219 --passphrase "smoke test phrase" $O --port 9200
"$B" loop loss-2 jitter-10 delay-40 $O --port 9300
for p in "${P[@]}"; do wait "$p"; done
"$B" send sync-basic --to "$D/clip.ts" --seconds 6 --size 1280x720
"$B" check "$D/clip.ts" --seconds 6
"$B" send bars-ebu75 --to "$D/clip.mp4" --seconds 4 --size 1280x720
"$B" check "$D/clip.mp4" --seconds 4
echo "smoke test passed"
