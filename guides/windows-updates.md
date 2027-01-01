# PinParty Windows updates

The Windows distribution is a single signed MSIX. The launcher, character abilities, map data and content manifest change together. No executable code comes from a lobby, character card or map pack.

## Players

Install the published PinParty.appinstaller on Windows 10 build 19041 or later with Microsoft App Installer. Check the publisher. Open PinParty from Start before opening Peggle. Windows checks for new releases on launch and can prompt before applying one. The portable ZIP does not register for automatic updates.

On startup the app finds Steam installations and verifies components. It installs missing maps and replaces only recognized versions. If Peggle is running, keep the app open. After the game exits it retries without requiring a repair click. A lobby link by itself only checks existing files. Close the game and use Repair if anything is missing.

In the lobby choose Connect app. For Mini Akari use Nights, select Akari in both the lobby and the game, then press Play. Her power is part of the bundled game integration. Green hits should drop an extra ball from the top. A room assignment alone cannot prove which character the game loaded. Everyone needs the same custom map, only the players using Akari need that character.

Before uninstalling, close Peggle, choose Remove from PC to restore managed levels and then remove PinParty from Windows Settings. Uninstalling directly from Windows can leave map files in the Steam directory.

## Release checks

Run the repository Windows tests in isolation. The default build stages an unsigned test MSIX, unpacks it and compares every payload file. It never publishes a feed. Do not install validation packages or add trust exceptions.

On an authorized release host, use scripts/build.ps1 with SigningThumbprint set to the approved code-signing certificate in the current user's personal store. Use the same publisher identity across releases. Sign the application files before computing component hashes. Only a successful package signature verification emits the App Installer descriptor. Keep keys outside source control.

Validate the signed package and its upgrade on a clean Windows PC with Defender on. Follow SECURITY.md including human review. Verify Steam Deluxe and Nights, all original characters, Mini Akari, the map and four independent scores. Verify removing the app preserves saves and unrelated mods. Check the actual update endpoint with Windows App Installer, including redirects and content types, before public promotion.

Publish the versioned MSIX and PinParty.appinstaller from out/msix together in the matching stable vX.Y.Z GitHub release after verification. Do not publish the staging folders. If recovery is needed, package the previous reviewed content under a higher version and verify the corresponding lobby catalog before promotion.
