# Unzips, runs, repairs, updates and removes the real PinParty download against stand-in game folders.
# It writes to the current user's Steam registry key, so run it only on a throwaway machine such as CI.
param([switch]$ThrowawayMachine)
$ErrorActionPreference = 'Stop'
if (-not $ThrowawayMachine) { throw 'This test changes Steam settings. Run it only on a throwaway machine, with -ThrowawayMachine.' }
$root = Split-Path $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
$exe = "$work\PinParty\PinParty.exe"
$data = "$env:LOCALAPPDATA\PinParty"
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
function Remove-Content { Start-Wait $exe '--remove-content' }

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

$zip = Join-Path $work 'downloaded.zip'
Copy-Item "$root\out\release\PinParty-*.zip" $zip
Expand-Archive $zip "$work\PinParty"
Check 'detects both games and reports ready' ((Report) -eq 0)
$report = Get-Content $work\report.txt
Check 'both editions ready' (($report -contains 'nights: ready') -and ($report -contains 'deluxe: ready'))
Check 'reports Akari and the game connection' (($report -contains '  akari 0.8.1') -and ($report -contains '  bridge 1.0.0'))
Check 'installs the map in Nights' ((Get-FileHash $map).Hash -eq (Get-FileHash "$root\components\moonfall-shrine\files\Moonfall.pak").Hash)

Remove-Item $map
Check 'repairs a missing map' (((Report) -eq 0) -and (Test-Path $map))

# The window, lobby links, and a second start with a link.
$app = Start-Process $exe -PassThru
Start-Sleep 8
Check 'window stays open' (-not $app.HasExited)
Check 'connects lobby links to this folder' ((Get-ItemProperty $scheme).'(default)' -eq "`"$exe`" `"%1`"")
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
$shot = New-Object Drawing.Bitmap $screen.Width, $screen.Height
[Drawing.Graphics]::FromImage($shot).CopyFromScreen(0, 0, 0, 0, $shot.Size)
$shot.Save("$root\out\window.png")
Check 'a lobby link goes to the open copy' ((Start-Wait $exe 'pinparty:test') -eq 0)
Check 'first copy still running' (-not $app.HasExited)
$app.CloseMainWindow() | Out-Null
Check 'window closes' ($app.WaitForExit(10000))

# Exercise the actual WinForms checkbox twice across fresh app instances.
$toggleTest = @'
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
foreach ($expected in 'On','Off') {
    $app = Start-Process $args[0] -PassThru
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(15)
        $box = $null
        do {
            Start-Sleep -Milliseconds 300
            $app.Refresh()
            if (!$app.MainWindowHandle.ToInt64()) { continue }
            $form = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
            $box = $form.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition) |
                Where-Object { $_.Current.Name -like 'Auto-select*' } | Select-Object -First 1
        } while (!$box -and [DateTime]::UtcNow -lt $deadline)
        if (!$box) { throw 'Auto-select checkbox missing' }
        $toggle = $box.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        if ($toggle.Current.ToggleState.ToString() -ne $expected) { throw 'Unexpected initial checkbox state' }
        $toggle.Toggle()
        Start-Sleep -Milliseconds 600
        if ($toggle.Current.ToggleState.ToString() -eq $expected) { throw 'Checkbox did not change' }
    } finally {
        $app.CloseMainWindow() | Out-Null
        if (!$app.WaitForExit(10000)) { throw 'Window did not close' }
    }
}
'@
Set-Content "$work/check-toggle.ps1" $toggleTest
powershell.exe -NoProfile -File "$work/check-toggle.ps1" $exe
Check 'Auto-select toggles off, persists across restart and toggles on' ($LASTEXITCODE -eq 0)

# A later version with a changed map.
$stage = "$work\PinParty"
$newMap = "$stage\content\nights\Moonfall.pak"
[IO.File]::WriteAllText($newMap, 'a newer map')
$manifest = Get-Content "$stage\content.json" -Raw | ConvertFrom-Json
$manifest.version = '99.0.0'
$file = ($manifest.components | Where-Object id -eq 'moonfall-shrine').files[0]
$file.sha256 = (Get-FileHash $newMap).Hash.ToLower(); $file.size = (Get-Item $newMap).Length
[IO.File]::WriteAllText("$stage\content.json", ($manifest | ConvertTo-Json -Depth 8))
Check 'update replaces its own map' (((Report) -eq 0) -and ([IO.File]::ReadAllText($map) -eq 'a newer map'))

Expand-Archive $zip "$work\PinParty" -Force
Check 'unzipping the earlier version restores its map' (((Report) -eq 0) -and ((Get-FileHash $map).Hash -eq (Get-FileHash "$root\components\moonfall-shrine\files\Moonfall.pak").Hash))

# While the game is open nothing may change. The stand-in is a Windows tool renamed to PeggleNights.exe.
$game = Start-Process "$nights\PeggleNights.exe" '/t 60 /nobreak' -PassThru -WindowStyle Minimized
Start-Sleep 1
if ($game.HasExited) { throw 'The stand-in game did not stay open' }
Remove-Item $map
Report | Out-Null
Check 'does not write while the game is open' (-not (Test-Path $map))
Check 'removal refuses while the game is open' ((Remove-Content) -ne 0)
# Exercise the UI path as well as the read-only command-line check.
$pendingApp = Start-Process $exe -PassThru
try {
    if (!$pendingApp.WaitForInputIdle(15000)) { throw 'No app window during deferred repair' }
    Start-Sleep -Seconds 3
    Check 'desktop leaves missing map alone while the game is running' (-not (Test-Path $map))
    $game.Kill()
    $game.WaitForExit()
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while (!(Test-Path $map) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 500 }
    Check 'desktop repaired after the game closed without a click' ((Test-Path $map) -and ((Get-FileHash $map).Hash -eq (Get-FileHash "$root\components\moonfall-shrine\files\Moonfall.pak").Hash))
} finally {
    if (!$pendingApp.HasExited) {
        $pendingApp.CloseMainWindow() | Out-Null
        Check 'deferred app closed' ($pendingApp.WaitForExit(15000))
    }
}
Report | Out-Null

Check 'removes its maps and lobby link' (((Remove-Content) -eq 0) -and -not (Test-Path $map) -and -not (Test-Path $scheme))
Check 'games, saves and other mods are exactly as before' ((Snapshot) -eq $before)
Remove-Item $work -Recurse -Force
