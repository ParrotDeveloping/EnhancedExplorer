# EXPERIMENTAL: builds our own loader (xinput1_4.dll) and RageOpenV.asi with MinGW-w64.
# Output: build\loader-own\
#
# In game (2026-11-29) this combination crashed before the menu: loading plugins from DllMain
# meant scanning code that was not unpacked yet, and patching the entry point tripped the
# game's protection. The working setup is in build\loader: Ultimate ASI Loader x64 v10.0.5
# (renamed to xinput1_4.dll) + the official RageOpenV.asi v1.0 (GitHub releases).
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\..\.."
$out = Join-Path $root 'build\loader-own'
New-Item -ItemType Directory -Force $out | Out-Null

# 1. ASI loader (our code)
gcc -O2 -shared -s -o "$out\xinput1_4.dll" "$PSScriptRoot\xinput_proxy.c" "$PSScriptRoot\xinput1_4.def" -static-libgcc
if ($LASTEXITCODE -ne 0) { throw 'loader build failed' }

# 2. RageOpenV.asi (GPL-3.0, external\RageOpenV) - the mods folder plugin
$r = Join-Path $root 'external\RageOpenV'
$obj = Join-Path $root 'build\rageopenv\obj'
New-Item -ItemType Directory -Force $obj | Out-Null
Get-ChildItem "$r\src\vendor\minhook\src" -Recurse -Filter *.c | ForEach-Object {
    gcc -O2 -c $_.FullName -I "$r\src\vendor\minhook\include" -o "$obj\$($_.BaseName).o"
    if ($LASTEXITCODE -ne 0) { throw "minhook: $($_.Name)" }
}
Get-ChildItem "$r\src" -Recurse -Filter *.cpp | Where-Object { $_.FullName -notmatch 'vendor' } | ForEach-Object {
    g++ -std=c++20 -O2 -fpermissive -w -include mutex -c $_.FullName -I "$r\src" -I "$r\src\vendor\minhook\include" -o "$obj\$($_.BaseName).opp"
    if ($LASTEXITCODE -ne 0) { throw "rageopenv: $($_.Name)" }
}
g++ -shared -s -o "$out\RageOpenV.asi" (Get-ChildItem $obj | ForEach-Object FullName) -static -static-libgcc -static-libstdc++ -lversion
if ($LASTEXITCODE -ne 0) { throw 'RageOpenV link failed' }

# 3. Config: log pattern/mount results so the first run can be diagnosed.
@"
[config]
console=false
[log]
info=true
mods=true
rpf=true
device=true
"@ | Set-Content "$out\RageOpenV.ini" -Encoding ascii

Get-ChildItem $out | ForEach-Object { "{0,-20} {1,10}" -f $_.Name, $_.Length }
