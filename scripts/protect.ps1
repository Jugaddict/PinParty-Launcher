# GitHub's Windows machines come with most of Microsoft Defender switched off. This turns on what a home PC has by default,
# so the tests that follow run the way they would for a player. It only ever adds protection.
$ErrorActionPreference = 'Stop'
if ((Get-Service WinDefend).Status -ne 'Running') { Start-Service WinDefend }
$excluded = (Get-MpPreference).ExclusionPath
if ($excluded) { Remove-MpPreference -ExclusionPath $excluded }
Set-MpPreference -DisableRealtimeMonitoring $false -DisableBehaviorMonitoring $false -DisableIOAVProtection $false `
  -DisableScriptScanning $false -DisableArchiveScanning $false -DisableBlockAtFirstSeen $false -MAPSReporting Advanced -PUAProtection Enabled `
  -SubmitSamplesConsent NeverSend
# The machine image forces Defender into passive mode by policy, which keeps real-time protection off.
$policy = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Advanced Threat Protection'
if (Test-Path $policy) { Set-ItemProperty $policy ForceDefenderPassiveMode 0 -Type DWord }
foreach ($i in 1..12) {
  Set-MpPreference -DisableRealtimeMonitoring $false
  $s = Get-MpComputerStatus
  if ($s.RealTimeProtectionEnabled -and $s.BehaviorMonitorEnabled) { break }
  Start-Sleep 5
}
$s | Format-List AMRunningMode, RealTimeProtectionEnabled, BehaviorMonitorEnabled, IoavProtectionEnabled, OnAccessProtectionEnabled, AntivirusSignatureVersion
if (-not ($s.RealTimeProtectionEnabled -and $s.BehaviorMonitorEnabled -and $s.IoavProtectionEnabled)) { throw 'Defender protection did not turn on.' }
$tool = "$env:ProgramFiles\Windows Defender\MpCmdRun.exe"
& $tool -ValidateMapsConnection
if ($LASTEXITCODE) { Write-Host '::warning::Defender could not reach its cloud service, so these tests cover local protection only.' }
