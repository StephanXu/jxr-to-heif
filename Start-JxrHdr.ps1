[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
& (Join-Path $scriptRoot 'BuildAndRun.ps1') (Join-Path $scriptRoot 'JxrHdr.App\JxrHdr.App.csproj') -Detach
exit $LASTEXITCODE
