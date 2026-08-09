param([Parameter(Mandatory)][int]$AppPid)

$ErrorActionPreference = 'Continue'
$pass = 0
$fail = 0
$results = @()
$testRoot = Split-Path -Parent $PSScriptRoot
$captureDirectory = Join-Path $testRoot 'artifacts\ui'
New-Item -ItemType Directory -Force -Path $captureDirectory | Out-Null

function Test-UI {
    param([string]$Name, [scriptblock]$Script)
    try {
        $output = & $Script 2>&1
        if ($LASTEXITCODE -eq 0) {
            $script:pass++
            $script:results += @{ name = $Name; status = 'PASS' }
        }
        else {
            $script:fail++
            $script:results += @{ name = $Name; status = 'FAIL'; detail = "$output" }
        }
    }
    catch {
        $script:fail++
        $script:results += @{ name = $Name; status = 'FAIL'; detail = "$_" }
    }
}

Test-UI 'Initial drop action exists' { winapp ui wait-for 'BtnAddFiles' -a $AppPid -t 5000 }
Test-UI 'Folder action exists' { winapp ui wait-for 'BtnAddFolder' -a $AppPid -t 5000 }
Test-UI 'Recent-history action exists' { winapp ui wait-for 'BtnHistory' -a $AppPid -t 5000 }
Test-UI 'Recursive scan starts enabled' { winapp ui wait-for 'TglRecursive' -a $AppPid --value 'On' -t 5000 }
Test-UI 'Output strategy exists' { winapp ui wait-for 'RdoOutputMode' -a $AppPid -t 5000 }
Test-UI 'Current-folder output option exists' { winapp ui wait-for 'RdoOutputCurrent' -a $AppPid -t 5000 }
Test-UI 'Other-folder output option exists' { winapp ui wait-for 'RdoOutputOther' -a $AppPid -t 5000 }
Test-UI 'Suffix defaults to HDR10' { winapp ui wait-for 'TxtSuffix' -a $AppPid --value '_HDR10' -t 5000 }
Test-UI 'Conflict policy exists' { winapp ui wait-for 'CmbExistingPolicy' -a $AppPid -t 5000 }
Test-UI 'Quality control exists' { winapp ui wait-for 'NumQuality' -a $AppPid -t 5000 }
Test-UI 'Convert disabled before import' { winapp ui wait-for 'BtnConvert' -a $AppPid -p IsEnabled --value 'False' -t 5000 }

Test-UI 'Recursive toggle changes state' {
    winapp ui invoke 'TglRecursive' -a $AppPid
    Start-Sleep -Milliseconds 250
    $state = (winapp ui get-property 'TglRecursive' -a $AppPid -p ToggleState --json | ConvertFrom-Json).properties.ToggleState
    if ($state -ne 'Off') { throw "Expected Off, got $state" }
    winapp ui invoke 'TglRecursive' -a $AppPid
    Start-Sleep -Milliseconds 250
    $state = (winapp ui get-property 'TglRecursive' -a $AppPid -p ToggleState --json | ConvertFrom-Json).properties.ToggleState
    if ($state -ne 'On') { throw "Expected On, got $state" }
}

Test-UI 'Other-folder mode exposes a separate output picker' {
    winapp ui invoke 'RdoOutputOther' -a $AppPid
    winapp ui wait-for 'TxtOutputDirectory' -a $AppPid -t 3000
    winapp ui wait-for 'BtnChooseOutputFolder' -a $AppPid -t 3000
    winapp ui invoke 'RdoOutputCurrent' -a $AppPid
    winapp ui wait-for 'TxtSuffix' -a $AppPid -t 3000
}

Test-UI 'File picker opens and cancels safely' {
    winapp ui invoke 'BtnAddFiles' -a $AppPid
    Start-Sleep -Milliseconds 500
    $windows = winapp ui list-windows -a $AppPid --json | ConvertFrom-Json
    $picker = $windows | Where-Object { $_.title -eq 'Open' } | Select-Object -First 1
    if ($null -eq $picker) { throw 'The Open picker was not shown.' }
    winapp ui invoke 'Cancel' -w $picker.hwnd
}

Test-UI 'History flyout opens before import' {
    winapp ui invoke 'BtnHistory' -a $AppPid
    winapp ui wait-for 'HistoryList' -a $AppPid -t 3000
}

winapp ui screenshot -a $AppPid -o (Join-Path $captureDirectory 'ui-initial.png') 2>$null

Write-Host "`nPassed: $pass | Failed: $fail"
$results | ConvertTo-Json | Out-File (Join-Path $captureDirectory 'ui-test-results.json') -Encoding utf8
$results | Where-Object { $_.status -eq 'FAIL' } | ForEach-Object {
    Write-Host "  FAIL: $($_.name) — $($_.detail)" -ForegroundColor Red
}
if ($fail -gt 0) { exit 1 }
