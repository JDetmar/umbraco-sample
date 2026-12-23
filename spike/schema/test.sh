#!/usr/bin/env bash
# Inside the sandbox: change the schema by script under `make schema`, and look at what uSync writes.
set -uo pipefail
bo() { node scripts/backoffice.mjs "$@"; }
R=src/UmbracoSample.Schema/uSync/Root; key() { grep -oP '(?<=Key=")[^"]+' "$R/$1" | head -n 1; }
commit() { git add -A; git -c user.name=t -c user.email=t@t commit -qm x; }
up() { setsid nohup make "$1" > /tmp/run.log 2>&1 & for i in $(seq 120); do grep -qi dashboard /tmp/run.log && return 0; sleep 3; done; return 1; }
commit
time up schema; time bo GET /server/information
until curl -sf http://localhost:43835/health/ready >/dev/null; do sleep 3; done; sleep 10; echo "## after start:"; git status --short
echo "## 1. save every type unchanged"
for f in $R/DataTypes/*.config; do k=$(grep -oP '(?<=Key=")[^"]+' "$f" | head -n 1); bo GET "/data-type/$k" > /tmp/b.json && bo PUT "/data-type/$k" /tmp/b.json >/dev/null || echo "FAILED $f"; done 2>&1 | tail -n 20
sleep 5; echo "data types:"; git status --short | head -n 40; git diff | head -n 60; commit
for f in $R/ContentTypes/*.config; do k=$(grep -oP '(?<=Key=")[^"]+' "$f" | head -n 1); bo GET "/document-type/$k" > /tmp/b.json && bo PUT "/document-type/$k" /tmp/b.json >/dev/null || echo "FAILED $f"; done 2>&1 | tail -n 20
sleep 5; echo "document types:"; git status --short | head -n 60; git diff | head -n 120; commit
echo "## 2. add a value to a data type"
k=$(key DataTypes/CalloutTone.config); bo GET /data-type/$k > /tmp/b.json; cat /tmp/b.json; jq '(.values[]|select(.alias=="items").value) += ["Success"]' /tmp/b.json > /tmp/c.json; bo PUT /data-type/$k /tmp/c.json; sleep 5; git status --short; git diff; commit
echo "## 3. add a property to an element type"
k=$(key ContentTypes/calloutblock.config); bo GET /document-type/$k > /tmp/b.json; cat /tmp/b.json; id=$(cat /proc/sys/kernel/random/uuid)
jq --arg id "$id" '.properties += [(.properties[]|select(.alias=="heading")) + {id:$id,alias:"footnote",name:"Footnote",description:"A test.",sortOrder:9}]' /tmp/b.json > /tmp/c.json; bo PUT /document-type/$k /tmp/c.json; sleep 5; git status --short; git diff; commit
echo "## 4. a new data type and a new element type"
d=$(cat /proc/sys/kernel/random/uuid); jq --arg d "$d" '{id:$d,name:"Spike tone",editorAlias,editorUiAlias,values,parent:null}' <(bo GET /data-type/$(key DataTypes/CalloutTone.config)) > /tmp/c.json; bo POST /data-type /tmp/c.json
e=$(cat /proc/sys/kernel/random/uuid); p=$(cat /proc/sys/kernel/random/uuid); c=$(cat /proc/sys/kernel/random/uuid)
jq --arg e "$e" --arg p "$p" --arg c "$c" --arg d "$d" 'del(.isFolder,.isDeletable) + {id:$e,alias:"spikeBlock",name:"Spike",parent:null} | .containers=[.containers[0]+{id:$c}] | .properties=[.properties[0]+{id:$p,alias:"tone",name:"Tone",dataType:{id:$d},container:{id:$c}}]' <(bo GET /document-type/$k) > /tmp/c.json; bo POST /document-type /tmp/c.json; sleep 5; git status --short; git diff --stat; for f in $(git ls-files -o --exclude-standard); do echo "--- $f"; cat "$f"; done; commit
echo "## wrong input"; echo '{}' > /tmp/x.json; bo PUT /document-type/$k /tmp/x.json; echo "exit=$?"
echo "## 5. the normal stack takes it"
pkill -INT -f 'aspire run'; sleep 20; docker ps -q | xargs -r docker stop >/dev/null; up run
until curl -sf http://localhost:43835/health/ready >/dev/null; do sleep 3; done; curl -s http://localhost:43835/health/schema; echo; curl -s -o /dev/null -w '%{http_code}\n' http://localhost:43835/fixture-maximal/
bo GET /document-type/$e | jq -c '{alias,name}'; git status --short; echo "## locked under make run"; bo PUT /document-type/$k <(bo GET /document-type/$k); echo "exit=$?"; git status --short
