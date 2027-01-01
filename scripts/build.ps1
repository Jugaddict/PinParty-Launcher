# Builds the installer and release files into out/release. Runs on Windows with .NET SDK 8+, Visual Studio C++ tools, Node.js and Inno Setup 6.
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
Copy-Item installer/NOTICES.txt $app

$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
Run { & $iscc /Qp "/DVersion=$Version" installer/PinParty.iss }

# release.json is content.json plus the installer's hash. Installed copies read it to find updates.
$setup = Get-Item "out/release/PinPartySetup-$Version.exe"
$release = Get-Content "$app\content.json" -Raw | ConvertFrom-Json
$hash = (Get-FileHash $setup).Hash.ToLower()
$release | Add-Member installer ([ordered]@{ name = $setup.Name; sha256 = $hash; size = $setup.Length })
[IO.File]::WriteAllText("$root\out\release\release.json", ($release | ConvertTo-Json -Depth 8))
[IO.File]::WriteAllText("$root\out\release\SHA256SUMS.txt", "$hash  $($setup.Name)`n")
Get-ChildItem -Recurse -File $app | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_).Hash.ToLower(), $_.FullName.Substring($app.Length + 1) }
Get-Content out/release/SHA256SUMS.txt
