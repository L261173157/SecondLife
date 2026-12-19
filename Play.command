#!/bin/zsh
set -eu
cd "${0:A:h}"
if [[ -x "$PWD/.tools/dotnet/dotnet" ]]; then
  export DOTNET_ROOT="$PWD/.tools/dotnet"
  export PATH="$DOTNET_ROOT:$PATH"
  export DOTNET_CLI_HOME="$PWD/.tools"
  export NUGET_PACKAGES="$PWD/.tools/packages"
fi
engine="${GODOT:-$PWD/.tools/Godot_mono.app/Contents/MacOS/Godot}"
if [[ ! -x "$engine" ]]; then engine=/Applications/Godot_mono.app/Contents/MacOS/Godot; fi
if [[ ! -f Game/.godot/mono/temp/obj/project.assets.json ]]; then
  dotnet restore Game
fi
dotnet build Game --no-restore --disable-build-servers
exec "$engine" --path Game "$@"
