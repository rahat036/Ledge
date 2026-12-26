# Installs, uses and removes Ledge on a real Windows. Run as administrator on a computer that may be changed, such as a build machine:
#   tests\smoke.ps1 -Setup LedgeSetup.exe
param([Parameter(Mandatory)] [string] $Setup, [switch] $Signed)
$ErrorActionPreference = 'Stop'
$Setup = (Resolve-Path $Setup).Path
$folder = "$env:ProgramFiles\Ledge"
$exe = "$folder\Ledge.exe"
$data = "$env:LOCALAPPDATA\Ledge"
$failed = @()

function Check([string] $what, [bool] $good) {
    Write-Host ("{0}  {1}" -f $(if ($good) { 'ok    ' } else { 'FAILED' }), $what)
    if (-not $good) { $script:failed += $what }
}
function Running { @(Get-Process Ledge -ErrorAction SilentlyContinue) }
function Install { (Start-Process $Setup '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru).ExitCode }

# Microsoft Defender, with what it knows today.
$scanner = "$env:ProgramFiles\Windows Defender\MpCmdRun.exe"
$defender = Get-Service WinDefend -ErrorAction SilentlyContinue
function Scan([string] $path) {
    & $scanner -Scan -ScanType 3 -File $path -DisableRemediation | Out-Host
    $LASTEXITCODE -eq 0
}
if ((Test-Path $scanner) -and $defender.Status -eq 'Running') {
    & $scanner -SignatureUpdate | Out-Null
    Check 'Defender finds nothing in the setup' (Scan $Setup)
} else {
    Write-Host '::warning::Microsoft Defender does not run here, so nothing was scanned'
    $scanner = $null
}

$rules = @(Get-NetFirewallRule).Count
Check 'It installs' ((Install) -eq 0 -and (Test-Path $exe))
if ($scanner) { Check 'Defender finds nothing in the program' (Scan $folder) }
if ($Signed) {
    foreach ($file in $Setup, $exe, "$folder\Ledge.dll", "$folder\Ledge.Core.dll", "$folder\unins000.exe") {
        Check "Signed: $(Split-Path $file -Leaf)" ((Get-AuthenticodeSignature $file).Status -eq 'Valid')
    }
}

New-Item $data -ItemType Directory -Force | Out-Null
'{"Welcomed":true,"ReplaceTaskbar":true,"TakeWinKey":true,"TakeWinV":true,"TakeWinA":true,"TakeAltTab":true}' | Set-Content "$data\settings.json"
Get-Process Ledge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Process $exe
Start-Sleep 20
Check 'It runs' ((Running).Count -ge 1)
foreach ($panel in 'start', 'home', 'media', 'clipboard', 'quick', 'settings', 'about') {
    Start-Process $exe '--open', $panel -Wait
    Start-Sleep 2
}
Check 'It still runs with every panel opened' ((Running).Count -ge 1)
$ids = (Running).Id
Check 'It opens no port' (@(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object OwningProcess -In $ids).Count -eq 0)
Check 'It adds no firewall rule' (@(Get-NetFirewallRule).Count -eq $rules)

# The guard has to bring the taskbar back when the main process is killed.
$main = Running | Sort-Object WorkingSet64 -Descending | Select-Object -First 1
Stop-Process $main -Force
Start-Sleep 5
Check 'The taskbar comes back after a crash' (-not (Test-Path "$data\taskbar.txt"))

Start-Process $exe
Start-Sleep 10
Check 'It updates while it runs' ((Install) -eq 0)
Start-Process "$folder\unins000.exe" '/VERYSILENT', '/SUPPRESSMSGBOXES' -Wait
Start-Sleep 8
Check 'It is gone after uninstalling' (-not (Test-Path $exe))
Check 'It no longer starts with Windows' ($null -eq (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').Ledge)

if (Test-Path "$data\ledge.log") { Write-Host '--- log'; Get-Content "$data\ledge.log" | Select-Object -First 60 }
if ($failed) { throw "$($failed.Count) checks failed: $($failed -join '; ')" }
