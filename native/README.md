# Game integration

How PinParty opens a match in Peggle Deluxe or Peggle Nights, and what is and isn't proven.

## How it works

1. The website sends this player's round: game, map and character ([protocol](https://github.com/Jugaddict/PinParty/blob/main/docs/companion-protocol.md)).
2. `RoundRunner` asks Steam to start the game, as its Play button does. Steam and PopCap's own launcher stay in charge of ownership.
3. `BridgeLink` attaches `PinPartyBridge.dll` to the game window's thread with the Windows call `SetWindowsHookEx`. The hook covers that one thread and is removed as soon as the bridge has loaded. No game file is changed.
4. The bridge waits for the main menu, opens the map, clicks the character's tile in the game's picker, and reads back which green-peg power the game loaded.
5. Scoring starts at a fresh zero. The final score is sent when the total has been still for six seconds after the level ends, or when the player leaves the results.

Haggle's loader is not used. It moves PopCap's unpacked game program into `mods/cache.bin` and runs that copy without Steam. The bridge uses only the addresses documented by Haggle's SDK and by Moonfall.

## Layout

| Path | Purpose |
|---|---|
| `src/round.hpp` | Round rules, with no Windows or game code |
| `src/characters.hpp` | Characters: id, picker tile, expected power, ability |
| `src/lunar_echo.hpp` | Akari's ability |
| `src/akari_button.hpp` | Rules for her button in the picker |
| `src/bridge.cpp` | Game memory, input, hooks and the link to PinParty |
| `src/protocol.hpp` | Shared memory, mirrored in `src/PinParty.Match/BridgeLink.cs` |
| `test/` | Rule tests and a stand-in game window |

Build with `build.cmd` in an x86 Visual Studio prompt after `git submodule update --init`. CI runs every test on Windows.

## Akari

Akari plays through Bjorn's tile, which every profile has. While she is selected, green pegs split the ball and the next turn gets the guide (Lunar Echo). Her ability is turned on for that board only, and works whichever original character is underneath. If it can't be turned on, the round fails. It never continues as someone else.

- **By hand:** with PinParty open and no round running, her button fills the empty twelfth place in the Nights picker. Press it and a green banner says she is selected, then press Play. Choosing another character lets her go. Rounds hide the button, because the lobby's choice stands.
- The game still shows Bjorn's portrait and name.
- Moonfall 0.4.1 only reacted to explicit power ids. The game sends 0 for a normal green peg, as Moonfall 0.6.0's live log shows, so that version most likely never triggered in play. The bridge handles 0.
- Moonfall 0.6.0 replaced Lunar Echo with Lunar Orbit and needs a rebuilt `main.pak`. The bridge doesn't use it.

## Adding a character

1. Add a row to `characters.hpp`. Never reuse or rename an id.
2. For a new ability, add an `Ability` value, a small tested class like `LunarEcho`, and its case in `Peggle::enable`.
3. Add the id to `CustomCharacters` (and `NightsOnly` if needed) in `RoundRunner.cs`, then to the website's catalog and the release components.

## Limits

| Area | State |
|---|---|
| Nights built-in maps | Opened automatically |
| Moonfall Shrine and other custom maps | The player opens the map. The game's position for custom packs is not known. The bridge can only reject built-in maps, not tell custom maps apart |
| Nights character | Chosen automatically and read back. A locked character fails with `character-mismatch` |
| Marina | Haggle does not list her power id. Any id of 14 or more is accepted |
| Deluxe character | Chosen automatically, but cannot be read back yet. Reported as not confirmed |
| Deluxe score | Inferred from two matching fields. Reported as experimental |
| Akari's button | Drawn as a small window over the game. It may not show in full screen |
| Next round | The player returns to the main menu first |
| Builds | Peggle Deluxe 1.01 and Peggle Nights 1.0 only |

## Tested

- **Rules:** scripted games and a scripted website.
- **Mechanics:** on Windows in CI, attached to a stand-in window with Peggle's memory layout. This covers attaching, messages, hooks, scores and a locked character.
- **Real games: not yet.** Menu timing, tile positions, custom maps, Lunar Echo in play, bonuses and every Deluxe feature are unproven until the check below passes.

## Real-game check

Start with the Akari test kit, which `test-kit.ps1` builds, scans and runs under Defender's protection. [AKARI-TEST.txt](AKARI-TEST.txt) has the steps. It needs no website and writes `akari-test-log.txt`.

Then check whole rounds, built from this repository, with a spare player profile and antivirus on:

```
PinParty.Match.Test.exe --play PinPartyBridge.dll nights kat 0 0
PinParty.Match.Test.exe --play PinPartyBridge.dll nights akari 2 3
PinParty.Match.Test.exe --play PinPartyBridge.dll nights akari -1 -1
PinParty.Match.Test.exe --play PinPartyBridge.dll nights marina 0 0
PinParty.Match.Test.exe --play PinPartyBridge.dll deluxe bjorn 0 0
```

Record the printed lines, whether the right map and character appeared, and whether the final score equals the results screen. In the third line, open Moonfall Shrine by hand and note the printed stage and slot.
