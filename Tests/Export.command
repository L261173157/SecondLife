#!/bin/zsh
set -eu
cd "${0:A:h}/.."
export DOTNET_ROOT="$PWD/.tools/dotnet"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_HOME="$PWD/.tools"
export NUGET_PACKAGES="$PWD/.tools/packages"
export DOTNET_PROCESSOR_COUNT=1
engine="$PWD/.tools/Godot_mono.app/Contents/MacOS/Godot"
root="$PWD"
out=$(mktemp -d "$PWD/.tools/export.XXXXXXXX")
mkdir -p "$out/windows" .tools/build
for platform in Windows macOS; do
  log="$out/$platform.log"
  target="$out/windows/SecondLife.exe"
  if [[ $platform == macOS ]]; then target="$out/raw.zip"; fi
  "$engine" --headless --path Game --export-release "$platform" "$target" > "$log" 2>&1 || { tail -30 "$log"; exit 1; }
  if grep -q "ERROR:" "$log"; then
    # Godot 4.4.1 can try to remove the same temporary publish directory twice.
    [[ $platform == macOS ]] && grep -q 'ExportPlugin._ExportEnd' "$log" || exit 1
    if grep "ERROR:" "$log" | grep -v 'DirectoryNotFoundException.*godot-publish-dotnet'; then exit 1; fi
    echo "Godot reported temporary directory cleanup failure. Checking both runtime bundles."
  fi
done
cd "$out"
test -s windows/SecondLife.pck
test -s windows/data_SecondLife_windows_x86_64/e_sqlite3.dll
test -s windows/data_SecondLife_windows_x86_64/SecondLife.dll
file windows/SecondLife.exe | grep 'x86-64'
ditto -c -k --norsrc --noextattr --keepParent windows SecondLife-Windows.zip
ditto -x -k raw.zip .
for arch in arm64 x86_64; do
  data="SecondLife.app/Contents/Resources/data_SecondLife_macos_$arch"
  test -s "$data/SecondLife.dll" && test -s "$data/Core.dll" || exit 1
  test -s "$data/libe_sqlite3.dylib"
done
codesign --force --sign - --timestamp=none SecondLife.app
ditto -c -k --keepParent SecondLife.app SecondLife-macOS.zip
unzip -tq SecondLife-Windows.zip
ditto -x -k SecondLife-macOS.zip verify
codesign --verify --strict --deep verify/SecondLife.app
verify/SecondLife.app/Contents/MacOS/SecondLife --headless --quit-after 10 -- --smoke > smoke.log 2>&1
cat smoke.log
grep 'TOWN_READY residents=500' smoke.log
grep 'AUDIO_READY clips=10 rate=22050' smoke.log
grep 'RIG_READY bones=15' smoke.log
if grep 'ERROR:' smoke.log; then exit 1; fi
cp SecondLife-*.zip ../build/

"$root/Packaging/Installers.command" "$out"

cd "$root/.tools/build"
shasum -a 256 SecondLife-{macOS.pkg,macOS.zip,Setup-x64.exe,Windows.zip} > SHA256SUMS.txt
shasum -a 256 -c SHA256SUMS.txt
