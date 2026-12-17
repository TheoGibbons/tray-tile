# Publishes dist\TrayTile.exe, one file that runs on the installed .NET 10 Desktop
# Runtime (or newer). A running copy is stopped first, since it locks the file, and
# started again afterwards. -Run starts it even if it was not running.
param([string]$Version, [switch]$Run)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src\TrayTile\TrayTile.csproj'
$output = Join-Path $PSScriptRoot 'dist'
$exe = Join-Path $output 'TrayTile.exe'

$running = @(Get-Process TrayTile -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
foreach ($process in $running) {
    $process.Kill()
    $process.WaitForExit()
}

# A typed array: an untyped one-item array collapses to a string, and splatting
# a string passes it one character at a time.
[string[]]$publishArgs = @($project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false',
    '-p:PublishSingleFile=true', '-o', $output)
if ($Version) { $publishArgs += "-p:Version=$Version" }
dotnet publish @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'TrayTile publish failed.' }
Write-Host "Executable: $exe"

if ($Run -or $running.Count -gt 0) {
    Start-Process $exe
    Write-Host 'Started TrayTile.'
}
