#!/bin/zsh
set -eu
root="${0:A:h:h}"
cd "$1"
export NSISDIR="$root/.tools/makensis/3.13/share/nsis"
python3 - <<'PY'
from pathlib import Path
base=Path('windows')
with open('remove-files.nsh','w') as script:
    for path in sorted(base.rglob('*'), reverse=True):
        name=str(path.relative_to(base)).replace('/',chr(92))
        assert not any(c in name for c in '"$\n')
        script.write(('RMDir' if path.is_dir() else 'Delete')+' "$INSTDIR'+chr(92)+name+'"\n')
PY
"$root/.tools/makensis/3.13/bin/makensis" -V2 "-DOUT=$PWD" "$root/Packaging/Windows.nsi"
file SecondLife-Setup-x64.exe | grep 'Nullsoft'
pkgbuild --component SecondLife.app --install-location /Applications --identifier local.secondlife.qingxi --version 0.4.1 SecondLife-macOS.pkg
pkgutil --payload-files SecondLife-macOS.pkg > payload.txt
grep 'Contents/MacOS/SecondLife$' payload.txt
cp SecondLife-Setup-x64.exe SecondLife-macOS.pkg "$root/.tools/build/"
