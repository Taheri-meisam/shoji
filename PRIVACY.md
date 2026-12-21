# Shoji privacy policy

Last updated: 21 December 2026. Applies to Shoji for Windows and Linux, version 1.23.1 and later.
Versions up to 1.23.0 kept tokens and passwords in `config.json` as plain text; see
[Credentials](#credentials-tokens-passwords-private-links) for what 1.23.1 does with them.

Shoji is a free, open-source (MIT) desktop app made by Meisam Taheri. It shows a dashboard on a second screen.

## Summary

- Shoji has no accounts, no telemetry, no analytics, no crash reporting and no advertising.
- The author runs no server for Shoji and receives no data from it. Nothing you enter or that Shoji reads is
  sent to the author.
- Everything Shoji stores is kept on your own computer: settings and history in one folder that you can read and
  delete, and tokens, passwords and private links in the operating system's own credential store (Windows
  Credential Manager, or the keyring on Linux), never in a file of Shoji's.
- Shoji connects to the internet only for the update check and for the tiles and features you switch on. Each
  connection goes straight from your computer to the service named below.
- The source code is public, so every statement here can be checked:
  https://github.com/Taheri-meisam/shoji

## What Shoji reads on your computer

Depending on the tiles on your pages, Shoji reads:

- Hardware and system readings: CPU, GPU, memory, drives and their health, network speed, battery, power,
  temperatures, fans, frame rate.
- Running programs and the app in focus, for the Top processes, Task manager, Activity, Scenes, Last session
  and Flight recorder tiles. Window titles are used only on the computer itself.
- The song that is playing (title, artist, cover), from the system's media controls.
- Desktop notifications, only while a Notifications tile is on a page. They are held in memory for at most
  24 hours, never written to disk and never sent anywhere, including the phone dashboard.
- Pictures in the folder you choose for a Photo frame tile, and the window or screen area you choose for a
  Mirror tile. They are shown on the dashboard and not copied or sent.
- The usage logs that Claude Code and Codex keep in your home folder, for the AI usage and Tasks & agents
  tiles. Only token counts, model names, times and session states are read.
- Your location from Windows, only when a weather tile is in use and no city has been set, and only if
  Windows location access is allowed for desktop apps.

## What Shoji stores, and where

Everything except credentials is in the data folder:

- Windows, installed: `%APPDATA%\Shoji`
- Windows, portable: the `data` folder next to `Shoji.exe`
- Linux: `~/.config/Shoji`

| File | Contents |
|------|----------|
| `config.json` | Your settings, pages and tiles. Also what you typed into them that is not a credential: the weather place, web addresses, the Home Assistant address, repository names, the MQTT broker address and user name. Where a credential belongs (see below) the file holds only a reference to it: `@secret:` and a random number |
| `before-setup.json` | The pages you had before applying a setup (Settings → Appearance), so they can be brought back. Like `config.json`, it holds references, not credentials |
| `activity.json` | Time per app for today (Activity tile) |
| `history.json` | The last 24 hours of sensor readings, for the graphs |
| `recap.json` | A summary of the last game session |
| `power.json`, `ai-usage-days.json` | Daily energy and AI usage totals |
| `tasks/` | Commands started with `shoji run` and agent sessions shown on the Tasks tile |
| `update-state.json` | When updates were last checked and what was found |
| `log.txt`, `log.old.txt` | Error messages, at most about 1 MB together |

While `config.json` cannot be read (a typing mistake after editing it by hand), a copy of it is kept as
`config.invalid.json`; it is deleted as soon as the file reads fine again.

Sharing a layout (Settings, export or share pages) never includes tokens, keys, passwords, calendar links or the
references to them.

## Credentials (tokens, passwords, private links)

These are credentials to Shoji: the Home Assistant access token, the GitHub token, the request header of a Web
value tile (usually an API key), calendar (iCal) links, the OBS WebSocket password, the MQTT broker password and
the phone dashboard key.

