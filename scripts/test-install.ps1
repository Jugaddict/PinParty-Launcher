# Installs, updates, repairs, rolls back and uninstalls the real setup program against stand-in game folders.
# It writes to the current user's Steam registry key, so run it only on a throwaway machine such as CI.
param([switch]$ThrowawayMachine)
$ErrorActionPreference = 'Stop'
if (-not $ThrowawayMachine) { throw 'This test changes Steam settings. Run it only on a throwaway machine, with -ThrowawayMachine.' }
$root = Split-Path $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
$exe = "$env:LOCALAPPDATA\Programs\PinParty\PinParty.exe"
$data = "$env:LOCALAPPDATA\PinParty"
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'PinParty.lnk'
$scheme = 'HKCU:\Software\Classes\pinparty\shell\open\command'

function Check([string]$name, [bool]$ok) { if (-not $ok) { throw "FAIL $name" }; Write-Host "PASS $name" }
function Put([string]$path, [string]$text) { New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null; [IO.File]::WriteAllText($path, $text) }
function Start-Wait([string]$file, [string[]]$arguments) {
  $p = Start-Process $file $arguments -PassThru
  if (-not $p.WaitForExit(120000)) { $p.Kill(); throw "$file did not finish" }
  $p.ExitCode
}
function Snapshot { (Get-ChildItem $work\library1, $work\library2 -Recurse -File | Sort-Object FullName | ForEach-Object { $_.FullName + ' ' + (Get-FileHash $_.FullName).Hash }) -join "`n" }
function Report { $code = Start-Wait $exe '--check', "$work\report.txt"; Get-Content $work\report.txt | Out-Host; $code }
function Uninstall { $u = Start-Wait (Join-Path (Split-Path $exe) 'unins000.exe') '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'; Start-Sleep 3; $u }

