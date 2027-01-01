# Add a character or map

Every piece of content is a folder in `components/`. PinParty installs what is listed there and tells the lobby which versions each player has. A map needs no change to the app.

## A map

1. Copy `components/moonfall-shrine` to `components/<your-map-id>`. Ids use lowercase letters, numbers and hyphens, and never change once released.
2. Put your `.pak` in its `files` folder. Use only your own artwork and level data, never files from the games.
3. Edit `component.json`:

| Field | Meaning |
|---|---|
| `id` | Same as the folder name and the id on the website. |
| `version` | Raise it whenever the files change. The lobby compares it exactly. |
| `kind` | `map`, `character` or `integration`. |
| `editions` | `nights`, `deluxe` or both. List only games you have tested. |
| `requires` | Ids of other components this one needs. |
| `files[].path` | Where it goes in the game folder. Only `levelpacks/<name>.pak` is allowed. |
| `files[].previous` | SHA-256 of older copies and may be replaced. Leave it empty for new maps. |

The build works out the file hashes, so you never type them.

## A character

A character's picture and abilities are part of the game integration (`native/`), so a new one needs both [a change there](../native/README.md#adding-a-character) and a `component.json` with `"kind": "character"` and the integration listed in `requires`. A character is only offered as ready when the integration it needs is installed and unchanged.

## Then

1. Add the same id and version to the website's registry in the PinParty repository.
2. Test it in the real game, for each edition you listed.
3. Publish the new download here first, and publish the website change after it, so players can update before the lobby asks for the new version.
