# Changelog

Changes per version, newest first. Versions before 1.23.1 are described on the
[releases page](https://github.com/Taheri-meisam/Shoji/releases).

## 1.23.1 (2026-12-21)

Security: tokens and passwords are no longer stored in `config.json`.

- **Credentials are kept in the operating system's credential store**: Windows Credential Manager on Windows
  (encrypted by Windows for your account), the desktop's keyring on Linux (GNOME Keyring, KWallet or another Secret
  Service, through libsecret). This covers the Home Assistant and GitHub tokens, a Web value tile's request header,
  calendar (iCal) links, the OBS WebSocket password, the MQTT password and the phone dashboard key. `config.json`
  holds a reference (`@secret:…`) in their place; every other setting stays in the file as before.
- **Upgrade**: on the first start, credentials found in `config.json` are moved into the credential store, read
  back to check, and only then removed from the file. Running it again changes nothing. If the store is unavailable
  or the move fails partway, the file is left exactly as it was, Shoji says so at every start and in Settings, and
  it tries again at the next start. A credential typed into `config.json` by hand is moved the same way.
- **No plain-text fallback**: when the credential store can't be used (no keyring, locked, an error), a new token or
  password is not saved and Settings says why. A tile whose token can't be read says so instead of failing quietly.
- **Deleting**: clearing a box, removing a tile or calendar, a new phone key and *Reset everything* delete the
  entries from the store. New: Settings → About & install → *Saved credentials → Delete…*. Uninstalling deletes all
  of them, also a silent uninstall (`winget uninstall`) and `shoji --uninstall` / `install.sh --remove` on Linux.
- **Other places that held credentials**: the layout saved before a setup (`before-setup.json`) now holds references
  too, and an older one is converted; `config.invalid.json` is removed once `config.json` reads fine again; a
  leftover `config.json.tmp` is removed; the MQTT settings are no longer written a second time as one line
  (`Signature`) that included the password.
- **Log**: a Web value tile's address is logged without credentials in it (`?api_key=…`), and a failing deck
  button no longer logs its command line.
- Linux: the .deb depends on `libsecret-1-0`.
- [PRIVACY.md](PRIVACY.md) describes how credentials are stored and how to delete them.
- Tests: `dotnet test tests/Shoji.Tests` (saving, loading, the move, deletion; the real credential store where
  there is one).

Not changed: a key written inside a web address or a deck button's command is part of that setting and stays in
`config.json`; use a Web value tile's *Request header* for API keys.

After upgrading, delete copies of an older `config.json` that you or a backup program made: they still contain the
credentials as plain text.
