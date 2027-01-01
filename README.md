# PinParty for Windows

PinParty connects your own Steam copies of Peggle Deluxe and Peggle Nights to the [PinParty lobby](https://pinparty-game-night.meshedhamster128.chatgpt.site/). It finds your games, adds PinParty's own maps and characters, and follows your score while you play.

> **Not released yet.** PinParty is still being tested with the real games, so there is no Windows download under [Releases](https://github.com/Jugaddict/PinParty-Launcher/releases/latest) yet. If you still have an older `PinPartySetup.exe`, do not run it. See [Security](SECURITY.md).

## Windows automatic updates

For the signed distribution, use the published **PinParty.appinstaller** on Windows 10 build 19041 or later. Open PinParty from Start before joining a lobby. Windows checks for updates on each launch. If Peggle is open, leave PinParty running and close Peggle to let deferred map updates finish. Never install a validation build.

Choose Akari in the Nights lobby and in the game. A green peg drops a Mini Akari ball. In Deluxe the original roster is unchanged.

See [Windows updates](guides/windows-updates.md) for the release process, checks and removal. The following ZIP instructions apply only to the portable edition, which requires manual updates.

## Portable setup

You need Windows 10 (version 1903 or later) or Windows 11, and Peggle Deluxe, Peggle Nights or both installed through Steam. There is nothing to install.

1. Open the [latest release](https://github.com/Jugaddict/PinParty-Launcher/releases/latest) and download the file named `PinParty` followed by the version, ending in `.zip`.
2. Unzip it into a folder you will keep, such as Documents.
3. Close Peggle, then open `PinParty.exe` in that folder. It checks each game separately.
4. When it says **You're ready to play**, choose **Open PinParty** to go to the lobby, then choose **Connect app** there.

### Play

Start Peggle from Steam with PinParty open. In Peggle Nights, PinParty's characters appear in the game's own character menu beside the originals. Click one, then press Play. In a lobby round, open the agreed map in Quick Play and choose your character yourself. PinParty checks both and follows your score.

For a new version, close Peggle and PinParty, then unzip the new download over the same folder.

### Set up with an AI assistant

If you use a desktop AI assistant that can work on your PC, paste this:

```text
Help me set up PinParty on this Windows PC.
1. Open https://github.com/Jugaddict/PinParty-Launcher/releases/latest and find the PinParty .zip and SHA256SUMS.txt. If there is no PinParty .zip, stop and tell me it is not released yet. Do not get it from anywhere else.
2. Download both, and check that the .zip's SHA-256 matches SHA256SUMS.txt. If it does not match, delete it and stop.
3. If Microsoft Defender or SmartScreen shows a warning, stop and tell me exactly what it says. Do not turn off protection, add an exclusion or bypass the warning.
4. Unzip it into a PinParty folder in my Documents. Ask me to close Peggle, then open PinParty.exe.
5. Tell me what it says about Peggle Deluxe and Peggle Nights.
```

## Troubleshooting

| What you see | What to do |
|---|---|
| A Microsoft Defender detection | Leave the file quarantined and do not add an exclusion. [Report it](https://github.com/Jugaddict/PinParty-Launcher/issues) with the detection name and PinParty version. |
| "Windows protected your PC" | Windows shows this for programs it has not seen often. Check the file against `SHA256SUMS.txt` in the release. If you are unsure, don't run it. |
| A game is not found | Install it in Steam and choose **Repair**. If it is installed somewhere unusual, choose **Choose folder** and pick the folder that contains `Peggle.exe` or `PeggleNights.exe`. |
| "A different file with this name is already there" | PinParty never overwrites files it doesn't recognise. Move that file out of the game's `levelpacks` folder, then choose **Repair**. |
| Files are missing or changed | Close Peggle and choose **Repair**. |
| A new version causes trouble | Close Peggle and PinParty, then unzip the earlier version over the folder. |
| Connect does nothing in the lobby | Open `PinParty.exe` once from its folder, then try Connect again. |
| The lobby says you need an update | Choose **Check for updates**, then unzip the new version over the folder with Peggle and PinParty closed. |

## Remove PinParty

Choose **Remove from PC** in PinParty, then delete its folder. This takes PinParty's maps out of your games and puts back any file it replaced. Your saves, other mods and other maps are not touched. A PinParty file you edited yourself is left where it is.

## What PinParty changes on your PC

- The folder you unzipped, and its records in `%LocalAppData%\PinParty`.
- The `pinparty:` link type, for your Windows account only, so the lobby can open PinParty.
- While a lobby round is running, it connects to the Peggle window that Steam opened, to add characters to the character menu and read your score. It does not change the game's program files or start the game without Steam.
- Map files (`.pak`) in the `levelpacks` folder of your games. It cannot write anywhere else in a game folder.

## For maintainers

- [Add a character or map](guides/adding-content.md)
- [Game integration and its limits](native/README.md)
- Build the download on Windows with `scripts/build.ps1`. It writes `out/release`. Nothing is published automatically.
- [Security review and code signing](SECURITY.md)

The older browser-based map installer in `docs/` and `Mod Installer.html` still works for adding Moonfall Shrine to Nights. It is served from the `stable` branch.
