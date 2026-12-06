<p align="center">
  <img src="src/FortniteHelper/Assets/AppIcon.png" width="96" alt="LootLog">
</p>

<h1 align="center">LootLog</h1>

<p align="center">
  <b>Track every Fortnite Sprite, see what drops next, and get a clean custom crosshair that shows up only in a match.</b><br>
  Free · Tiny in the background · Collects nothing · Open source
</p>

<p align="center">
  <a href="https://github.com/moyutry/LootLog/releases/latest/download/LootLog-win-Setup.exe"><img src="https://img.shields.io/badge/Download_for_Windows-LootLog--win--Setup.exe-3DFF7A?style=for-the-badge&logo=windows&logoColor=black&labelColor=3DFF7A&color=1d1f4a" alt="Download for Windows"></a>
</p>

<p align="center">
  <a href="https://github.com/moyutry/LootLog/releases/latest"><img src="https://img.shields.io/github/v/release/moyutry/LootLog?label=version&color=2CE6FF" alt="Latest version"></a>
  <a href="https://github.com/moyutry/LootLog/releases"><img src="https://img.shields.io/github/downloads/moyutry/LootLog/total?color=32D74B" alt="Downloads"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-blue" alt="GPL-3.0"></a>
  <img src="https://img.shields.io/badge/data_collected-none-32D74B" alt="No data collected">
</p>

<p align="center">
  <img src="marketing/screenshots/sprites.png" alt="LootLog: the Sprite tracker with every Sprite of Infinite Season 1, marked as collected or mastered">
</p>

## Sprites

- ✨ **This season's Sprites, with pictures.** Just what matters now: the new Sprites (Nox, Specks, Stitchup, Fixem, Burdie, Maddival, Durrry, Cammo, Dirk and Fin), the ones that came back from the vault, and the ones coming back later. Every variant (Gold, Gummy, Galaxy, Gem, Holofoil, Infinite...) included.
- 👆 **One click to mark.** Click once = you have it. Click again = mastered 👑. Right-click to mark all variants at once.
- 📅 **What's in the game now, and what's next.** The release calendar in your time zone with a countdown, what's coming back and when, and what's leaving. Unrevealed Sprites show as "?" until their day.
- 🏆 **Mastery track.** How many you've collected and mastered this season, and which reward your next mastered Sprite earns.
- 🔔 **Drop alerts.** A small Windows notification when new Sprites come into the game.
- 🔄 **Always up to date.** When Epic adds Sprites, LootLog downloads the new list and pictures by itself. No app update needed.

Fortnite doesn't share your Sprite collection with other programs, so you mark what you have yourself. One click each, and never a wrong guess.

<p align="center">
  <img src="marketing/screenshots/calendar.png" alt="LootLog: the Sprite release calendar with countdowns">
</p>

## Crosshair

<p align="center">
  <img src="marketing/screenshots/app.png" alt="LootLog: crosshair editor with live preview, presets and profiles">
</p>

- 🎯 **Shows only in a match.** The crosshair appears when you can shoot: on the warm-up island and after you jump. It hides in the lobby, on the Battle Bus, after the match, and when you alt-tab. You can also pick *In Fortnite*, *Always* or *Off*.
- 🎨 **Make it yours.** Colour, outline, centre dot, inner and outer lines, gap, T-style and circle, with a live preview on Fortnite-like backgrounds. Save as many profiles as you like.
- 📋 **Valorant codes.** Paste any Valorant crosshair code to import it, or copy yours as a code.
- 🪶 **Light.** With Fortnite closed, LootLog does nothing at all. It doesn't poll: Windows tells it when Fortnite comes to the front.
- 🔄 **Updates itself**, only when Fortnite is closed.

## Install (30 seconds)

