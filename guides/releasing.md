# Publish a release

Nothing reaches players until you publish a draft on GitHub. That click is the approval step.

1. Set `version` in `version.json`. Use the last number for fixes and new content, the middle for new features, and the first for changes that break older versions. Raise `minVersion` only when older versions can no longer play.
2. Add a `## <version>` section to `CHANGELOG.md`. It becomes the release notes.
3. Merge to `main` once the checks pass, then tag it: `git tag v1.0.1 && git push origin v1.0.1`.
4. GitHub builds the installer, scans it with Microsoft Defender, installs, updates, rolls back and uninstalls it on a clean machine, then prepares a draft release.
5. Download the installer from the draft and go through the checklist in [SECURITY.md](../SECURITY.md#before-publishing).
6. Publish the draft. Installed copies find it the next time they open.

For a preview, use a version such as `1.1.0-beta.1`. It is marked as a pre-release, and installed copies never update to it by themselves.

## Take a release back

Publish the earlier code again under a higher version. Players can also choose **Previous version** right away. Don't replace files in a published release: installed copies would refuse them because the hash no longer matches. Turn on **Immutable releases** in the repository's settings so nobody can.

## What each release contains

| File | Purpose |
|---|---|
| `PinPartySetup-<version>.exe` | The installer, with everything inside it. |
| `release.json` | Version, minimum version, every component and its file hashes, and the installer's hash. |
| `SHA256SUMS.txt` | The installer's hash, for checking by hand. |

To confirm that an installer was built by GitHub from this source, run `gh attestation verify PinPartySetup-<version>.exe -R Jugaddict/PinParty-Launcher`.

## Build it yourself

On Windows with the .NET SDK 8, Visual Studio 2022 C++ tools, Node.js 24 and Inno Setup 6, run `git submodule update --init`, then `scripts/build.ps1`. `dotnet test tests/PinParty.Core.Tests` also works on Linux and macOS.
