<p align="center">
  <img src="docs/winxotic-banner.jpg" width="1280" alt="WinXotic crown and wordmark in electric aqua. Your handheld. Your rules.">
</p>
<p align="center"><em>From the first trailer to the first frame, make your handheld feel like yours.</em></p>

# WinXotic v2.0.0 — A console-style home for your Windows handheld

**Open your library, pick a game, and get straight into it.** WinXotic brings your Steam games, Windows executables, and emulator titles together in a fullscreen library built for handheld play. Browse rounded game covers, jump to your favorites or recent games, and let the selected game’s trailer take over the background when you pause.

**[Download WinXotic v2.0.0 for Windows x64](https://github.com/ItzReallyExotic/WinXotic-Release/releases/download/v2.0.0/WinXotic-v2.0.0-windows-x64.zip)** · [Release notes](https://github.com/ItzReallyExotic/WinXotic-Release/releases/tag/v2.0.0)

## Lightweight on the Ally X

**About 108 MiB of RAM and 0.06% of total CPU capacity at idle.** That’s what the v2.0.0 WinXotic process used in a 10-second sample on a ROG Ally X after startup, with the HUD hidden. The **60.7 MB download** includes the Windows x64 runtime and AMD bridge. Background trailer playback and media downloads use additional resources while active.

WinXotic runs from the extracted folder, can start quietly in the tray, and stops trailer playback when you leave the library. Open the HUD when you want it and get a fullscreen game library, assisted ROM setup, cached trailers, and supported power, display, and AMD controls in one app.

| Tool | What it offers |
| --- | --- |
| **WinXotic** | A tray-based HUD, cinematic Steam and ROM library, and supported hardware controls together. |
| **Winhanced** | A broader handheld suite with storefront integration, an overlay, and a background service that supports features like sleep, wake, and game tracking. [Winhanced FAQ](https://winhanced.com/faq) |
| **Handheld Companion** | A game library and quick controls, with extensive per-game profiles, controller mapping, and virtual controller options. [Handheld Companion](https://handheldcompanion.net/) |
| **Playnite** | A game library manager with controller-friendly fullscreen browsing, emulator imports, and a theme and extension ecosystem. [Playnite](https://playnite.org/) |
| **Armoury Crate SE** | ASUS’s Ally-specific library, Command Center, controller modes, and Aura lighting. [ASUS ROG support](https://rog.asus.com/us/support/faq/1050220/) |
| **Legion Space** | Lenovo’s Legion Go companion with device-specific controller and performance quick settings. [Lenovo support](https://support.lenovo.com/gh/en/solutions/ht515677-introduction-to-legion-go-8apu1) |

The table compares features. Only WinXotic was measured in the idle sample above.

## Quick start

1. Download the **Windows x64 ZIP** above. In File Explorer, open **Downloads**, right-click the ZIP, and choose **Extract All**. Pick a permanent folder, such as **Documents → WinXotic**.
2. Open the extracted folder and double-click **WinXotic.exe**. Keep the files beside it. The Windows x64 runtime is included.
3. Open **Home & Game Library → Open fullscreen library**. Choose **Add game** for one Windows game, or open **Library tools → Bulk import** for Steam and ROMs.
4. Select a game to see its artwork. If a trailer is cached, it can start after you pause on the game. Choose **Play** to launch, or **Game details** for its information and media controls.

If the HUD is hidden, click the **WinXotic crown** in the Windows notification area or press **Ctrl+Shift+F12** with the default shortcut.

**[Follow the step-by-step walkthrough](docs/guide/README.md)** for setup, importing, trailers, controller navigation, the Performance HUD, startup, and troubleshooting.

## What you get

- **A cinematic game library.** Full-screen artwork and trailers, a scrollable carousel with hidden scrollbars, and larger controls with color-coded Cosmic borders. Choose the WinXotic look or its TrailerLovers-inspired theme.
- **One library for Steam, PC games, and ROMs.** Organize games into collections, filter by platform or installation status, and keep cached artwork and trailers even after uninstalling a game.
- **Easier emulation setup.** Pick your ROM folder and emulator executable. WinXotic scans subfolders, detects supported emulators, groups numbered discs, and skips exact duplicates.
- **Media that fills itself in.** WinXotic looks up artwork, game info, and available trailers. It can set up FFmpeg automatically when a supported trailer needs it.
- **Handheld controls within reach.** On supported hardware, the Performance HUD brings together power profiles, TDP, fan controls, display settings, and supported AMD features like AFMF and RSR.

**Verified on the ROG Ally X.** This release is for **Windows x64**. Legion Go and Steam Deck owners running Windows can try the library, with hardware controls varying by device and driver. SteamOS is outside this release.

**WinXotic by [ItzReallyExotic](https://github.com/ItzReallyExotic), with development assistance from OpenAI Codex.**

[Support WinXotic](SUPPORT.md) · [License](LICENSE) · [WinXotic media documentation](docs/phase-4.1-media.md)
