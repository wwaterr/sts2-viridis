param(
    [string]$Sts2Dir = $env:STS2_DATA_DIR,
    [string]$RitsuLibDir = $env:STS2_RITSULIB_DIR,
    [string]$RitsuLibTarget = '0.114.0'
)
$ErrorActionPreference = 'Stop'
$dotnet = if ($env:STS2_DOTNET) { $env:STS2_DOTNET } else { 'dotnet' }
if (!$Sts2Dir -or !$RitsuLibDir) { throw 'Specify -Sts2Dir and -RitsuLibDir' }
Push-Location -LiteralPath $PSScriptRoot
try {
    & $dotnet build Viridis.csproj -c Release --nologo -p:Sts2Dir="$Sts2Dir" -p:RitsuLibDir="$RitsuLibDir" -p:RitsuLibTarget="$RitsuLibTarget"
    if ($LASTEXITCODE) { throw 'Compile failed' }
    $out = Join-Path $PSScriptRoot 'dist/Viridis'
    New-Item -ItemType Directory -Force $out | Out-Null
    python -B -X utf8 tools/pck_pack.py "$out/Viridis.pck" Viridis assets
    if ($LASTEXITCODE) { throw 'Packing failed' }
    python -B -X utf8 tools/pck_verify.py "$out/Viridis.pck"
    if ($LASTEXITCODE) { throw 'Verification failed' }
    Copy-Item -LiteralPath 'bin/Release/net9.0/Viridis.dll','Viridis.json','README.txt' -Destination $out -Force
    python -B -X utf8 tools/verify_solo.py
    if ($LASTEXITCODE) { throw 'Solo validation failed' }
} finally { Pop-Location }
