# Stage a Windows App Installer distribution. No uploads or certificate installation.
param([string]$SigningThumbprint)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'out/app'
$out = Join-Path $root 'out/msix'
$stage = Join-Path $out 'payload'
New-Item -Type Directory -Path $stage -Force | Out-Null
Copy-Item "$app/*" $stage -Recurse
$catalog = Get-Content "$stage/content.json" -Raw | ConvertFrom-Json
$release = $catalog.version
if ($release -notmatch '^\d+\.\d+\.\d+$') { throw 'Only stable versions can be packaged.' }
$version = "$release.0"
$publisher = 'CN=PinParty Validation Only'
$kit = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Directory | Where-Object { $_.Name -match '^10\.0\.\d+\.0$' -and (Test-Path "$_\x64\makeappx.exe") } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$kit) { throw 'Windows SDK packaging tools missing.' }
$tools = Join-Path $kit.FullName x64
if ($SigningThumbprint) {
    if ($SigningThumbprint -notmatch '^[a-fA-F0-9]{40}$') { throw 'Expected a signing certificate thumbprint.' }
    $cert = Get-Item "Cert:\CurrentUser\My\$SigningThumbprint"
    if (!$cert.HasPrivateKey) { throw 'Missing signing key.' }
    $publisher = [Security.SecurityElement]::Escape($cert.Subject)
}
Add-Type -AssemblyName System.Drawing
$icon = [Drawing.Icon]::ExtractAssociatedIcon("$stage/PinParty.exe")
$bitmap = $icon.ToBitmap()
foreach ($size in 44,50,150) {
    $tile = [Drawing.Bitmap]::new($bitmap,$size,$size)
    $tile.Save("$stage/Logo$size.png",[Drawing.Imaging.ImageFormat]::Png)
    $tile.Dispose()
}
$bitmap.Dispose()
$icon.Dispose()
@"
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
 xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
 xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
 IgnorableNamespaces="uap rescap">
 <Identity Name="Jugaddict.PinParty" Publisher="$publisher" Version="$version" ProcessorArchitecture="x86"/>
 <Properties><DisplayName>PinParty</DisplayName><PublisherDisplayName>Jugaddict</PublisherDisplayName><Logo>Logo50.png</Logo></Properties>
 <Resources><Resource Language="en-US"/></Resources>
 <Dependencies><TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0"/></Dependencies>
 <Applications>
  <Application Id="PinParty" Executable="PinParty.exe" EntryPoint="Windows.FullTrustApplication">
   <uap:VisualElements DisplayName="PinParty" Description="PinParty game night companion" BackgroundColor="#1C143D" Square150x150Logo="Logo150.png" Square44x44Logo="Logo44.png"/>
   <Extensions><uap:Extension Category="windows.protocol"><uap:Protocol Name="pinparty"/></uap:Extension></Extensions>
  </Application>
 </Applications>
 <Capabilities><rescap:Capability Name="runFullTrust"/></Capabilities>
</Package>
"@ | Set-Content "$stage/AppxManifest.xml" -Encoding utf8
$package = "$out/PinParty-$release.msix"
& "$tools/MakeAppx.exe" pack /d $stage /p $package /o /h SHA256
if ($LASTEXITCODE) { throw 'Windows package failed validation.' }
$feed = 'https://github.com/Jugaddict/PinParty-Launcher/releases'
$descriptor = @"
<AppInstaller xmlns="http://schemas.microsoft.com/appx/appinstaller/2018" Version="$version" Uri="$feed/latest/download/PinParty.appinstaller">
 <MainPackage Name="Jugaddict.PinParty" Publisher="$publisher" Version="$version" ProcessorArchitecture="x86" Uri="$feed/download/v$release/PinParty-$release.msix"/>
 <UpdateSettings><OnLaunch HoursBetweenUpdateChecks="0" ShowPrompt="true" UpdateBlocksActivation="true"/></UpdateSettings>
</AppInstaller>
"@
$manifest = [xml](Get-Content "$stage/AppxManifest.xml" -Raw)
$identity = ([xml]$descriptor).AppInstaller.MainPackage
foreach ($key in 'Name','Publisher','Version','ProcessorArchitecture') {
    if ($manifest.Package.Identity.GetAttribute($key) -cne $identity.GetAttribute($key)) { throw "Mismatched $key" }
}
& "$tools/MakeAppx.exe" unpack /p $package /d "$out/check" /o
if ($LASTEXITCODE) { throw 'Cannot verify package contents.' }
foreach ($file in Get-ChildItem $app -Recurse -File) {
    $copy = Join-Path "$out/check" $file.FullName.Substring($app.Length+1)
    if ((Get-FileHash $file.FullName).Hash -ne (Get-FileHash $copy).Hash) { throw "Package mismatch for $copy" }
}
& node "$PSScriptRoot/check-package.mjs" "$out/check"
if ($LASTEXITCODE) { throw "Content integrity checks failed." }
if (!$SigningThumbprint) {
    Write-Host 'Validated unsigned test package. No install feed issued.'
    return
}
& "$tools/SignTool.exe" sign /sha1 $SigningThumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $package
if ($LASTEXITCODE) { throw 'Signing failed.' }
& "$tools/SignTool.exe" verify /pa /v $package
if ($LASTEXITCODE) { throw 'Package signature failed verification.' }
$descriptor | Set-Content "$out/PinParty.appinstaller" -Encoding utf8
Get-FileHash "$out/PinParty.appinstaller",$package
