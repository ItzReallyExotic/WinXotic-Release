<p align="center">
  <img src="docs/winxotic-banner.jpg" width="1280" alt="WinXotic crown and wordmark in electric aqua. Your handheld. Your rules.">
</p>
<p align="center"><em>From the first trailer to the first frame, make your handheld feel like yours.</em></p>

# WinXotic 3 — A console-style home for your Windows handheld

**Open your library, pick a game, and get straight into it.** WinXotic brings your Steam games, Windows executables, and emulator titles together in a fullscreen library built for handheld play. Browse rounded game covers, jump to your favorites or recent games, and let the selected game’s trailer take over the background when you pause.

**[Public Windows x64 releases](https://github.com/ItzReallyExotic/WinXotic-Release/releases/latest)** · [Exotic Remote setup](EXOTIC-REMOTE.md)

## Newest preview · v3.1.1-dev.12

[Download the setup wizard, portable ZIP and corresponding source](https://github.com/ItzReallyExotic/WinXotic-Release/releases/tag/v3.1.1-dev.12).

This unsigned Windows x64 preview keeps the HUD hidden at sign-in, fixes library image disposal and resize handling, and adds local Diagnostics under Settings. It preserves existing library data and adds fallback for invalid saved emulator formats.

<!-- winxotic-dev11-start -->
## Previous preview · v3.1.1-dev.11

[Download the Windows x64 setup wizard, portable ZIP, and corresponding source](https://github.com/ItzReallyExotic/WinXotic-Release/releases/tag/v3.1.1-dev.11) · [Stable releases](https://github.com/ItzReallyExotic/WinXotic-Release/releases/latest)

Open **Add ROM** from Home or the fullscreen library, choose a file or folder and an emulator executable, then confirm. When you choose RetroArch, use the searchable dropdown to select an installed core. WinXotic keeps ROMs and companion files in their original locations.

This unsigned preview expands profiles for Xbox, Xbox 360, Switch, Nintendo 3DS, Wii U, PS3 and other supported systems. It also adds KytyPS5 import and launch configuration. Emulator gameplay remains a separate check. See the release notes for details and verification.
<!-- winxotic-dev11-end -->

<!-- winxotic-dev9-start -->
## Previous preview · v3.1.1-dev.9

**WinXotic is a Windows x64 handheld companion** with a fullscreen game library, a left-docked Command Center, and device-specific controls for supported ASUS hardware. This unsigned preview focuses on reliable media jobs, ROM launching, and power coordination.

[Download the setup wizard, portable ZIP, and corresponding source](https://github.com/ItzReallyExotic/WinXotic-Release/releases/tag/v3.1.1-dev.9) · [Stable releases](https://github.com/ItzReallyExotic/WinXotic-Release/releases/latest)

### Quick start

1. Download **WinXotic-v3.1.1-dev.9-Setup-x64.exe** for the installation wizard. For portable use, extract the full x64 ZIP to a folder and launch `WinXotic.exe`.
2. Open the WinXotic HUD and select **Home & Game Library**. Use **Add ROM** to select a ROM or folder and emulator executable, then confirm the import. Canceling keeps completed batches, and importing the folder again skips previously imported games.
3. Open **Performance** for supported power, display, GPU, controller, and battery controls. Enable startup in WinXotic if you want it to run in the background when you sign in.

### Changes in dev.9

- **Media downloads:** Home and the fullscreen library share one queue. Canceling a job no longer drops unrelated artwork or trailer jobs. Cached trailer file checks run in the background.
- **Dynamic TDP:** The sampling timer no longer overlaps its own callbacks. Dynamic adjustments pause during managed streaming and screen-off download profiles.
- **ROM launch setup:** WinXotic stops before saving an entry if its configured emulator working directory is unavailable.

### Verification

Windows tests covered both ROM import flows, cancellation and recovery, a simulated emulator launch, and an isolated fullscreen library with 10,000 entries. In a separate 10,000-file fixture scan, the build committed 9,000 new entries in **3.64 seconds**. That measurement used small test files on local storage.

Production emulators, live trailers and streams, and physical power, display, and controller behavior still need device testing. WinXotic builds on G-Helper and is distributed under GPLv3. This preview includes corresponding source, upstream notices, and SHA-256 checksums.
<!-- winxotic-dev9-end -->

## WinXotic 3.1.0 at a glance

| Area | What you can do |
| --- | --- |
| **Performance HUD** | Access supported ASUS power profiles, CPU and platform power limits, CPU Boost, Fans + Power, fan curves, charge limits, brightness and resolution controls. Use contextual performance categories without switching out of your current game for ordinary adjustments. |
| **Battery Intelligence** | Check battery percentage and AC state, energy and design capacity when reported, charge and system draw, health, runtime and time-to-charge-limit estimates. Compare recent system draw with the budget for a target playtime. A target estimate does not change your TDP. |
| **AMD and Lossless Scaling** | Access supported AFMF, RSR, RIS, frame limits and refresh controls. The Lossless Scaling toggle reads the actual saved shortcut on demand or uses an explicit override. Lossless Scaling is a separate application. |
| **ROG controls** | Configure supported Ally controller modes, mappings, rear paddles, lighting and desktop mouse mode. Steam Input is not required. Supported options depend on hardware, drivers and firmware. |
| **Game library** | Browse fullscreen covers with controller navigation, recent games, favorites, collections, search, filters and game details. The Home shelf launches recent supported games and shows cached media. A tracked game can return to the library when it exits. |
| **Emulation** | Import ROMs, scan folders recursively, detect supported emulators, group numbered discs, and retain custom launch actions. Typical single-ROM setup needs the ROM and the emulator executable. |
| **Artwork and trailers** | Fetch supported artwork, logos, metadata and trailers; use local images and videos; configure autoplay, looping, volume and background dimming. FFmpeg, FFprobe and optional download tools are provisioned separately where supported. |
| **Cosmic appearance** | Customize animated backgrounds, dimensional typography, accent colors, transparency and motion. Community themes support search, categories, featured and recent views, compatibility and revisions, with validation before applying theme settings. |
| **Exotic Remote** | Reuse an authorized Moonlight and Sunshine configuration, remember PCs, browse exposed apps, launch streams, use supported LAN Wake-on-LAN, and choose editable quality presets. Supported sessions can show a live preview and backend measurements and temporarily match client refresh. |
| **Exotic PlayStation** | Use verified official Chiaki-ng provisioning, existing registered consoles, profile editing, reconnect, temporary power settings and optional console library entries. Registration, PSN and actions unavailable through the supported Windows backend remain upstream. |
| **Exotic Sync** | Map an individual game save through an existing authorized Syncthing folder. Use pre/post-game sync, local snapshots, content hashes and conflict preservation. Post-game sync waits for the mapped file to settle. |
| **Updates and startup** | Check official releases, choose a channel, stage downloads with progress and GitHub SHA-256 verification, or skip a version. Use the Windows wizard or portable package. When configured for Windows sign-in, WinXotic can start in the background with the HUD hidden. |

### Configure the Lossless Scaling toggle

1. In Lossless Scaling, set your **Scale Hotkey** and save it.
2. In WinXotic, use **Performance → Scaling → Lossless Scaling**. It rereads the saved shortcut each time you press it.
3. To use a manual binding instead, go to **Settings → Lossless Scaling shortcut**, enter a combination such as **Ctrl+Alt+F9**, and select **Save shortcut override**. Select **Follow Lossless Scaling** to return to automatic mode.

Automatic mode reads the Lossless Scaling settings file without editing it. The legacy Alt+S is used only when that file is absent. If the file exists and its shortcut cannot be read, WinXotic asks for a matching manual override. Lossless Scaling must be running and able to receive the shortcut.

### Reliability and verification

3.1.0 includes atomic settings fallback writes, backup-first recovery, session-owned stream cleanup, Cosmic Live settings that honor reduced-motion previews, and shared background download deferral. Game saves, console registration, profiles, and library data remain local. The release assets contain no author device information.

The Windows x64 installer uses the existing Inno Setup wizard with optional Chiaki-ng provisioning. The Windows x64 runtime is included in the setup and portable packages. The installer is unsigned. Use the explicitly named corresponding source archive for the source that built these assets.

Trusted unattended updates and rollback, full Adaptive TDP and per-game battery history, native PlayStation session actions and telemetry, automatic save discovery, and signed virtual displays remain incomplete. Actual performance and control availability vary by hardware. See the feature matrix and performance report for testing scope.
## Quick start

1. Download and run **WinXotic-v3.1.0-Setup-x64.exe**. For portable use, download and extract the Windows x64 ZIP into a permanent folder.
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

## Private development preview v3.1.0-dev.4

Performance → Battery → Battery details shows remaining energy, system draw or charge rate when reported, a smoothed runtime estimate, and an optional target-playtime power budget. App & System → Exotic Update shows download progress and can skip or re-enable a release. The installer still offers the official, verified Chiaki-ng Windows x64 backend on demand.

The preview uses a separate Windows installation. It does not include console registrations or personal settings. The portable package can be extracted into a separate directory. See [the feature inventory](WINXOTIC-FEATURE-INVENTORY.md), [feature matrix](WINXOTIC-FEATURE-MATRIX.md), [performance report](WINXOTIC-PERFORMANCE-REPORT.md), and [roadmap](WINXOTIC-ROADMAP.md) for implementation and verification scope.

## Public preview v3.1.0-beta.1

This Windows x64 preview adds design capacity and battery health when Windows reports them, estimates time to the configured charge limit, and shows whether recent system draw is on pace for the selected runtime. Post-game Save Sync waits for the mapped file to settle before syncing. Cosmic Community adds catalog categories, featured and recent views, descriptions, compatibility information, and revisions.

Use the setup wizard for an installed preview, or extract the portable ZIP to a separate folder. Windows startup can run the preview in the background with the HUD hidden. The setup wizard can provision official Chiaki-ng separately. Console registrations, save maps, and other personal settings are stored locally and are excluded from release packages.

Battery calculation, theme catalog validation, and disposable save tests passed. Adaptive TDP, unattended update and rollback, native PlayStation session controls, automatic save discovery, virtual display integration, and end-to-end hardware testing remain in progress. See the completion register for verification scope.
