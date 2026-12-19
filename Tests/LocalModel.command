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
trap 'kill "$server" 2>/dev/null || true; wait "$server" || true; rmdir "$run/run.lock"' EXIT
for i in {1..90}; do
  kill -0 "$server"
  if curl --noproxy '*' -fs "http://127.0.0.1:$SL_LIVE_PORT/health" >/dev/null; then
    if [[ "${1:-}" == "--graphics" ]]; then
      shift
      unset SL_DAILY_LIMIT SL_WORLD_SEED DYLD_LIBRARY_PATH
      export SL_ENDPOINT="http://127.0.0.1:$SL_LIVE_PORT/v1/chat/completions" SL_MODEL=qwen
      export SL_API_KEY="$(cat "$run/local.key")" SL_CONCURRENCY=8 SL_JSON_SCHEMA=1 SL_MAX_REQUESTS=2000
      ./Play.command --resolution 1920x1080 --max-fps 60 -- --memory --endurance "$@"
      exit 0
    fi
    dotnet Tests/bin/Debug/net8.0/Tests.dll --live 500 "${1:-2}" "${2:-100}"
    exit 0
  fi
  sleep 1
done
exit 1
