# Scans the build with current Microsoft Defender signatures. Any detection fails the build.
# Nothing is excluded, and nothing is submitted to Microsoft from here.
param([Parameter(Mandatory)][string[]]$Path)
$ErrorActionPreference = 'Stop'
$tool = Get-ChildItem "$env:ProgramData\Microsoft\Windows Defender\Platform\*\MpCmdRun.exe" -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName
if (-not $tool) { $tool = "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" }
if ((Get-Service WinDefend).Status -ne 'Running') { Start-Service WinDefend }
& $tool -SignatureUpdate | Out-Host
$status = Get-MpComputerStatus
Write-Host "Defender engine $($status.AMEngineVersion), signatures $($status.AntivirusSignatureVersion) from $($status.AntivirusSignatureLastUpdated)"
if ($status.AntivirusSignatureLastUpdated -lt (Get-Date).AddDays(-2)) { throw 'Signatures are out of date, so this scan would prove nothing.' }

# Prove the scanner works before trusting a clean result. This is the harmless standard EICAR test text, kept in halves.
$probe = Join-Path ([IO.Path]::GetTempPath()) 'scanner-check.txt'
[IO.File]::WriteAllText($probe, 'X5O!P%@AP[4\PZX54(P^)7CC)7}$' + 'EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*')
& $tool -Scan -ScanType 3 -File $probe -DisableRemediation | Out-Host
$works = $LASTEXITCODE -eq 2
Remove-Item $probe -ErrorAction SilentlyContinue
if (-not $works) { throw 'Defender did not detect its own test file, so the scan cannot be trusted.' }

$found = 0
foreach ($p in $Path) {
  $full = (Resolve-Path $p).Path
  # -DisableRemediation reports without deleting, and also ignores the CI machine's folder exclusions.
  & $tool -Scan -ScanType 3 -File $full -DisableRemediation | Out-Host
  if ($LASTEXITCODE) { Write-Host "::error::Defender reported $full"; $found++ } else { Write-Host "CLEAN $full" }
}
if ($found) { exit 1 }
