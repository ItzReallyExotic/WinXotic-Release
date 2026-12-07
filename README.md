<p align="center">
  <img src="docs/winxotic-banner.jpg" width="1280" alt="WinXotic crown and wordmark in electric aqua. Your handheld. Your rules.">
</p>
<p align="center"><em>From the first trailer to the first frame, make your handheld feel like yours.</em></p>

# WinXotic 3 — A console-style home for your Windows handheld

**Open your library, pick a game, and get straight into it.** WinXotic brings your Steam games, Windows executables, and emulator titles together in a fullscreen library built for handheld play. Browse rounded game covers, jump to your favorites or recent games, and let the selected game’s trailer take over the background when you pause.

**[Public Windows x64 releases](https://github.com/ItzReallyExotic/WinXotic-Release/releases/latest)** · [Exotic Remote setup](EXOTIC-REMOTE.md)

## What you get

- **Exotic Remote.** Reuse an installed Moonlight profile, discover or remember PCs, browse the authenticated Sunshine app catalog, and start a stream from WinXotic. Includes input settings, private VPN addresses, editable 1080p presets, temporary internal-panel refresh matching, and post-session recommendations from Moonlight measurements.
- **Cosmic Live and Cosmic Depth.** Animated ribbons and particles, dimensional typography, adjustable transparency, built-in and custom appearance presets, and JSON theme transfer.
- **Fullscreen browsing.** Standalone covers retain their full artwork and can stay a fixed size. The scrollable game information panel docks to the action bar, with trailer playback behind the tiles.
- **Controller Back behavior.** Nested screens return to their parent, Library Tools returns to fullscreen browsing, and the HUD tracks the previous page.
- **Overlay utilities.** In-screen display resolution and brightness, battery and charge limits, controller configuration, AMD features, CPU Boost, Fans + Power, Extra, and Lossless Scaling.

- **A cinematic game library.** Full-screen artwork and trailers, a scrollable carousel with hidden scrollbars, and larger controls with color-coded Cosmic borders. Choose the WinXotic look or its TrailerLovers-inspired theme.
- **One library for Steam, PC games, and ROMs.** Organize games into collections, filter by platform or installation status, and keep cached artwork and trailers even after uninstalling a game.
- **Easier emulation setup.** Pick your ROM folder and emulator executable. WinXotic scans subfolders, detects supported emulators, groups numbered discs, and skips exact duplicates.
- **Media that fills itself in.** WinXotic looks up artwork, game info, and available trailers. It can set up FFmpeg automatically when a supported trailer needs it.
- **Handheld controls within reach.** On supported hardware, the Performance HUD brings together power profiles, TDP, fan controls, display settings, and supported AMD features like AFMF and RSR.

**Verified on the ROG Ally X.** This release is for **Windows x64**. Legion Go and Steam Deck owners running Windows can try the library, with hardware controls varying by device and driver. SteamOS is outside this release.

## Quick start

1. Download and run **WinXotic-v3.0.1-Setup-x64.exe**. For portable use, download and extract the Windows x64 ZIP into a permanent folder.
2. Open **WinXotic** from the Start menu, or run **WinXotic.exe** in the extracted portable folder. The Windows x64 runtime is included.
3. Open **Home & Game Library → Open fullscreen library**. Choose **Add game** for a Windows executable, **Add ROM** for a ROM and emulator, or **Library tools → Bulk import** for multiple games.
4. Select a game to see its artwork. If a trailer is cached, it can start after you pause on the game. Choose **Play** to launch, or **Game details** for its information and media controls.

If the HUD is hidden, click the **WinXotic crown** in the Windows notification area or press **Ctrl+Shift+F12** with the default shortcut.

**[Follow the step-by-step walkthrough](docs/guide/README.md)** for setup, importing, trailers, controller navigation, the Performance HUD, startup, and troubleshooting.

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

## Release history

<details>
<summary>v3.0.1 release notes</summary>

This Windows x64 update focuses on the Home game shelf, controller navigation, and ROM importing. Exotic Remote, Cosmic appearance settings, and the Performance HUD from v3.0.0 remain available.

### Home & Game Library

- **Recently played** uses a full-width, three-column cover shelf below the existing Home controls. More rows load as you scroll, with the scrollbar hidden.
- Games are ordered by actual WinXotic launches and installed Steam play history. Browsing or importing does not count as playing. Standalone executables and ROMs appear after being launched through WinXotic.
- Clicking a cover or name starts the saved launch action. Games with multiple actions can still prompt for a choice. Steam entries outside the library launch through Steam.
- The shelf uses cached cover art and looks up available matches when automatic metadata is enabled. Right-click a library entry to choose or import a cover.
- Down stays inside the shelf, loading more games when needed. The last row retains focus instead of jumping to the sidebar. Holding Down on the controller repeats the move.

### Fullscreen library and ROMs

- Mouse-wheel and focus scrolling ease into place in the fullscreen carousel and grid. Reduced Motion keeps position changes immediate.
- **Add ROM** is available on Home, beside **Add game** in the fullscreen library, and under Bulk Import.
- Single-ROM import requires a ROM file and emulator executable. WinXotic supplies defaults and uses a supported emulator profile when available. Folder scanning and advanced emulator profiles remain available.

### Installation and verification

Run the **Windows x64 Setup** wizard to install or upgrade WinXotic. A portable ZIP, corresponding source archive, and SHA-256 checksums are included. The app and installer report version 3.0.1.

The release checks exercised horizontal and grid scrolling, two-path ROM import with an unrecognized emulator, non-Steam cover rendering and one-click launching, and repeated Down input through multiple rows. Physical controller input and individual emulator compatibility still require hardware or game-specific testing.

See [v3.0.0](https://github.com/ItzReallyExotic/WinXotic-Release/releases/tag/v3.0.0) for Exotic Remote, Cosmic customization, the fullscreen library and media system, and the original live streaming measurements.


</details>

<details>
<summary>v3.0.0 release notes</summary>

WinXotic 3 adds **Exotic Remote**, a controller-friendly way to start a PC stream from the handheld HUD. It also brings together the Cosmic appearance, fullscreen library, media, and navigation improvements made since the v2 releases.

### Exotic Remote

- **Connected PCs and pairing.** Detect installed or configured Moonlight clients, import remembered hosts without copying pairing keys, discover compatible PCs on the local network, or enter a hostname, LAN address, or private VPN address. New pairing still requires Sunshine authorization.
- **Remote games and desktop.** Browse the applications published by an authorized Sunshine host, start the selected application, and disconnect while leaving the remote app running. WinXotic keeps the catalog and selection.
- **Live HUD backdrop.** Start with live HUD preview to see the ongoing stream behind the catalog entries. The video, text, and selection highlight are rendered together. The preview fits the source aspect ratio and omits the Moonlight statistics overlay. Use regular streaming to play with Moonlight input.
- **Editable quality presets.** Battery, Balanced, Performance, Maximum Quality, and Remote Internet all start at 1080p with requests spanning 60–120 FPS and 15–70 Mbps. Codec and hardware-decoder requests, frame pacing, presentation, stereo or surround, controller, mouse, and touchscreen settings are available. Settings persist locally.
- **Diagnostics and display.** Evaluate actual backend FPS, latency, decode time, and drops after a session when Moonlight reports them. Optional internal-panel refresh matching uses a supported Windows mode and restores the previous mode when the stream exits. Measured stats are distinct from requested quality.
- **Setup.** Reuse existing installations or explicitly approve supported upstream packages. Moonlight renders and handles input, while Sunshine serves the stream. This release does not include a host companion, Wake-on-LAN, remote power management, virtual display management, or automatic TDP switching.

### Fullscreen library and media

- Browse Steam games, Windows executables, and emulated titles in the controller-friendly library. Use search, filters, Favorites, Recent Games, Collections, and Game Details.
- Keep full-height cover artwork in standalone tiles with optional resizing. The compact metadata and action area is anchored at the bottom and includes game details and trailer controls.
- Use individual and bulk imports, supported emulator detection and profiles, custom launch actions, and local media imports. Artwork, metadata, and available trailers can be retrieved and cached in the background. Trailer controls include autoplay, looping, volume, and fallback artwork.
- Controller Back returns to the preceding screen, including from nested tools and details. In-screen navigation keeps supported flows within the HUD or fullscreen interface.

### Cosmic appearance and handheld controls

- **Cosmic Live** renders animated particles and ribbons. Appearance settings include colors, motion, transparency, reduced motion, and built-in or custom presets with JSON import and export.
- **Cosmic Depth** gives headings, tiles, and controls a consistent dimensional style. WinXotic now displays its own build version in the app.
- **Performance HUD** retains supported display resolution and refresh rate, brightness and color, battery and charge limit, controller controls, Fans + Power, CPU Boost, Extra, low-wattage TDP, AFMF, RSR, RIS, and Lossless Scaling. Supported options depend on the device and driver.

### Installation and verification

Run the Windows x64 setup wizard for a Start menu shortcut and an entry in Windows Installed Apps. A portable ZIP is available as well. The download includes the .NET runtime and the AMD bridge. To start quietly at Windows sign-in, enable background startup in WinXotic. Open the HUD through its tray icon or the default Ctrl+Shift+F12 shortcut.

Verified on a ROG Ally X with an existing paired Sunshine PC. The authenticated catalog returned Desktop and Steam Big Picture. A real Desktop stream used HEVC Main and D3D11 hardware decoding. A 120 FPS, 45 Mbps request on a mostly idle source and 60 Hz client panel produced 32.14 rendered FPS, 4 ms average RTT, 2.05 ms average decode latency, and 0.00% network frame drops. The final build was also visually checked for live backdrop rendering, catalog selection, and disconnect. These results do not establish 120 FPS gameplay, an 8 W operating point, host encoder choice, or physical controller and audio sync performance.

WinXotic incorporates G-Helper and is distributed under GPL-3.0. The corresponding source archive is provided with the public release. Moonlight and Sunshine are separate projects.

</details>

**WinXotic by [ItzReallyExotic](https://github.com/ItzReallyExotic), with development assistance from OpenAI Codex.**

[Support WinXotic](SUPPORT.md) · [License](LICENSE) · [WinXotic media documentation](docs/phase-4.1-media.md)
