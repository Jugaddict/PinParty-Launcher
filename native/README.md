# Game integration

How PinParty adds characters to Peggle Nights' own select screen and follows scores in both games, and what is and isn't proven.

## How it works

1. The player starts the game from Steam, with PinParty open.
2. `BridgeLink` attaches `PinPartyBridge.dll` to the game window's thread with the Windows call `SetWindowsHookEx`. The hook covers that one thread and is removed as soon as the bridge has loaded. No game file is changed.
3. When the Nights character menu opens, the bridge shows PinParty's characters beside the originals. The player clicks one and presses Play.
4. In a lobby round ([protocol](https://github.com/Jugaddict/PinParty/blob/main/docs/companion-protocol.md)), the player opens the agreed map and chooses the agreed character. The bridge checks both. A wrong choice never scores: PinParty asks the player to open the map again.
5. Scoring starts at a fresh zero. The final score is sent when the total has been still for six seconds after the level ends, or when the player leaves the results.

An automatic mode also exists, which starts the game and picks the map and character. It is off (`RoundRunner.Automatic`) and only the tests use it.

Haggle's loader is not used. It moves PopCap's unpacked game program into `mods/cache.bin` and runs that copy without Steam. The bridge uses only the addresses documented by Haggle's SDK and by Moonfall.

## Layout

| Path | Purpose |
|---|---|
| `src/round.hpp` | Round rules, with no Windows or game code |
| `src/characters.hpp` | Characters: id, picker tile, expected power, ability |
| `src/mini_akari.hpp` | Akari's ability: which ball is hers and where it drops |
| `src/nights_balls.hpp` | Balls and pictures inside Nights |
| `src/mini_akari.argb` | Her picture: width, height, then ARGB pixels |
| `src/picker.hpp` | Rules and places for custom characters in the select screen |
| `src/bridge.cpp` | Game memory, input, hooks and the link to PinParty |
| `src/protocol.hpp` | Shared memory, mirrored in `src/PinParty.Match/BridgeLink.cs` |
| `test/` | Rule tests and a stand-in game window |

Build with `build.cmd` in an x86 Visual Studio prompt after `git submodule update --init`. CI runs every test on Windows.

## Akari

Akari plays through Bjorn's tile, which every profile has. While she is selected, a green peg drops an extra ball from the top, drawn as a mini Akari. Her ability is turned on for that board only, and works whichever original character is underneath. A round never counts if it can't be turned on.

- She fills the empty twelfth place in the Nights picker. Press her and a green banner says she is selected, then press Play. Choosing another character lets her go. A red banner says so if her ability can't be loaded.
- During play her picture and the name of her power are shaped windows over the original's.
- The game's own Multiball makes the extra ball, so it scores, hits pegs and can land in the bucket like any other. The bridge then moves it to a random place along the top, as the game does for a Spooky Ball, and draws it with her picture. The game's "Multiball" text still shows. If the move or the picture fails, play goes on with a plain extra ball.
- Her hitbox is a circle of radius 19 (a plain ball is 6), the best fit for her picture, because the game only has round balls. If she hardly moves for 200 physics steps (about two seconds) she shrinks to 6 and falls through.
- The addresses for balls and pictures come from [Peggle Nights Online](https://github.com/supermandrew/peggleonline) (MIT), which uses them in the real game. Build 4 used them in the real game. Setting her size is newer and has only run in the stand-in.
- Not checked: Instant Replay, which may show an ordinary ball instead of her.
- The guide she used to grant is gone. `ActivatePowerup` (0x46AA40) takes the board logic and power on the stack, not in `ecx` as Haggle's SDK says. A real-game log shows this, and the old call failed there.
- Moonfall 0.4.1 only reacted to explicit power ids. The game sends 0 for a normal green peg, as Moonfall 0.6.0's live log shows, so that version most likely never triggered in play. The bridge handles 0.
- Moonfall 0.6.0 replaced Lunar Echo with Lunar Orbit and needs a rebuilt `main.pak`. The bridge doesn't use it.

## Adding a character

1. Add a row to `characters.hpp` with a name and a picture, and add the picture to `bridge.rc` (96 by 96, 24-bit BMP). Never reuse or rename an id. The select screen shows every custom row: the first in the twelfth place, up to six more in a column to the left of the originals.
2. For a new ability, add an `Ability` value, a small tested class like `MiniAkari`, and its case in `Peggle::enable`.
3. Add the id to `CustomCharacters` (and `NightsOnly` if needed) in `RoundRunner.cs`, then to the website's catalog and the release components.

## Limits

| Area | State |
|---|---|
| Nights built-in maps | The player opens the map, and the bridge checks it |
| Moonfall Shrine and other custom maps | The bridge can only reject built-in maps, not tell custom maps apart |
| Nights character | Read back after Play. A different one is refused |
| Marina | Haggle does not list her power id. Any id of 14 or more is accepted |
| Custom characters in Deluxe | None. Only Nights is supported |
| A second custom character | The place beside the originals is tested with a stand-in only, and may cover something in the real menu |
| Deluxe character | Cannot be read back yet. Reported as not confirmed |
| Deluxe score | Inferred from two matching fields. Reported as experimental |
| Custom characters | Drawn as small windows over the game. They may not show in full screen. The game still draws the original underneath |
| Builds | Peggle Deluxe 1.01 and Peggle Nights 1.0 only |

## Tested

- **Rules:** scripted games and a scripted website.
- **Mechanics:** on Windows in CI, attached to a stand-in window with Peggle's memory layout. This covers attaching, messages, hooks, scores, several custom characters and wrong choices.
- **Real Peggle Nights, test build 4:** attaching, selecting Akari, her picture, and the mini Akari ball work, as reported by the player. Her larger hitbox, the power label, lobby rounds, scores and every Deluxe feature are unproven until the check below passes.

## Real-game check

Start with the Akari test kit, which `test-kit.ps1` builds and runs against the stand-in game. [AKARI-TEST.txt](AKARI-TEST.txt) has the steps. It needs no website and writes `akari-test-log.txt`.

Then check whole rounds, built from this repository, with a spare player profile:

```
PinParty.Match.Test.exe --play PinPartyBridge.dll nights kat 0 0
PinParty.Match.Test.exe --play PinPartyBridge.dll nights akari 2 3
PinParty.Match.Test.exe --play PinPartyBridge.dll nights akari -1 -1
PinParty.Match.Test.exe --play PinPartyBridge.dll nights marina 0 0
PinParty.Match.Test.exe --play PinPartyBridge.dll deluxe bjorn 0 0
```

Open the map and choose the character yourself each time: `0 0` is 1-1 and `2 3` is 3-4. Record the printed lines and whether the final score equals the results screen. In the third line, open Moonfall Shrine by hand and note the printed stage and slot.
