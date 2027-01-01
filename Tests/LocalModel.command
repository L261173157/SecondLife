#!/bin/zsh
set -eu
cd "${0:A:h}/.."
umask 077
export DOTNET_ROOT="$PWD/.tools/dotnet" DOTNET_CLI_HOME="$PWD/.tools" NUGET_PACKAGES="$PWD/.tools/packages"
export PATH="$DOTNET_ROOT:$PATH"
test -s .tools/llm/qwen.gguf
dotnet build Tests --no-restore --disable-build-servers
case "${SL_LIVE_PORT:-18419}" in
  18419) run=.tools/llm ;;
  18420) run=.tools/llm/secondary ;;
  *) exit 2 ;;
esac
export SL_LIVE_PORT=${SL_LIVE_PORT:-18419}
mkdir -p "$run"
mkdir "$run/run.lock"
trap 'rmdir "$run/run.lock"' EXIT
openssl rand -hex 24 > "$run/local.key"
export DYLD_LIBRARY_PATH="$PWD/.tools/llama.cpp/1.2.0/lib:$PWD/.tools/ggml/1.3.0/lib:/opt/homebrew/opt/openssl@4/lib:$PWD/.tools/libomp/23.1.8/lib"
.tools/llama.cpp/1.2.0/bin/llama-server -m .tools/llm/qwen.gguf --host 127.0.0.1 --port "$SL_LIVE_PORT" -np 8 -c 32768 -ngl 99 --api-key-file "$run/local.key" --no-webui --temp 0.2 > "$run/server.log" 2>&1 &
server=$!
dir=
trap 'kill "$server" 2>/dev/null || true; wait "$server" 2>/dev/null || true
      if [[ -n "$dir" ]]; then cp -f "$run/server.log" "$dir/server.log"; fi
      rmdir "$run/run.lock"' EXIT
for i in {1..90}; do
  kill -0 "$server"
  if curl --noproxy '*' -fs "http://127.0.0.1:$SL_LIVE_PORT/health" >/dev/null; then
    if [[ "${1:-}" == "--graphics" ]]; then
      shift
      # The soak keeps its own evidence directory; an unfinished or unaudited run exits non-zero.
      dir=$(mktemp -d "$PWD/.tools/graphics.XXXXXXXX")
      trap 'kill "$server" 2>/dev/null || true; wait "$server" 2>/dev/null || true; cp -f "$run/server.log" "$dir/server.log"; rmdir "$run/run.lock"' EXIT
      audit=()
      [[ "${1:-}" == "--minute" ]] && audit=(--minute)
      ( while sleep 30; do kill -0 "$server" 2>/dev/null || exit; ps -o etime=,rss= -p "$server" >> "$dir/model-mem.txt"; done ) >/dev/null 2>&1 &
      watch=$!
      unset SL_DAILY_LIMIT SL_WORLD_SEED DYLD_LIBRARY_PATH
      export SL_ENDPOINT="http://127.0.0.1:$SL_LIVE_PORT/v1/chat/completions" SL_MODEL=qwen
      export SL_API_KEY="$(cat "$run/local.key")" SL_CONCURRENCY=8 SL_JSON_SCHEMA=1 SL_MAX_REQUESTS=2000
      set +e
      ./Play.command --resolution 1920x1080 --max-fps 60 -- --memory --endurance "$@" > "$dir/client.log" 2>&1
      code=$?
      set -e
      kill "$watch" 2>/dev/null || true
      wait "$watch" 2>/dev/null || true
      cp "$run/server.log" "$dir/server.log"
      grep 'SOAK_' "$dir/client.log" || true
      if grep -q 'SOAK_DONE ok=True' "$dir/client.log"; then
        python3 Tests/AuditGraphics.py "${audit[@]}" "$dir/client.log" "$dir/server.log" "$dir/model-mem.txt" || code=$(( code ? code : 1 ))
      else
        print -u2 -- "SOAK_EXIT incomplete: no SOAK_DONE ok=True, game exit $code"
        code=$(( code ? code : 1 ))
      fi
      print -- "SOAK_EXIT code=$code evidence=$dir"
      exit $code
    fi
    # SL_LIVE_MODE=genesis builds a hundred years of history with the real model. The arguments are the
    # seed and the starting age; SL_LIVE_DAYS leaves the new town to the model for that many game days.
    if [[ "${SL_LIVE_MODE:-}" == "genesis" ]]; then
      export SL_JSON_SCHEMA="${SL_JSON_SCHEMA:-1}"
      dotnet Tests/bin/Debug/net8.0/Tests.dll --live-genesis "${1:-123}" "${2:-25}" "${SL_LIVE_DAYS:-0}"
      exit $?
    fi
    # SL_LIVE_MODE=plans surveys which plans the model itself chooses; the arguments are game days and nothing.
    if [[ "${SL_LIVE_MODE:-}" == "plans" ]]; then
      dotnet Tests/bin/Debug/net8.0/Tests.dll --live-plans "${SL_LIVE_SIZE:-300}" "${1:-6}" 0
      exit 0
    fi
    dotnet Tests/bin/Debug/net8.0/Tests.dll --live 500 "${1:-2}" "${2:-100}"
    exit 0
  fi
  sleep 1
done
exit 1
