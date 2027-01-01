# Builds the PinParty folder in out/app and the download in out/release. Runs on Windows with .NET SDK 8+, Visual Studio C++ tools and Node.js.
param([string]$Version, [string]$SigningThumbprint)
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
if ($SigningThumbprint) {
    if ($SigningThumbprint -notmatch '^[0-9a-fA-F]{40}$') { throw 'Invalid signing certificate thumbprint.' }
    $sdk = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Directory |
        Where-Object { $_.Name -match '^10[.]0[.][0-9]+[.]0$' -and (Test-Path "$_\x64\signtool.exe") } |
        Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if (!$sdk) { throw 'Missing Windows SDK SignTool.' }
    $sign = Join-Path $sdk.FullName 'x64\signtool.exe'
    foreach ($binary in 'PinParty.exe','PinParty.Core.dll','PinParty.Match.dll','PinPartyBridge.dll') {
        Run { & $sign sign /sha1 $SigningThumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 "$app\$binary" }
        Run { & $sign verify /pa /v "$app\$binary" }
    }
}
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

& "$PSScriptRoot/package.ps1" -SigningThumbprint $SigningThumbprint
