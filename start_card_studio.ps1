param(
    [int]$Port = 8765,
    [switch]$NoOpen
)

$repo = Split-Path -Parent $MyInvocation.MyCommand.Path
$server = Join-Path $repo "tools\card_studio\server.py"
$argsList = @("-B", "-X", "utf8", $server, "--port", "$Port")
if (-not $NoOpen) {
    $argsList += "--open"
}
& python @argsList
