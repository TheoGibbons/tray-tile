# Publishes dist\TrayTile.exe as one file. By default it runs on the installed .NET 10
# Desktop Runtime (or newer); -SelfContained carries .NET inside it instead, so it runs
# on any 64-bit Windows 10 or 11 PC, as the release does. -Version stamps the file and
# product version; the release workflow passes the tag's. A running copy is stopped
# first, since it locks the file, and started again afterwards. -Run starts it even if
# it was not running.
param([string]$Version, [switch]$SelfContained, [switch]$Run)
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
[string[]]$publishArgs = @($project, '-c', 'Release', '-r', 'win-x64', '-p:PublishSingleFile=true', '-o', $output)
if ($SelfContained) { $publishArgs += '--self-contained', 'true', '-p:IncludeNativeLibrariesForSelfExtract=true' }
else { $publishArgs += '--self-contained', 'false' }
if ($Version) { $publishArgs += "-p:Version=$Version" }
dotnet publish @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'TrayTile publish failed.' }
Write-Host "Executable: $exe"

if ($Run -or $running.Count -gt 0) {
    Start-Process $exe
    Write-Host 'Started TrayTile.'
}