**Where they are kept.** Not in `config.json`, and not in any other file Shoji writes. Each one is handed to the
credential store of your operating system, which encrypts it for your user account:

- **Windows**: Windows Credential Manager, as generic credentials named `Shoji:` followed by a random number.
  Windows encrypts them with a key tied to your Windows sign-in (DPAPI). They stay on this PC and do not roam.
  You can see and delete them in Control Panel → Credential Manager → Windows Credentials.
- **Linux**: the keyring of your desktop, through the Secret Service (GNOME Keyring, KWallet, KeePassXC) and
  libsecret, as items labelled "Shoji: a saved token, password or private link" in your default keyring. The
  keyring encrypts them with your login password. You can see and delete them in Passwords and Keys (Seahorse) or
  KWalletManager.

Shoji has no encryption of its own and no key built into the program; the protection is the operating system's.

**If the credential store cannot be used** (no keyring running on Linux, a locked keyring, an error from Windows),
Shoji does not save the credential and says why. It never falls back to writing it to a file. A tile whose token
cannot be read says so on the tile.

**Upgrading from 1.23.0 or earlier.** On its first start, 1.23.1 moves the credentials it finds in `config.json` and
`before-setup.json` into the credential store, checks that each one can be read back, and only then rewrites the
files without them. `config.invalid.json` and an unfinished temporary copy of `config.json`, if there are any, are
deleted. If the credential store is not available at that moment, nothing is changed and nothing is lost: the
credentials stay where they were and keep working, Shoji shows a warning at every start and in Settings, and it
tries again at the next start. Copies you or a backup program made of an older `config.json` (File History,
OneDrive, a zip of the data folder) still contain those credentials: delete those copies, and consider creating
new tokens at GitHub and Home Assistant if such a copy may have left your computer.

**What this does and does not protect against.** Someone who gets a copy of the data folder, a backup of it, or
the disk without your account's sign-in finds no credentials in it. Like the saved passwords of any other program
in Windows Credential Manager or a Linux keyring, they can be read by programs that run under your own user account
while you are signed in, so keep using tokens with the smallest rights that work (for example a read-only GitHub
token). While Shoji runs it holds the credentials it uses in memory. Settings shows them masked; the phone
dashboard link, which contains its key, is shown in full with a QR code because you need it to connect.

**What is not treated as a credential.** Addresses, the MQTT user name and everything else in `config.json`. If you
put a key inside a web address (`https://example.com/api?key=…` in a Web value or Websites tile) or in the command
of a deck button, it is saved as part of that address or command in `config.json`. For a Web value tile, put the key
in *Request header* instead, which is kept in the credential store. Such keys are left out of `log.txt`.

## What Shoji sends, and to whom

Shoji makes these connections. Apart from the update check, each one happens only when you add the tile or
switch the feature on. Every service receives your IP address, as any internet connection does, and handles
it under its own privacy policy. Requests carry a generic `Shoji` user agent and no identifier for you or
your computer.

