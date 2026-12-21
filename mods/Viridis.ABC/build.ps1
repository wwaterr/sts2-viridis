param(
    [string]$Sts2Dir = $env:STS2_DATA_DIR,
    [string]$RitsuLibDir = $env:STS2_RITSULIB_DIR,
    [string]$RitsuLibTarget = "",
    [string]$OutputDir = ""
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Sts2Dir -or -not $RitsuLibDir) {
    throw 'Set STS2_DATA_DIR and STS2_RITSULIB_DIR, or pass -Sts2Dir and -RitsuLibDir.'
}
$Sts2Dir = (Resolve-Path -LiteralPath $Sts2Dir).Path
$RitsuLibDir = (Resolve-Path -LiteralPath $RitsuLibDir).Path
if (-not $OutputDir) { $OutputDir = Join-Path $repo 'dist\Viridis' }
if (-not $RitsuLibTarget) {
    $release = Join-Path (Split-Path -Parent $Sts2Dir) 'release_info.json'
    if (Test-Path -LiteralPath $release) {
        $RitsuLibTarget = (Get-Content -LiteralPath $release -Raw | ConvertFrom-Json).version.TrimStart('v')
    } else {
        $RitsuLibTarget = '0.114.0'
    }
}
$dotnet = $env:STS2_DOTNET
if (-not $dotnet) {
    $dotnet = Join-Path $repo '.dotnet\dotnet.exe'
    if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
}
$project = Join-Path $PSScriptRoot 'Viridis.ABC.csproj'
$buildArgs = @('-c', 'Release', '--nologo', '-v', 'minimal',
    "-p:Sts2Dir=$Sts2Dir", "-p:RitsuLibDir=$RitsuLibDir", "-p:RitsuLibTarget=$RitsuLibTarget")

& python -X utf8 (Join-Path $repo 'tools\abc_bridge.py')
if ($LASTEXITCODE -ne 0) { throw 'Could not prepare A and B sources.' }
foreach ($variant in @('Main', 'B', 'C', 'Loader')) {
    & $dotnet build $project @buildArgs "-p:Variant=$variant"
    if ($LASTEXITCODE -ne 0) { throw "Build failed for $variant" }
}
& python -X utf8 (Join-Path $repo 'tools\abc_pack.py') $OutputDir
if ($LASTEXITCODE -ne 0) { throw 'Packaging failed.' }
& python -X utf8 (Join-Path $repo 'tools\check_abc.py') $OutputDir
if ($LASTEXITCODE -ne 0) { throw 'Package validation failed.' }
Write-Host "Singleplayer build ready in $OutputDir"
