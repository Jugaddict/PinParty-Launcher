# PinParty Launcher

## Desktop shortcut setup

Download the source ZIP from the [latest stable release](https://github.com/Jugaddict/PinParty-Launcher/releases/latest) and extract it into a fresh folder under local app data. Create a desktop shortcut named PinParty Mod Installer to the extracted Mod Installer.html in Edge or Chrome. No build, shell script, administrator access or executable is required. Leave launching the shortcut to the player.

Close Nights and click Update maps & check Akari, then choose the Peggle Nights folder. The local installer includes the approved Moonfall Shrine data and reads the latest stable catalog when run. It verifies hashes before installing map data and checks existing Akari files. A new installer version requires refreshing the downloaded folder and shortcut. It cannot install or update Haggle, Akari or a native bridge. Verify custom files again in the lobby. Steam launch does not select a board or load Akari.

For maintainers, run `node build-local.mjs` after editing docs and `node build-local.mjs --check` before promotion. The standalone HTML embeds local app logic and fetches data only.

## Optional hosted app

[Open and install in Chrome or Edge](https://jugaddict.github.io/PinParty-Launcher/)

Online Windows web app for Peggle Nights. Use Install launcher or the browser's install menu, then open it from Start. Close Nights and select the folder containing PeggleNights.exe. The app requests folder access each time you check maps. It only writes catalogued .pak files in levelpacks. Unknown versions are preserved. Local files are never uploaded.

The app checks for an existing Moonfall mod, Haggle and cache. This cannot verify gameplay. It does not install programs or mods, launch the game, or capture scores. Open the lobby, verify the map there and choose the board in Quick Play. If folder access is blocked, copy a missing pack from docs/packs to levelpacks. Preserve unfamiliar files. Uninstall through the browser’s app settings. Maps remain installed.

## Releases

GitHub Pages serves docs from the stable branch. Develop on main. Run node test.mjs and node --check docs/app.mjs using Node 24. Review changes before fast-forwarding stable and tagging the reviewed commit. Bump both docs/version.json and docs/app.mjs for each release. Keep the map catalog synchronized with the lobby and verify hashes against approved data before promotion.

Installed clients load online on startup and check version.json every ten minutes while open. Map writes require a folder selection. No offline cache or remote code downloads from release attachments. To revert, publish the previous source with a new version.