1. **[Download LootLog-win-Setup.exe](https://github.com/moyutry/LootLog/releases/latest/download/LootLog-win-Setup.exe)** and run it. No admin rights needed.
2. Windows may show *"Windows protected your PC"*. Click **More info → Run anyway**. ([Why?](#why-does-windows-warn-me))
3. Mark the Sprites you have and pick a crosshair. Done. The crosshair shows up in your next match.

Use **Windowed Fullscreen** in Fortnite (Settings → Display → Window Mode); exclusive Fullscreen hides every overlay.
To remove LootLog: **Windows Settings → Apps → LootLog → Uninstall**.

## 🔒 Safe and private

You don't have to trust me. Everything below can be checked in this repository.

| | |
|---|---|
| **Never touches Fortnite** | It doesn't read or change the game's memory, doesn't inject anything, and never opens the game process. The crosshair is a separate click-through window on top, like the Discord or Steam overlay. |
| **How it knows you're in a match** | It reads the few new lines Fortnite writes to its own log file (`FortniteGame.log`), and only while Fortnite is open ([code](src/FortniteHelper/Services/GameMonitor.cs)). |
| **Collects nothing** | No account, no analytics, no ads. Your crosshairs and Sprite collection are saved on your PC (`%APPDATA%\FortniteHelper`). |
| **Only talks to GitHub** | `github.com`, to check for app updates and for new Sprites (the list and pictures in this repository's [`data`](data) folder) ([code](src/FortniteHelper/Services/UpdateService.cs), [code](src/FortniteHelper/Services/SpriteService.cs)). Nothing is uploaded. |
| **No screen reading, no keylogging** | It never looks at your screen. Keys are listened to only if you set an on/off key or "hide while aiming", and even then only that key matters. Nothing is saved or sent ([code](src/FortniteHelper/Services/RawInputService.cs)). |
| **100% open source** | Every line is here under [GPL-3.0](LICENSE). |

**Check the download yourself:** scan it on [VirusTotal](https://www.virustotal.com/gui/home/upload), or compare its SHA-256 (`Get-FileHash LootLog-win-Setup.exe` in PowerShell) with the [release notes](https://github.com/moyutry/LootLog/releases/latest).

### Why does Windows warn me?

Windows SmartScreen warns about every new app that isn't signed with a paid certificate, even a safe one. LootLog isn't signed yet. The warning goes away as more people download it.

## FAQ

**The crosshair doesn't show in the game?** Set **Fortnite → Settings → Display → Window Mode → Windowed Fullscreen**. Also check the mode: *In a match* waits until you're off the bus.

**Can my stream viewers see it?** Yes, if you want: turn off **Hide from recordings**.

**Is it allowed?** LootLog only draws a window on top of the screen, like the Discord or Steam overlays. It doesn't touch the game. Use it at your own discretion, especially in competitive tournaments with their own rules.

**Can't LootLog see which Sprites I have?** No. Fortnite keeps that on Epic's servers and doesn't write it anywhere a program can read. Rather than guess (and get it wrong), LootLog lets you mark them with one click. It does know by itself what's in the game and what's coming, from the release calendar.

**Where does the Sprite info come from?** The list, perks and release calendar are collected from [spritetrading.com](https://spritetrading.com/index) by [`tools/update_sprites.py`](tools/update_sprites.py). Sprite art © Epic Games.

**Is this from Epic?** No. LootLog is a fan-made tool and is not affiliated with or endorsed by Epic Games. Fortnite and its Sprites are trademarks of Epic Games, Inc.

---

<details>
<summary><b>For developers</b></summary>

C# / WPF on .NET 10. The installer and updates use [Velopack](https://velopack.io).

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1             # build, pack the installer, install here
powershell -ExecutionPolicy Bypass -File install.ps1 -NoInstall  # build + pack only (dist\releases)
powershell -ExecutionPolicy Bypass -File install.ps1 -Publish    # ...and upload to GitHub Releases (feeds auto-update)
dotnet test tests/FortniteHelper.Tests
python tools/update_sprites.py                                    # refresh data/ (Sprites, pictures, calendar)
```

```
src/FortniteHelper.Core   Log parser + match phase tracker, crosshair profiles, Valorant codes, Sprite catalog + calendar logic
src/FortniteHelper        The app (WPF): Sprite tracker, crosshair overlay, game monitor (window events), editor, tray, updates
data/                     sprites.json + img/*.png (bundled in the app; the app also fetches newer ones from main)
data/sprite-notes.json    Hand-written perk/ability text, season names, name fixes
tools/update_sprites.py   Rebuilds data/ from spritetrading.com (needs Pillow)
tests/                    xUnit tests
```

**New Sprites out?** Run `python tools/update_sprites.py`, review `data/sprite-notes.json` (new Sprites get an `"auto": true` entry), and push `data/` to `main`. Every installed copy picks it up within 6 hours, no release needed.

`LootLog.exe --snap <folder>` renders the window to PNGs without overlays or input hooks (set `LOOTLOG_DATA_DIR` to use a test data folder).

</details>

## License

[GPL-3.0](LICENSE). Built with [Velopack](https://velopack.io) (MIT) and the [Anton](https://fonts.google.com/specimen/Anton) font (OFL).
