param(
    [string]$Sts2Dir = $env:STS2_DATA_DIR,
    [string]$RitsuLibDir = $env:STS2_RITSULIB_DIR,
    [string]$ModsDir = "",
    [switch]$Deploy
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Resolve-Path (Join-Path $root '..\..')
$mainProject = Join-Path $root '..\Viridis.Main\Viridis.Main.csproj'
$bProject = Join-Path $root '..\Viridis.B\Viridis.B.csproj'

if (-not $Sts2Dir) {
    throw 'Pass -Sts2Dir or set STS2_DATA_DIR.'
}
$Sts2Dir = (Resolve-Path -LiteralPath $Sts2Dir).Path

if (-not $RitsuLibDir) {
    throw 'Pass -RitsuLibDir or set STS2_RITSULIB_DIR.'
}
$RitsuLibDir = (Resolve-Path -LiteralPath $RitsuLibDir).Path

if ($Deploy -and -not $ModsDir) {
    $ModsDir = Join-Path (Split-Path -Parent $Sts2Dir) 'mods'
}

# Locate a dotnet SDK: env override -> workspace-local SDK -> PATH
$dotnet = $env:STS2_DOTNET
if (-not $dotnet -or -not (Test-Path $dotnet)) {
    $local = Join-Path $repo '.dotnet\dotnet.exe'
    if (Test-Path $local) { $dotnet = $local } else { $dotnet = 'dotnet' }
}

$buildArgs = @('-c', 'Release', '-v', 'm', "-p:Sts2Dir=$Sts2Dir", "-p:RitsuLibDir=$RitsuLibDir")
$buildCwd = [Environment]::GetFolderPath('UserProfile')
Push-Location $buildCwd
try {
    foreach ($project in @($mainProject, $bProject, (Join-Path $root 'Viridis.csproj'))) {
        & $dotnet build $project @buildArgs
        if ($LASTEXITCODE -ne 0) { throw "build failed: $project ($LASTEXITCODE)" }
    }
} finally { Pop-Location }

$packer = Join-Path $repo 'tools\pck_pack.py'
$mainPck = Join-Path $root 'bin\ViridisMain.pck'
$bPck = Join-Path $root 'bin\ViridisB.pck'
& python $packer $mainPck 'Viridis' (Join-Path $root 'assets')
if ($LASTEXITCODE -ne 0) { throw "main pck packing failed ($LASTEXITCODE)" }
& python $packer $bPck 'Viridis' (Join-Path $root '..\Viridis.B\assets')
if ($LASTEXITCODE -ne 0) { throw "B pck packing failed ($LASTEXITCODE)" }

if ($Deploy) {
    $target = Join-Path $ModsDir 'Viridis'
    New-Item -ItemType Directory -Force $target | Out-Null
    Copy-Item (Join-Path $root 'Viridis.json') $target -Force
    Copy-Item (Join-Path $root 'bin\Release\net9.0\Viridis.dll') $target -Force
    Copy-Item (Join-Path $root 'bin\Main\net9.0\ViridisMain.dll') $target -Force
    Copy-Item (Join-Path $root 'bin\B\net9.0\ViridisB.dll') $target -Force
    Copy-Item $mainPck $target -Force
    Copy-Item $bPck $target -Force
    Remove-Item (Join-Path $target 'Viridis.pck') -Force -ErrorAction SilentlyContinue
    Write-Host "Deployed dual-version mod to: $target"
}

Write-Host "Done. Outputs: $mainPck ; $bPck"
