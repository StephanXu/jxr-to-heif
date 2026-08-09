[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$CliArguments
)

$ErrorActionPreference = 'Stop'
$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $scriptRoot 'JxrHdr.Cli\JxrHdr.Cli.csproj'
& dotnet run --project $project -- @CliArguments
exit $LASTEXITCODE
