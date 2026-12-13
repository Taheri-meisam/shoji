# Shoji privacy policy

Last updated: 13 December 2026. Applies to Shoji for Windows and Linux, version 1.15.0 and later.

Shoji is a free, open-source (MIT) desktop app made by Meisam Taheri. It shows a dashboard on a second screen.

## Summary

- Shoji has no accounts, no telemetry, no analytics, no crash reporting and no advertising.
- The author runs no server for Shoji and receives no data from it. Nothing you enter or that Shoji reads is
  sent to the author.
- Everything Shoji stores is kept on your own computer, in one folder that you can read and delete.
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

All of it is in the data folder:

- Windows, installed: `%APPDATA%\Shoji`
- Windows, portable: the `data` folder next to `Shoji.exe`
- Linux: `~/.config/Shoji`

| File | Contents |
|------|----------|
| `config.json` | Your settings, pages and tiles. Also what you typed into them: the weather place, calendar links, web addresses, the Home Assistant address and access token, a GitHub token, the OBS WebSocket password, the MQTT broker address, user name and password, and the phone dashboard key |
| `activity.json` | Time per app for today (Activity tile) |
| `history.json` | The last 24 hours of sensor readings, for the graphs |
| `recap.json` | A summary of the last game session |
| `power.json`, `ai-usage-days.json` | Daily energy and AI usage totals |
| `tasks/` | Commands started with `shoji run` and agent sessions shown on the Tasks tile |
| `update-state.json` | When updates were last checked and what was found |
| `log.txt`, `log.old.txt` | Error messages, at most about 1 MB together |

Tokens and passwords are stored in `config.json` as plain text. They are masked in the Settings window and
protected by your operating system account, not by extra encryption. Anyone who can read your user profile
can read them, so use tokens with the smallest rights that work (for example a read-only GitHub token).

Sharing a layout (Settings, export or share pages) never includes tokens, keys, passwords or calendar links.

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

- Remove a token, password, calendar link or address in Settings and it is deleted from `config.json`.
- Remove a tile and Shoji stops reading and sending what that tile needed.
- Delete any file in the data folder, or the whole folder, at any time. Shoji starts again with defaults.
- Uninstalling from Windows Settings asks whether to delete your settings and data too. A silent uninstall
  (`winget uninstall`) keeps the data folder, and so does `install.sh --remove` on Linux: delete
  `%APPDATA%\Shoji` or `~/.config/Shoji` to remove everything.

There is no Shoji account, so there is nothing to close and nothing held elsewhere to request or erase.
Tokens you created at other services (GitHub, Home Assistant) stay valid there until you revoke them at
that service.

## Your controls

- Every online tile is optional. A dashboard with only hardware tiles and the update check switched off
  makes no internet connections.
- The update check, MQTT and the phone dashboard each have their own switch in Settings.
- Location: set a city in Settings, Weather & time, and Windows location is never read. You can also deny
  location access to desktop apps in Windows Settings, Privacy & security, Location.
- Portable mode keeps everything in one folder and writes nothing to the registry.

## Children

Shoji is a general-purpose utility. It is not directed at children and collects no data about anyone.

## Changes

Changes to this policy are made in this file. Its history is public:
https://github.com/Taheri-meisam/shoji/commits/main/PRIVACY.md

## Contact

Questions and requests: https://github.com/Taheri-meisam/shoji/issues
