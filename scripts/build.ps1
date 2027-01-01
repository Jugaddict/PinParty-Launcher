# Builds the PinParty folder in out/app and the download in out/release. Runs on Windows with .NET SDK 8+, Visual Studio C++ tools and Node.js.
param([string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Set-Location $root
if (-not $Version) { $Version = (Get-Content version.json -Raw | ConvertFrom-Json).version }
function Run([scriptblock]$command) { & $command; if ($LASTEXITCODE) { throw "Failed: $command" } }

if (Test-Path out) { Remove-Item out -Recurse -Force }
$app = "$root\out\app"
Run { dotnet publish src/PinParty -c Release -o $app "-p:PinPartyVersion=$Version" }
Remove-Item "$app\*.pdb"
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -property installationPath
Run { cmd /c "`"$vs\VC\Auxiliary\Build\vcvarsall.bat`" x86 && call native\build.cmd" }
Copy-Item native/out/PinPartyBridge.dll $app
Run { node scripts/build-content.mjs $Version $app }
Move-Item out/content "$app\content"
Move-Item out/content.json $app
Copy-Item NOTICES.txt, START-HERE.txt $app

New-Item -ItemType Directory out\release | Out-Null
Compress-Archive "$app\*" "out\release\PinParty-$Version.zip"
$hash = (Get-FileHash "out\release\PinParty-$Version.zip").Hash.ToLower()
[IO.File]::WriteAllText("$root\out\release\SHA256SUMS.txt", "$hash  PinParty-$Version.zip`n")
Get-ChildItem -Recurse -File $app | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_).Hash.ToLower(), $_.FullName.Substring($app.Length + 1) }
Get-Content out/release/SHA256SUMS.txt

Expand-Archive "out/release/PinParty-$Version.zip" out/verified
Run { node scripts/check-package.mjs out/verified }
if ($env:GITHUB_ACTIONS -eq 'true') {
    $status = Get-MpComputerStatus -ErrorAction SilentlyContinue
    if ($status.AntivirusEnabled -and $status.AMServiceEnabled) {
        Write-Host "Defender definitions $($status.AntivirusSignatureVersion)"
        foreach ($path in @("out/release","out/verified")) {
            Run { & "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" -Scan -ScanType 3 -File (Resolve-Path $path).Path }
        }
        if (Get-MpThreatDetection) { throw 'Defender detection on build machine. Review before distribution.' }
    } else { Write-Warning 'Defender unavailable on runner. Security review remains pending.' }
}
