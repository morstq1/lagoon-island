<div align="center">

<img src="docs/icon.png" width="96" alt="Lagoon icon">

<img src="docs/screenshots/en/compact-music.png" width="420" alt="Lagoon in its compact state">

# Lagoon

### The Lagoon–style island for Windows

**The iPhone "island", reimagined for your PC.**
Music with live lyrics, weather, timers, screenshots with OCR and translation, an AI chat, clipboard history,
notes, a calendar, notifications and a little character that lives in the pill — all in one soft, springy island at the top of the screen.

**English** · [Русский](README.ru.md)

[![Download](https://img.shields.io/github/v/release/morstq1/lagoon-island?label=Download&style=for-the-badge&color=30D158)](https://github.com/morstq1/lagoon-island/releases/latest)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0A84FF?style=for-the-badge&logo=windows)
![.NET 10](https://img.shields.io/badge/.NET-10-5E5CE6?style=for-the-badge&logo=dotnet)
[![MIT License](https://img.shields.io/badge/license-MIT-8E8E93?style=for-the-badge)](LICENSE)

</div>

> 🌍 **7 languages:** English, Русский, Українська, Español, Deutsch, Português, 中文 — picked automatically from Windows,
> or in Settings → Behavior → Language.
>

---

## Contents

- [What's new in 1.8](#whats-new-in-18)
- [Features](#features)
- [Install (2 minutes, no admin rights)](#install)
- [How to use it](#how-to-use-it)
- [Keyboard shortcuts](#keyboard-shortcuts)
- [Characters](#characters)
- [Claude Code on the island](#claude-code-on-the-island)
- [Privacy and security](#privacy-and-security)
- [FAQ](#faq)
- [Build from source](#build-from-source)

---

## What's new in 3.0

- 🧭 **New shell**: one equal tab row right under the header inside the panel — 13 tabs and the Settings gear, no bottom dock, no burger menu. Your tab order, hidden tabs and start tab are kept.
- 🪟 **Curtain**: swipe the pill (or the open island by its header or side edge) out through the screen edge and a translucent glass card with the character, time and a badge stays there. Pull it back or click it to bring the island home.
- 🔎 **Settings search**, a **Supported programs** page (Axel Keys first, with an honest status) and a **What's new** page. **Alt+click** on the island customises the part you clicked.
- ⌨️ **Smart input**: layout/typo fixes show a hint pill, **Pause** undoes the last fix, terminals and password fields are left alone.

## What's new in 1.8

- ↔️ **Resize the island by pulling its edge**, and **arrange it your way**: drag tabs and Home buttons into your order, hide what you don't use, choose what the idle pill shows.
- 🎚️ **App volume**: a slider for every program that makes sound.
- 👋 **Welcome steps** on the first start, and a **Check** page in settings that says what works, what doesn't and why — with a fix button.
- 🔊 **Volume and brightness** beside the island while they change.
- 📦 **Long jobs** (copying, unpacking, encoding) show in the pill with a ring.
- 💬 **Messages even without the Windows notification center** ("new message", from the messenger's unread counter).
- 📅 **Join a call** from a calendar notice in one click.
- 🫧 **Glass keeps working** while the island is visible to screenshots and screen recording.
- 🎨 **Your own theme**, shared as one line of text.
- 🖥️ **Follows the mouse to another monitor** (optional).

### Earlier, in 1.7

- 🫧 **1.7.1 — Liquid glass**: clear frosted glass that bends what's behind it at the edges, with a thin colour fringe; no grey flash when the island opens.
- 🌸☀️🍂❄️ **Season themes**: animated spring, summer, autumn and winter scenes inside the island.
- 🧠 **Smart island**: opens on what matters now or on your usual tab, stays quiet while you type, saves battery.
- 🎧 **Discord call** as its own little island beside the main one.
- 🖐️ **Dragging** follows the cursor without lag.

### Earlier, in 1.6

- 🛠️ **1.6.1**: FPS in games without signing out, weather without a VPN, Caps Lock / layout no longer fold the island, NVIDIA recording works, a smoothness report.
- 📏 **Island size** from 80 to 130 %, and **lock in place** so it can't be dragged.
- 🙈 **Hide over chosen apps** (a windowed game, a call app) and a switch to **show or hide the island in screenshots** and screen sharing.
- ⌨️ **Caps Lock and keyboard layout** notices on the island.
- 📝 **Notes** keep long pasted texts in full; Shift+Enter for a new line.
- 💬 **Larger chat** so sign-in captchas fit. 🛡️ The **VPN tile** opens your VPN app (Happ, Hiddify, v2rayN, Amnezia…).

### Earlier, in 1.5

- 🪶 **Smoother**: steady 60 fps animations, a drag that follows the mouse, light graphics for weak PCs.
- 🎵 **Music**: a wave that moves with the sound, repeat for any player, ♥ favourites, Yandex Music.
- 🔀 **Several activities at once**: the mouse wheel over the pill switches between a call, the music, a timer…
- ⌨️ **Ctrl+Alt+O** opens the island. 🎨 **Themes**, an online theme gallery and your own photo.
- 🤖 **Codex** on the island and **9 AI assistants** in the chat.
- 🔒 Passwords from password managers stay out of the clipboard history.

### Earlier, in 1.4

- 🚀 **Apps on Home**: your favourite programs in one row at the bottom of the island. Press **+**, type a name, done (Microsoft Store apps too).
- 🎛️ **Control center**: Wi‑Fi, Bluetooth, airplane mode, VPN, battery, lock / sleep / restart / shut down.
- 🛡️ **Zapret menu** (System page): if Flowseal's Zapret is not on the PC, the island downloads it; if it is, pick a strategy (general, ALT, ALT2 …) right in the island and it is installed as the Windows service, with Game Filter, IPSet Filter and the other service.bat settings beside it.
- 🧹 **Clean desktop**: hide the desktop icons with one toggle; the taskbar stays.
- 🎮 **FPS in games**: the pill shows the game's frame rate with CPU / GPU load.
- 👆 **Click outside to close** the open island.

### Earlier, in 1.3

- ✨ **New name and logo — Lagoon.** An lagoon is a ring-shaped island: the mark is that ring, with one warm "live" dot in its lagoon. Minimal, and sharp even at 16 px in the tray.
- 🔄 **Automatic updates**: a notice on the island when a new version is out, one click to update (Settings → Behavior → Updates).
- 📦 **Installer and quick uninstall** (from 1.2.1): per-user setup with Start-menu entry and autostart, and *Settings → Behavior → Uninstall Lagoon*.

### Earlier, in 1.2

- 🌍 **The interface speaks 7 languages**: English, Russian, Ukrainian, Spanish, German, Portuguese and Chinese. It follows your Windows language, and you can switch it in Settings → Behavior. Dates, units and quick reminders ("tomorrow 9:00", "in 20 min", "mañana 9:00", "明天 9:00") work in every language.
- 🎨 **New icon**: a violet squircle with the island, its little eyes and a warm glow.
- 🧰 Tools for making promo videos and screenshots straight from the app (`--snapshot`, `--brand`, `--promo`, `--review`, `--live-demo`).

### Earlier, in 1.1

The full list is in **[CHANGELOG.md](CHANGELOG.md)**. Highlights:

- 🧸 **37 characters** live in the pill *and* in the open menu, and react to what you do. **Click one** and it shows one of **7 emotions**.
- ✏️ **Hand-drawn mode**: characters animate frame by frame (12 fps) with a trembling ink outline.
- 🟠 **Claude** and **Claude Code** characters. Claude Code turns sideways, opens a laptop and types along when you write to the AI.
- 💧 **The island reaches for the cursor** with its whole body, opens with a soft blur and a tiny colour split, and lands with a little spring.
- 🧊 **Frosted glass** with adjustable tint, a see-through lower half and an idle **shimmering glow** (5 palettes).
- 📌 **Docked mode**: the island grows out of the top edge of the screen instead of floating.
- ⌨️ **Command bar** (`Alt+Space` / `Ctrl+Alt+Space`): launch apps, open sites, search, run actions.
- 🗂 **Shelf** for dropped files and **text tools** (fix wrong keyboard layout, change case, transliterate, clean up).
- 🔒 **Security hardening** and fixes: the city and AI chat logins survive a reboot, no more fake "in a Discord call".

---

## Features

<p align="center">
  <img src="docs/screenshots/en/home.png" width="49%" alt="Home">
  <img src="docs/screenshots/en/music.png" width="49%" alt="Music">
</p>
<p align="center">
  <img src="docs/screenshots/en/weather.png" width="49%" alt="Weather">
  <img src="docs/screenshots/en/timer.png" width="49%" alt="Timer">
</p>

**Collapsed**, the island shows the time and weather, and switches to a "live activity" when something happens:

| | |
|---|---|
| 🎵 **Music** | cover art and an equaliser; optionally the current lyric line right in the pill (karaoke) |
| ⏱ **Timer / Pomodoro / stopwatch** | progress ring and countdown |
| ⬇️ **Downloads** | file name and speed, a notice when it's done |
| 📅 **Calendar** | "Call · in 12 min" and a reminder 10 minutes before |
| 🎧 **Discord** | "in a channel" / "speaking" during a call |
| 🌙 **Do not disturb** | how much quiet time is left |
| 🎮 **Game mode** | CPU / GPU / RAM instead of hiding completely in games |
| 🟠🟢 **Mic and camera** | dots like on iPhone while something uses them |
| 💬 **Messages** | Telegram, Discord, Viber… pop up on the island with an unread counter |
| 🤖 **Claude Code** | permission requests with Allow / Deny buttons, "Claude finished" |

**Expanded**, there are 12 pages:

| Page | What it does |
|---|---|
| 🏠 Home | quick actions: region / full screenshot, text from screen (OCR), QR code, colour picker, clean text, screen recording, your own command; mini player and weather |
| 🎵 Music | any player that shows up in the Windows volume flyout (Spotify, browsers, Apple Music, AIMP, Winamp…); seek, per-app volume, synced lyrics from [LRCLIB](https://lrclib.net) |
| ☀️ Weather | type your city and press Enter: wind compass, humidity, pressure, sun arc, UV, rain, hourly forecast ([Open-Meteo](https://open-meteo.com), no key needed) |
| 💬 Chat | “Свой ИИ” (your own API: Base URL + key + model in Settings → AI agents) plus ChatGPT, Claude, Gemini, DeepSeek, Grok, Perplexity, Copilot and Le Chat inside the island; web chats need one sign-in, no API keys |
| ⏱ Timer | timer, Pomodoro (can turn on Do Not Disturb), stopwatch |
| 📋 Clipboard | last 30 copied items (text, images, files), the file shelf and text tools; kept in memory only |
| 📝 Notes | quick notes; Enter saves, Shift+Enter is a new line |
| 📅 Calendar | reminders in plain words (`18:30`, `tomorrow 9:00`, `in 20 min` and the same in every language) and your Google / Outlook calendar via a private ICS link |
| 🖥 System | CPU / GPU / RAM, Discord mic & deafen, Do Not Disturb for 30 min / 1 h / 2 h, who uses mic and camera, battery of devices that report it |
| 📱 Files | files between PC and phone: over Wi-Fi via a QR code page, or through the shared Telegram bot @LagoonFiles_bot — link this computer to your chat once with a code, files from the PC arrive to you personally and files sent to the bot land on this PC |
| 🧩 Widgets | desktop widgets: clock, music, weather, system, photos, notes and more |
| ⚙️ Settings | look, character, home layout, behaviour, actions, Claude Code |

**Also:** a screenshot editor with pen, marker, eraser, OCR, translation and QR; drag a file onto the island to share, zip or convert it;
drag the island anywhere or **flick it up** to hide it; it hides itself in games and fullscreen video; dark and light themes, 10 colours or your own.

<p align="center">
  <img src="docs/screenshots/en/clipboard.png" width="49%" alt="Clipboard">
  <img src="docs/screenshots/en/system.png" width="49%" alt="System">
</p>

---

<a id="install"></a>
## Install (2 minutes, no admin rights)

**Installer (recommended)**

1. Open **[Releases](https://github.com/morstq1/lagoon-island/releases/latest)** and download **`Lagoon-…-setup.exe`**.
2. Run it. It installs just for you (no admin rights), adds Lagoon to the Start menu and can start it with Windows.
3. Windows may show a blue **"Windows protected your PC"** window (SmartScreen). It appears because Lagoon isn't
   signed with a paid code-signing certificate — SmartScreen does this for any new unsigned app, not because it
   found anything wrong. To continue:
   - **Step 1:** click the **More info** link in that window.
   - **Step 2:** click the **Run anyway** button that appears.

   That's it — you only need to do this once. Lagoon is open source: all the code is in this repository, so you
   can read it or build the app yourself instead.

**Portable (no installation)**: download `Lagoon-…-win-x64.zip`, unzip it anywhere and run `Lagoon.exe`.

> You don't need to install .NET: everything is included.

**Requirements**

| What | Why | Where |
|---|---|---|
| Windows 10 (2004+) or 11, 64-bit | — | — |
| Microsoft Edge WebView2 Runtime | the Chat page | already in Windows 11; otherwise [download](https://developer.microsoft.com/microsoft-edge/webview2/) |
| Visual C++ Redistributable 2015–2022 (x64) | screen recording | usually installed; otherwise [download](https://aka.ms/vs/17/release/vc_redist.x64.exe) |

**Update:** run the new setup over the old one. Your settings are kept.

**Uninstall (10 seconds):** **Settings → Behavior → Uninstall Lagoon**, or Windows **Settings → Apps → Installed apps → Lagoon → Uninstall**.
It removes the app, its Start-menu entry, autostart and Claude Code hooks, and asks whether to delete your settings, notes and chat logins too.
The same button works for the portable version: it cleans up and deletes its own folder.

---

## How to use it

| Do this | What happens |
|---|---|
| Hover the island | it opens (or on click — see Settings) |
| Move the mouse away | it folds back |
| **Drag** it | it moves anywhere and remembers the spot |
| **Flick up** | it hides; a thin strip stays at the top |
| Click / pull the strip | it comes back |
| **Click the character** | it shows a random emotion 🙂 |
| Right-click | menu: hide, theme, settings, exit |
| Drop a file on it | file actions |

## Keyboard shortcuts

| Keys | Action |
|---|---|
| `Ctrl` + `Alt` + `I` | show / hide the island |
| `Ctrl` + `Alt` + `S` | screenshot of a region |
| `Ctrl` + `Alt` + `R` | start / stop screen recording |
| `Ctrl` + `Alt` + `T` | dark ↔ light theme |
| `Alt` + `Space` or `Ctrl` + `Alt` + `Space` | command bar (another shortcut or none: Settings → Behavior) |

In the screenshot editor: `Ctrl+Z` undo, `Ctrl+C` copy, `Ctrl+S` save, `Esc` close.

---

## Characters

<p align="center"><img src="docs/screenshots/characters.png" width="80%" alt="The first 15 characters"></p>

Pick one in **Settings → Character**. It lives in the collapsed pill and in the header of the open menu, and it:

- follows the cursor with its eyes and blinks;
- dances to music, thinks while Claude Code works and falls asleep when you're away;
- hops when you press buttons or switch pages, cheers when you switch something on, types along when you type;
- greets you when the menu opens.

**Click it** for one of seven emotions: love, anger, surprise, sadness, dizziness, laughter or cool sunglasses.

<p align="center"><img src="docs/screenshots/emotions.png" width="95%" alt="Seven emotions"></p>

**Claude** is the orange starburst: its rays stretch and pull back in a wave and it never spins.
**Claude Code** is the pixel mascot: when you write in the Chat page it hops onto the chat window, turns sideways, opens a laptop and types; when you stop it closes the lid and turns back.
Their orange under-glow can be turned off in the same settings section.

**Hand-drawn mode**: every character animates on twos with an ink outline that "boils" from frame to frame.

<p align="center"><img src="docs/screenshots/chat-buddy-sketch.png" width="90%" alt="Claude Code typing on a laptop, hand-drawn"></p>

---

## Claude Code on the island

If you use [Claude Code](https://claude.com/claude-code), the island can show its permission requests
("wants to run `dotnet build`") with **Allow / Deny / In terminal** buttons and tell you when Claude has finished.

Turn it on: **Settings → Claude Code → Connect**. The island adds its hooks to `~/.claude/settings.json`
(a backup is kept next to it); **Disconnect** removes only its own entries.
If the island isn't running, Claude Code simply asks in the terminal as usual.

---

## Privacy and security

The island collects nothing and has no telemetry. Network requests happen only for features you can see:

| Feature | Where | What is sent |
|---|---|---|
| Weather | open-meteo.com | your city name / coordinates |
| Lyrics | lrclib.net | track title and artist |
| "Translate" in the screenshot editor | translate.googleapis.com | the recognised text, **only when you click** |
| Chat | the chat site you picked | what you type into the chat |
| Calendar | your ICS link | — |

OCR, QR codes, screen recording and the clipboard work **locally**. Settings and notes are in `%APPDATA%\Lagoon`,
chat logins in `%LOCALAPPDATA%\Lagoon\WebView2`, the error log in `%LOCALAPPDATA%\Lagoon\log.txt`.
Nothing personal is shipped in the release: a fresh install starts with no city, no accounts and default settings.

Security measures are described in **[SECURITY.md](SECURITY.md)**: a secret-protected local bridge for Claude Code, links limited to http/https,
and a chat that can't launch programs. Found a problem? Please report it as described there.

---

## FAQ

**Is it free?** Yes, completely: no subscription, no ads, MIT license.

**Is it safe / virus-free?** Yes. All the code is open in this repository, so you can read it or build it yourself. Lagoon installs without admin rights.

**Is there a Linux or macOS version?** No, Windows 10 and 11 only: the app is built with WPF, a Windows technology.

**How much memory does it use?** Usually 250–400 MB, about a couple of browser tabs. On a weak PC turn on *Settings → Behavior → Light graphics* (no glass or glow; it turns on by itself on weak PCs).

**Does it need the internet?** Only for the weather, song lyrics and their translation, AI chats, updates and the theme gallery. Everything else works offline.

**How do I uninstall it?** *Settings → Behavior → Uninstall Lagoon*, or *Windows Settings → Apps*.

**The blue "Windows protected your PC" window.** That's SmartScreen: the app isn't signed with a paid
code-signing certificate, so Windows plays safe with a new unsigned program. Step 1: click *More info*.
Step 2: click *Run anyway*. Lagoon is open source — the code is right here in this repository.

**The island disappears in games.** That's on purpose ("Hide in games and full screen"). Turn on "In games, show FPS and load instead of hiding", and use "Hide the island over these apps" for windowed games.
Nothing can be drawn over *exclusive* fullscreen games; switch the game to borderless windowed.

**The island is missing from my screenshots.** By default it stays out of screenshots, recordings and screen sharing. Turn off *Settings → Behavior → Hide the island in screenshots and screen sharing*; the glass then turns solid, otherwise the island would photograph itself.

**My headset battery isn't shown.** Some headsets (for example Logitech G435) don't report battery to the PC at all — not even to the vendor's own app.

**I can't sign in to Gemini / Claude with Google.** Google sometimes blocks sign-in inside embedded windows. Sign in with email, or press ↗ to open the chat in your normal browser.

**Messenger notifications don't appear.** The messenger must show Windows notifications, and Windows must allow notification access.

**A shortcut doesn't work.** Another program already uses it; the reason is written to `%LOCALAPPDATA%\Lagoon\log.txt`.

---

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/morstq1/lagoon-island.git
cd lagoon
dotnet run -c Release
```

A self-contained build to share (users don't need .NET):

```bash
dotnet publish -c Release -r win-x64 --self-contained true -o publish/Lagoon
```

The screenshots in this README are made by the app itself from demo data (no real accounts or locations):

```bash
Lagoon.exe --snapshot docs/screenshots
```

### Code signing

The GitHub Actions build signs `Lagoon.exe`, `Lagoon.dll` and the installer with Authenticode when the
repository has a code-signing certificate in its secrets; without them it builds unsigned, as before. To turn it on,
in **Settings → Secrets and variables → Actions** add:

| Secret | What it is |
|---|---|
| `SIGN_CERT_PFX` | the certificate with its private key, a `.pfx` file as base64: `[Convert]::ToBase64String([IO.File]::ReadAllBytes("cert.pfx"))` in PowerShell |
| `SIGN_CERT_PASSWORD` | the `.pfx` file's password |
| `SIGN_TIMESTAMP_URL` | optional: your certificate authority's RFC 3161 timestamp server (default `http://timestamp.digicert.com`) |

The certificate is written to the runner's temp folder only for the signing steps and deleted afterwards; it is never
uploaded with the artifacts. Check a build with `signtool verify /pa /v Lagoon.exe` or in the file's
Properties → Digital Signatures. A certificate kept in a cloud HSM (Azure Trusted Signing and the like) needs that
service's own signing step instead of `signtool /f`.

### Project layout

```
App.xaml               styles and shared resources (dark / light theme)
MainWindow.xaml        the island: compact view, notifications, all pages
MainWindow.*.cs        logic in parts: Media, Weather, Actions, Chat, Live, Tools, Liquid, Glass,
                       Command, TextShelf, Buddy, Settings, Claude, Demo
Views/                 characters, screenshot editor, region picker / colour picker, chromatic effect
Services/              music, weather, lyrics, capture and OCR, recording, calendar, notifications,
                       clipboard, system load, Do Not Disturb, Claude Code hooks and bridge, safe link opening
Assets/                icon and the Claude Code bridge script
```

Every push is built by GitHub Actions; the ready zip is under **Actions → artifacts**.


## Работает с Axel Keys
Lagoon работает с [Axel Keys](https://axelsadovv.github.io/axelkeys/) — бесплатным умным вводом для Windows от Axel: она исправляет опечатки, раскладку и пробелы, а остров коротко показывает исправление. Сам текст остров не получает. Автор: Axel.
- Скачать Axel Keys: https://github.com/axelsadovv/Axel-Keys/releases/latest/download/AxelKeysSetup.exe
- Сайт: https://axelsadovv.github.io/axelkeys/
- Telegram: https://t.me/AxelTech9
- TikTok: https://www.tiktok.com/@axelsadov

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

- **Authors, committers and reviewers:** [morstq](https://github.com/morstq1)
- **Approvers:** [morstq](https://github.com/morstq1)
- **What is signed:** only the artifacts built automatically in GitHub Actions from this repository's tags (the installer and the portable zip). Binaries built locally are never signed.
- **Privacy policy:** [PRIVACY.md](PRIVACY.md)

---

<div align="center">

Made with love for the little things · [MIT License](LICENSE)

</div>
