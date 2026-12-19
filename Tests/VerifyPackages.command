#!/bin/zsh
set -euo pipefail
cd "${0:A:h}/.."
work=$(mktemp -d "$PWD/.tools/package-check.XXXXXXXX")
echo "$work"
seven=(.tools/sevenzip/*/libexec/7zz)
(cd .tools/build && shasum -a 256 -c SHA256SUMS.txt)
"$seven[1]" t .tools/build/SecondLife-Setup-x64.exe
"$seven[1]" x -y "-o$work/win" .tools/build/SecondLife-Setup-x64.exe
pkgutil --expand-full .tools/build/SecondLife-macOS.pkg "$work/pkg"
ditto -x -k .tools/build/SecondLife-macOS.zip "$work/portable"
app="$work/pkg/Payload/SecondLife.app"
codesign --verify --deep --strict "$app"
archs=$(lipo -archs "$app/Contents/MacOS/SecondLife")
[[ "$archs" == *arm64* && "$archs" == *x86_64* ]] || exit 1
python3 - "$work" <<'PY'
import hashlib, pathlib, re, sys, zipfile, xml.etree.ElementTree as ET
base=pathlib.Path(sys.argv[1])
version=re.search(r'application/short_version="([^"]+)"',pathlib.Path('Game/export_presets.cfg').read_text())[1]
info=ET.parse(base/'pkg/PackageInfo').getroot()
assert info.get('version')==version and info.get('install-location')=='/Applications'
assert f'"DisplayVersion" "{version}"' in pathlib.Path("Packaging/Windows.nsi").read_text()
def digest(f):
    h=hashlib.sha256()
    for chunk in iter(lambda:f.read(1024*1024),b''):h.update(chunk)
    return h.digest()
def manifest(directory):
    result={}
    for path in directory.rglob('*'):
        if path.is_file():
            with path.open('rb') as f:result[path.relative_to(directory).as_posix()]=digest(f)
    return result
mac=manifest(base/'portable/SecondLife.app')
assert mac and mac==manifest(base/'pkg/Payload/SecondLife.app')
win=manifest(base/'win')
count=0
with zipfile.ZipFile('.tools/build/SecondLife-Windows.zip') as archive:
    for entry in archive.infolist():
        if entry.is_dir() or not entry.filename.startswith('windows/'): continue
        name=entry.filename[8:]
        with archive.open(entry) as f: assert digest(f)==win.pop(name),name
        count+=1
assert count>0 and set(win)=={'Uninstall.exe','$PLUGINSDIR/System.dll'},win
print('PASS',version,'macOS files',len(mac),'Windows files',count,'NSIS extras',list(win))
PY
