# Portable updates

Extract the entire ZIP. Open PinParty directly for a check at launch and every 30 minutes. Check for updates retries immediately. Starting from a lobby link checks local files only until you request updates. Close Peggle to finish pending changes.

The website catalog lists versions and hashes. PinParty only fetches newer versions of bundled map packs from the fixed stable packs directory on GitHub. It accepts up to 12 MiB per map, checks SHA-256 and retains verified data under LocalAppData/PinParty/maps for offline use. An app release introduces new map locations. A different existing file stays untouched.

Characters and executable files only change when you extract a new ZIP. Notices compare custom character versions against the bundle and check GitHub for a newer stable ZIP with SHA256SUMS.txt. A catalog notice can precede a release. View releases opens GitHub in your browser. Verify the ZIP before extracting it with both programs closed.

Follow SECURITY.md before publishing. Keep the reviewed ZIP and checksum together. Never distribute a rebuilt substitute for the reviewed bytes.
