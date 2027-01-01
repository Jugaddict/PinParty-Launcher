# Security

## Reporting a problem

If Microsoft Defender or another antivirus reports a PinParty file, leave it quarantined and don't add an exclusion. [Open an issue](https://github.com/Jugaddict/PinParty-Launcher/issues) with the detection name, the PinParty version and the date. Leave out your name and folder paths.

## The withdrawn installer

An earlier `PinPartySetup.exe` was reported as `Trojan:Win32/Wacatac.B!ml` and withdrawn. Its SHA-256 is `641A781DB89E453BCCE36CA700F4820C08F10061B9A7CA1009F2D2E6736939FE`. Do not run it. It is not used, included or offered here, and the current installer shares no program files with it.

### What we found

**The cause is not proven.** The original file is no longer available to study, so its reviewed source was rebuilt on a throwaway machine on December 31, 2026 and checked with the same Defender signature version that was recorded after the detection, 1.469.58.0. Neither the rebuilt installer nor any program inside it was reported, both in a direct scan and when opened as downloaded files with real-time and cloud protection on. They were never run.

The `!ml` ending means Defender's machine learning judged the file, rather than a match with known malware. Those verdicts can depend on things a rebuild does not reproduce, such as the exact file and how rarely it has been seen. So this does not clear the old installer, and it stays withdrawn.

It also means **a clean scan of a new build is weak evidence**, because a rebuild of the old one passes the same scan. That is why publishing also needs the manual steps [below](#before-publishing).

### Why it was a poor design either way

Whatever set off the detection, the source showed several things that a trustworthy installer should not do:

| Old installer | Now |
|---|---|
| Carried other programs hidden inside one `.exe` and wrote them out when run | A standard Inno Setup installer that installs ordinary files |
| Included Haggle's loader, which copies another program into its own memory by hand, with Windows memory protections switched off | Not included. A small bridge built here with those protections on |
| Closed the Steam game and moved PopCap's unpacked program so it could run without Steam | Steam always starts the game, and PopCap's files stay where they are |
| Opened a local web server that could click in the game and take pictures of its window | No local server. It only makes outgoing HTTPS requests to the lobby and GitHub |
| Built on a personal PC, with no way to match it to source | Built by GitHub from public source, with a signed build record |
| No uninstaller | Uninstalls and restores the game folder |

The bridge still connects to a running game to read the score and set the character. Some security tools treat that technique with suspicion whoever uses it. That is one more reason to get releases signed and reviewed by Microsoft.

## What protects players now

- **Approval.** A release stays a private draft until the owner publishes it. Drafts and previews are never offered as updates.
- **Integrity.** An update is installed only when its size and SHA-256 match the published release, over HTTPS from GitHub. Files inside it are checked again before being copied to a game.
- **Limits.** PinParty runs without administrator rights. In a game folder it can write only `levelpacks/*.pak`, and never replaces a file it doesn't recognise.
- **Links.** A `pinparty:` link can only connect to the PinParty website. Other addresses are ignored.
- **Testing.** Every build is scanned, installed, updated, rolled back and removed on a clean Windows machine with Defender's protection on. Any detection stops the build.

The hash and the installer come from the same GitHub account, so they protect against damaged or swapped downloads, not against someone taking over that account. Use two-factor sign-in on it. Once PinParty is code-signed, installed copies also refuse an update from a different publisher.

## Code signing

Releases are not signed yet, so Windows shows an unknown publisher and may warn before running them. Microsoft's [Artifact Signing](https://learn.microsoft.com/azure/artifact-signing/quickstart) is the best fit. It [starts at $9.99 a month](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation), works from GitHub, and accepts individual developers in the United States and Canada after an identity check of 1 to 30 business days. Only the owner can do that check. Signing shows a verified name, but Microsoft says new programs can still get a SmartScreen warning until enough people have installed them.

After the identity check, add signing to `scripts/build.ps1` for `PinParty.exe`, `PinParty.Core.dll`, `PinParty.Match.dll`, `PinPartyBridge.dll`, the uninstaller and the installer, before their hashes are recorded.

## Before publishing

1. The release's checks passed, and the changes since the last release were read by a person.
2. Submit the draft's installer to [Microsoft as its developer](https://www.microsoft.com/en-us/wdsi/filesubmission) and wait for the result. Publish only when it is clean.
3. On a normal Windows PC with Defender fully on, download the draft installer in a browser and run it. Stop at any detection.
4. Check that both real games are found, play a round in each with a built-in character, and one as Akari in Nights.
5. Uninstall, and check that both games still start from Steam with their saves.
