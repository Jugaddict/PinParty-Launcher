# Runs on a GitHub Windows machine after the bridge is built. Builds the Akari test kit,
# scans it, then runs everything with Microsoft Defender's normal home protection on.
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot\.."
$kit = 'native\out\kit'; $log = "$kit\akari-test-log.txt"
function Run { & $args[0] @($args | Select-Object -Skip 1) | Out-Host; if ($LASTEXITCODE) { throw "$($args[0]) failed ($LASTEXITCODE)" } }
Run dotnet build src/PinParty.Match.Test -c Release -o native/out/test
Run dotnet build src/PinParty.AkariTest -c Release -o $kit
Copy-Item native\out\PinPartyBridge.dll, native\AKARI-TEST.txt $kit
Remove-Item "$kit\*.pdb"

& scripts\scan.ps1 $kit
if ($LASTEXITCODE) { throw 'Defender reported the kit' }
& scripts\protect.ps1
$start = Get-Date

Run native\out\test\PinParty.Match.Test.exe
Run native\out\test\PinParty.Match.Test.exe --attach native\out\PinPartyBridge.dll native\out\PeggleNights.exe
Run native\out\test\PinParty.Match.Test.exe --several native\out\sample\PinPartyBridge.dll native\out\PeggleNights.exe
$game = Start-Process native\out\PeggleNights.exe --manual -PassThru
$tool = Start-Process "$kit\PinPartyAkariTest.exe" -PassThru -WorkingDirectory $kit
Start-Sleep 15
foreach ($p in $tool, $game) { if (-not $p.HasExited) { Stop-Process $p } }
Get-Content $log
if (-not (Select-String 'is showing in the character menu' $log)) { throw 'The kit did not show Akari' }
Remove-Item $log

Start-Sleep 10 # behaviour reports can arrive late
$found = @(Get-MpThreatDetection | Where-Object InitialDetectionTime -ge $start)
if ($found) { $found | Format-List | Out-Host; throw 'Defender reported something while the kit ran' }
if (-not (Get-MpComputerStatus).RealTimeProtectionEnabled) { throw 'Protection was switched off during the test' }
if (-not (Test-Path "$kit\PinPartyBridge.dll")) { throw 'Defender removed the bridge' }
Write-Host 'PASS kit ran with real-time protection on and no detections'
Get-ChildItem $kit | Get-FileHash | Format-Table Hash, Path -AutoSize -Wrap
