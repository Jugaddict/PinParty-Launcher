# PinParty for Windows

PinParty connects your own Steam copies of Peggle Deluxe and Peggle Nights to the [PinParty lobby](https://pinparty-game-night.meshedhamster128.chatgpt.site/). It finds your games, adds PinParty's original maps and characters, and keeps them up to date.

> **The first Windows release has not been published yet.** Until it appears under [Releases](https://github.com/Jugaddict/PinParty-Launcher/releases/latest), there is no PinParty installer to download. If you still have an older `PinPartySetup.exe`, do not run it. See [Security](SECURITY.md).

## Set up PinParty

You need Windows 10 (version 1903 or later) or Windows 11, and Peggle Deluxe, Peggle Nights or both installed through Steam.

1. Open the [latest release](https://github.com/Jugaddict/PinParty-Launcher/releases/latest) and download the file named `PinPartySetup` followed by the version.
2. Close Peggle, then run the file. It installs for your Windows account only and does not ask for administrator rights.
3. PinParty opens and checks each game separately. When it says **You're ready to play**, choose **Open PinParty** to go to the lobby.

You only do this once. PinParty checks for a new approved version each time it opens, and updates itself when no game is running.

### Set up with an AI assistant

If you use a desktop AI assistant that can work on your PC, paste this:

```text
Help me set up PinParty on this Windows PC.
1. Open https://github.com/Jugaddict/PinParty-Launcher/releases/latest and find the PinPartySetup .exe and SHA256SUMS.txt. If there is no PinPartySetup file, stop and tell me it is not released yet. Do not get it from anywhere else.
2. Download both, and check that the .exe's SHA-256 matches SHA256SUMS.txt. If it does not match, delete it and stop.
3. If Microsoft Defender or SmartScreen shows a warning, stop and tell me exactly what it says. Do not turn off protection, add an exclusion or bypass the warning.
4. Ask me to close Peggle, then run the installer.
5. When PinParty opens, tell me what it says about Peggle Deluxe and Peggle Nights.
```

## Troubleshooting

| What you see | What to do |
|---|---|
| A Microsoft Defender detection | Leave the file quarantined and do not add an exclusion. [Report it](https://github.com/Jugaddict/PinParty-Launcher/issues) with the detection name and PinParty version. |
| "Windows protected your PC" | Windows shows this for programs it has not seen often. Check the file against `SHA256SUMS.txt` in the release. If you are unsure, don't run it. |
| A game is not found | Install it in Steam and choose **Repair**. If it is installed somewhere unusual, choose **Choose folder** and pick the folder that contains `Peggle.exe` or `PeggleNights.exe`. |
| "A different file with this name is already there" | PinParty never overwrites files it doesn't recognise. Move that file out of the game's `levelpacks` folder, then choose **Repair**. |
| Files are missing or changed | Close Peggle and choose **Repair**. |
| An update causes trouble | Choose **Previous version**. PinParty won't reinstall the newer one by itself. |
| The lobby says you need an update | Close Peggle, open PinParty and choose **Check for updates**. |

## Uninstall

Use **Settings > Apps > Installed apps > PinParty**. This removes PinParty's maps from your games and puts back any file it replaced. Your saves, other mods and other maps are not touched. A PinParty file you edited yourself is left where it is.

## What PinParty changes on your PC

- Its own folder, `%LocalAppData%\Programs\PinParty`, and its records in `%LocalAppData%\PinParty`.
- A Start menu shortcut, a desktop shortcut if you want one, and the `pinparty:` link type.
- While a lobby round is running, it connects to the Peggle window that Steam opened, to pick your character and read your score. It does not change the game's program files or start the game without Steam.
- Map files (`.pak`) in the `levelpacks` folder of your games. It cannot write anywhere else in a game folder.

## For maintainers

- [Add a character or map](guides/adding-content.md)
- [Publish a release](guides/releasing.md)
- [Security review and code signing](SECURITY.md)

The older browser-based map installer in `docs/` and `Mod Installer.html` still works for adding Moonfall Shrine to Nights. It is served from the `stable` branch.