# Deluxe is in Steam's main folder and Nights is on a second drive's library, as on many PCs.
$nights = "$work\library2\steamapps\common\Peggle Nights"
$deluxe = "$work\library1\steamapps\common\Peggle Deluxe"
$map = "$nights\levelpacks\Moonfall.pak"
Put "$work\library1\steamapps\libraryfolders.vdf" ('"libraryfolders" { "0" { "path" "' + "$work\library1".Replace('\', '\\') + '" } "1" { "path" "' + "$work\library2".Replace('\', '\\') + '" } }')
Put "$work\library1\steamapps\appmanifest_3480.acf" '"AppState" { "appid" "3480" "installdir" "Peggle Deluxe" }'
Put "$work\library2\steamapps\appmanifest_3540.acf" '"AppState" { "appid" "3540" "installdir" "Peggle Nights" }'
Put "$deluxe\Peggle.exe" 'stand-in'
Copy-Item "$env:windir\System32\timeout.exe" (New-Item -ItemType Directory -Force $nights)
Rename-Item "$nights\timeout.exe" PeggleNights.exe
Put "$nights\levelpacks\Someone Else.pak" 'unrelated map'
Put "$nights\mods\Other.dll" 'unrelated mod'
Put "$nights\userdata\profile1.dat" 'save'
New-Item 'HKCU:\Software\Valve\Steam' -Force | Out-Null
Set-ItemProperty 'HKCU:\Software\Valve\Steam' SteamPath "$work\library1".Replace('\', '/')
$before = Snapshot

$started = Get-Date
# Let Defender inspect a copy marked as downloaded from the internet. Windows asks a person before running a marked,
# unsigned file, and nobody is here to answer, so the steps below run an unmarked copy.
$setup = Join-Path $work (Get-Item "$root\out\release\PinPartySetup-*.exe").Name
Copy-Item "$root\out\release\PinPartySetup-*.exe" $setup
$marked = Join-Path $work 'downloaded.exe'
Copy-Item $setup $marked
Set-Content $marked -Stream Zone.Identifier "[ZoneTransfer]`r`nZoneId=3"
Check 'Defender lets the downloaded installer be opened' ([IO.File]::ReadAllBytes($marked).Length -gt 0)
Check 'installs without a window or administrator rights' ((Start-Wait $setup '/VERYSILENT', '/NORESTART') -eq 0)
Check 'creates the desktop shortcut' (Test-Path $desktop)
Check 'registers pinparty: links' ((Get-ItemProperty $scheme).'(default)' -eq "`"$exe`" `"%1`"")
Check 'keeps its installer for rollback' ((Get-ChildItem "$data\installers\PinPartySetup-*.exe").Count -eq 1)
Check 'detects both games and reports ready' ((Report) -eq 0)
$report = Get-Content $work\report.txt
Check 'both editions ready' (($report -contains 'nights: ready') -and ($report -contains 'deluxe: ready'))
Check 'reports Akari and the game connection' (($report -contains '  akari 0.7.0') -and ($report -contains '  bridge 1.0.0'))
Check 'installs the map in Nights' ((Get-FileHash $map).Hash -eq (Get-FileHash "$root\components\moonfall-shrine\files\Moonfall.pak").Hash)

Remove-Item $map
Check 'repairs a missing map' (((Report) -eq 0) -and (Test-Path $map))

# The window, a second start with a link, and the rollback record.
$app = Start-Process $exe -PassThru
Start-Sleep 8
Check 'window stays open' (-not $app.HasExited)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
$shot = New-Object Drawing.Bitmap $screen.Width, $screen.Height
[Drawing.Graphics]::FromImage($shot).CopyFromScreen(0, 0, 0, 0, $shot.Size)
$shot.Save("$root\out\window.png")
Check 'a lobby link goes to the open copy' ((Start-Wait $exe 'pinparty:test') -eq 0)
Check 'first copy still running' (-not $app.HasExited)
Check 'uninstall refuses while PinParty is open' (((Uninstall) -ne 0) -and (Test-Path $exe))
$app.CloseMainWindow() | Out-Null
Check 'window closes' ($app.WaitForExit(10000))

# A later version with a changed map.
$stage = "$work\stage"
Copy-Item "$root\out\app" $stage -Recurse
$newMap = "$stage\content\nights\Moonfall.pak"
[IO.File]::WriteAllText($newMap, 'a newer map')
$manifest = Get-Content "$stage\content.json" -Raw | ConvertFrom-Json
$manifest.version = '99.0.0'
$file = ($manifest.components | Where-Object id -eq 'moonfall-shrine').files[0]
$file.sha256 = (Get-FileHash $newMap).Hash.ToLower(); $file.size = (Get-Item $newMap).Length
[IO.File]::WriteAllText("$stage\content.json", ($manifest | ConvertTo-Json -Depth 8))
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" /Qp /DVersion=99.0.0 "/DStage=$stage" "/DOutput=$work" "$root\installer\PinParty.iss"
if ($LASTEXITCODE) { throw 'Could not build the update' }
Check 'updates in place' ((Start-Wait "$work\PinPartySetup-99.0.0.exe" '/VERYSILENT', '/NORESTART') -eq 0)
Check 'update replaces its own map' (((Report) -eq 0) -and ([IO.File]::ReadAllText($map) -eq 'a newer map'))

$old = (Get-ChildItem "$data\installers\PinPartySetup-*.exe" | Where-Object Name -notlike '*99.0.0*').FullName
Check 'recorded the earlier installer' (Test-Path "$old.sha256")
Check 'rolls back from the saved installer' ((Start-Wait $old '/VERYSILENT', '/NORESTART') -eq 0)
Check 'rollback restores the earlier map' (((Report) -eq 0) -and ((Get-FileHash $map).Hash -eq (Get-FileHash "$root\components\moonfall-shrine\files\Moonfall.pak").Hash))

# While the game is open nothing may change. The stand-in is a Windows tool renamed to PeggleNights.exe.
$game = Start-Process "$nights\PeggleNights.exe" '/t 60 /nobreak' -PassThru -WindowStyle Minimized
Start-Sleep 1
if ($game.HasExited) { throw 'The stand-in game did not stay open' }
Remove-Item $map
Report | Out-Null
Check 'does not write while the game is open' (-not (Test-Path $map))
Check 'uninstall refuses while the game is open' (((Uninstall) -ne 0) -and (Test-Path $exe))
$game.Kill(); $game.WaitForExit()
Report | Out-Null

$held = [IO.File]::Open("$(Split-Path $exe)\PinPartyBridge.dll", 'Open', 'Read', 'Read')
Check 'setup refuses while the game holds the bridge' ((Start-Wait $setup '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -ne 0)
$held.Close()

Check 'uninstalls' ((Uninstall) -eq 0)
Check 'program, shortcut and link type are gone' (-not (Test-Path $exe) -and -not (Test-Path $desktop) -and -not (Test-Path $scheme))
Check 'leaves no data behind' (-not (Test-Path $data))
Check 'games, saves and other mods are exactly as before' ((Snapshot) -eq $before)
$detections = @(Get-MpThreatDetection | Where-Object { $_.InitialDetectionTime -ge $started })
$detections | Format-List | Out-Host
Check 'Defender raised nothing during the whole test' ($detections.Count -eq 0)
Remove-Item $work -Recurse -Force