| Feature | Service | What is sent |
|---------|---------|--------------|
| Update check (on by default, at most every 12 hours; switch off in Settings, About & install) | GitHub (`api.github.com`, `github.com`) | A request for the latest release. A download only when you choose to update |
| Weather, Hourly forecast, Clock with weather | Open-Meteo (`api.open-meteo.com`, `geocoding-api.open-meteo.com`) | The city name you type, and the coordinates of the place (your chosen city, or your Windows location if no city is set) |
| Agenda, Calendar, meeting reminders | The calendar addresses you enter (Google, Outlook, iCloud, Nextcloud and others) | A request to each iCal link. Events are kept in memory and not written to disk |
| Home Assistant | Your own Home Assistant server | Your access token, state requests and the commands you tap |
| GitHub | GitHub (`api.github.com`) | The repository names you list, and your token if you entered one |
| Markets | Yahoo Finance (`query1.finance.yahoo.com`), CoinGecko (`api.coingecko.com`) | The stock symbols and coin names you list |
| Lyrics | LRCLIB (`lrclib.net`) | Title, artist and length of the song that is playing |
| Twitch chat | Twitch (`irc-ws.chat.twitch.tv`) | The channel name, with an anonymous read-only login |
| Electricity price | hvakosterstrommen.no | The Norwegian price area and the date |
| Websites | The sites you list, and `rdap.org` | A request to each site, and its domain name for the expiry date |
| Web value | The address you enter | The request, with the header you entered if any |
| Ping | The host you set (default `1.1.1.1`) | Ping packets |
| Local models | Your own Ollama, LM Studio or llama.cpp server | A request for the list of models |
| OBS buttons | Your own OBS Studio | The WebSocket password and the commands you tap |
| MQTT (off by default) | The broker you enter | Your broker user name and password, and every few seconds the readings of your tiles: load, temperatures, power, FPS, ping, network speed, the app in focus, whether a full-screen app is running, whether the PC is in use, and the song that is playing |
| Phone dashboard (off by default) | Devices on your local network that open the link | The dashboard readings, to anyone who has the link with its secret key. Window titles and notifications are never included. The page loads an icon font from Google Fonts, so the phone's browser contacts `fonts.googleapis.com` |

Shoji does not sell, share or pass on data to anyone else, and there are no other processors.

## Retention and deletion

Shoji keeps data only on your computer, for as long as you leave it there.

- Remove a token, password or calendar link in Settings (clear the box, remove the calendar, remove the tile, or
  press *New key* for the phone dashboard) and it is deleted from the credential store at once. The same happens
  when you delete it from `config.json` by hand while Shoji is running. An address is deleted from `config.json`.
- Settings → About & install → *Saved credentials* → *Delete…* removes every credential Shoji has stored, on
  Windows and on Linux.
- Remove a tile and Shoji stops reading and sending what that tile needed.
- Delete any file in the data folder, or the whole folder, at any time. Shoji starts again with defaults. The
  credentials are not in that folder: use *Delete…* above first, or delete them in Windows Credential Manager or
  your keyring.
- Uninstalling on Windows (Settings → Apps, or `winget uninstall`) always deletes every credential Shoji stored
  in Windows Credential Manager. From Windows Settings it also asks whether to delete your settings and data; a
  silent uninstall keeps the data folder (`%APPDATA%\Shoji`), which holds references only (unless the move described
  under Credentials never succeeded on that PC, which Shoji warns about at every start).
- On Linux, `install.sh --remove` and `shoji --uninstall` delete the credentials from the keyring and keep
  `~/.config/Shoji`. `apt remove shoji` runs as the system and cannot reach your keyring: run `shoji --uninstall`
  first, or use *Delete…* in Settings.
- A portable copy has no uninstaller: use *Delete…* in Settings before you delete its folder. An installed and a
  portable copy under the same Windows account use the same credential store, so uninstalling (or *Delete…*)
  removes the credentials for both.

There is no Shoji account, so there is nothing to close and nothing held elsewhere to request or erase.
Tokens you created at other services (GitHub, Home Assistant) stay valid there until you revoke them at
that service.

## Your controls

- Every online tile is optional. A dashboard with only hardware tiles and the update check switched off
  makes no internet connections.
- The update check, MQTT and the phone dashboard each have their own switch in Settings.
- Location: set a city in Settings, Weather & time, and Windows location is never read. You can also deny
  location access to desktop apps in Windows Settings, Privacy & security, Location.
- Portable mode keeps settings and history in one folder and writes nothing to the registry. Credentials are in
  Windows Credential Manager on the PC you entered them on; they do not travel with the folder.

## Children

Shoji is a general-purpose utility. It is not directed at children and collects no data about anyone.

## Changes

Changes to this policy are made in this file. Its history is public:
https://github.com/Taheri-meisam/shoji/commits/main/PRIVACY.md

## Contact

Questions and requests: https://github.com/Taheri-meisam/shoji/issues
