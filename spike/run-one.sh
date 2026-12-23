#!/usr/bin/env bash
# run-one.sh <name>: one sandbox like the factory's (4 CPUs, 8 GB, non-root, no extra flags), with its memory sampled.
set -uo pipefail
n=$1; docker run -d --name "$n" --cpus 4 --memory 8g -v "$n-ws:/workspace" sandbox:spike sh -c 'exec sleep infinity' >/dev/null || exit 1
docker inspect "$n" --format 'runtime={{.HostConfig.Runtime}} privileged={{.HostConfig.Privileged}} user={{.Config.User}}'
docker exec "$n" git clone -q --depth 1 "https://github.com/$GITHUB_REPOSITORY" .
docker cp spike/stack.sh "$n:/tmp/stack.sh"
id=$(docker inspect -f '{{.Id}}' "$n"); cg=$(find /sys/fs/cgroup -maxdepth 4 -type d -name "*$id*" | head -n 1); echo "cgroup $cg"
( max=0; while sleep 3; do a=$(sudo awk '$1=="anon"||$1=="shmem"{s+=$2} END{print int(s/1048576)}' "$cg/memory.stat" 2>/dev/null); if [ "${a:-0}" -gt "$max" ]; then max=$a; echo "$max" > "/tmp/$n.anon"; fi; done ) & m=$!
docker exec "$n" bash /tmp/stack.sh; kill $m
echo "MEM $n peak-used=$(cat "/tmp/$n.anon")MB peak-with-cache=$(($(cat "$cg/memory.peak")/1048576))MB $(grep -w oom_kill "$cg/memory.events")"
docker exec "$n" df -h /workspace | tail -n 1
