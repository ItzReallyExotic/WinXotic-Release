<p align="center">
  <img src="docs/winxotic-banner.jpg" width="1280" alt="WinXotic crown and wordmark in electric aqua. Your handheld. Your rules.">
</p>
<p align="center"><em>From the first trailer to the first frame, make your handheld feel like yours.</em></p>

# WinXotic 3 — A console-style home for your Windows handheld

**Open your library, pick a game, and get straight into it.** WinXotic brings your Steam games, Windows executables, and emulator titles together in a fullscreen library built for handheld play. Browse rounded game covers, jump to your favorites or recent games, and let the selected game’s trailer take over the background when you pause.

**[Download WinXotic v3.1.1-rc.2 for Windows x64](https://github.com/ItzReallyExotic/WinXotic-Release/releases/tag/v3.1.1-rc.2)** · [Exotic Remote setup](EXOTIC-REMOTE.md)

This Release-mode build adds the optional Anti-Cheat Compatibility Mode to the controller-navigation fixes. The release provides an unsigned installer, a portable ZIP, and SHA-256 checksums for manual installation. Automatic installation through the updater requires a signed release.

## What has changed since the first WinXotic build

| Stage | Work delivered |
| --- | --- |
| Early WinXotic and Phase 2 | Renamed and packaged the Windows app as WinXotic, built the branded dashboard around the existing G-Helper controls, refined navigation and startup, and consolidated Ally power and performance settings. |
| Cosmic and WinXotic 2 | Added the fullscreen library, launcher imports, editable metadata, local trailer playback with artwork fallback, dynamic themes, the console-style Home surface and in-window Back navigation. |
| WinXotic 3.0 and 3.0.1 | Added Exotic Remote for authorized Moonlight/Sunshine streaming, recently played cover shelves, eased library scrolling, and one- or two-path ROM setup with emulator profiles. |
| WinXotic 3.1 | Added Battery Intelligence, Lossless Scaling shortcut detection, official Chiaki-ng provisioning and supported PlayStation profiles, Exotic Sync with conflict preservation, community themes, and update controls. |
| 3.1.1 development | Added Recomp discovery and artwork, guarded Quick Resume in Power, screen-off managed downloads, recoverable bulk ROM imports, diagnostics, delayed fullscreen presentation, independent local micro trailers, API-key-free YouTube discovery, persistent missing-media backfill, dependency repair, direct sidebar drag-and-drop and the main HUD Always on Top setting. Build 20 also corrected SteamGridDB logo filtering. |
| 3.1.1-rc.1 | Keeps horizontal controller focus inside each row and prevents stick drift from adding a second direction. Preserves tile and platform-category focus across library refreshes. Standalone dialogs use the shared directional focus and repeat logic. |

| 3.1.1-rc.2 | Adds an opt-in gate for the hardware overlay and FPS monitoring, Quick Resume game suspension, and the WinXotic-generated Lossless Scaling hotkey. Documents runtime checks for save transport, pause recovery, resource consumption, media and integration regressions. |

## Stability and compatibility in 3.1.1-rc.2

- Open **Settings → HUD and overlay → Anti-Cheat Compatibility Mode** to pause the hardware and FPS overlay, WinXotic Quick Resume suspension, and the synthetic Lossless Scaling shortcut. The main HUD stays available. This mode leaves game protections untouched. Protected gameplay on specific titles still requires verification.
- A fresh disposable save revision reached the desktop and both ROG Ally X devices through an isolated Syncthing share. Pausing the scratch share preserved test files, and sync worked after resuming. Exotic Sync uses manual mapping and Syncthing transport. Automatic Ludusavi save discovery and full offline and reboot recovery are not verified features.
- The 31-sample foreground HUD test measured **221.72 MiB working set** and **0.058% total-system CPU**. Tray-idle memory, long sessions, and the signed updater remain open verification work.

Read the [real-world validation report](WINXOTIC_VALIDATION_REPORT.md) for findings, test scope, and the protected-game checklist.

## Coding-agent handoff

### Source, build, and distribution

- The application is a Windows x64 .NET 10 WinForms project in `app/GHelper.csproj`. Start with `app/Program.cs` for startup, `app/AppConfig.cs` for settings and `Build-Exotic.ps1` for the native AMD ADLX bridge and app build.
- The release package was compiled with `dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:Version=3.1.1-rc.2`. For a clean build including the native bridge, use `Build-Exotic.ps1 -AdlxSdkRoot <approved SDK checkout> -PublishOutput <staging directory>`. Use `scripts/Package-WinXotic.ps1` with Inno Setup 6 to produce the installer and ZIP.
- GitHub's automatically generated tag source archives represent repository tag history. The attached Windows packages contain the tested Release-mode candidate. The RC source is a delta from Build 20, with local baseline `ff48250` and the previous HUD and artwork changes in `9f750c8` and `d5b8171`. The private repository carries the RC source delta for maintainers.
- Official signed distribution uses `.github/workflows/release.yml`, the protected production environment and Windows signing runner documented in [WINXOTIC-SIGNING.md](WINXOTIC-SIGNING.md). The RC upload used the manual-download path and retained the updater's publisher and checksum checks.

### Where to work

| Area | Start here |
| --- | --- |
| Controller input and focus | `app/Library/LibraryGamepad.cs`, `app/UI/ControllerNavigation.cs`, `app/UI/ScreenNavigation.cs`, `app/Settings.HudController.cs`, and `app/Library/LibraryDialog.cs`. Keep input normalization in the XInput reader and directional policy in the shared navigation service. |
| Fullscreen library | `app/Library/CosmicLibraryForm.cs` and its partials. The game carousel, platform category rail, and regular grid use different layouts. Verify row boundaries, refresh during selection, page changes, and the focus returned from nested screens. |
| Sidebar and HUD | `app/Settings.HudSidebar.cs` and `app/UI/HudSidebarButton.cs`. Verify navigation callbacks, persisted order, and drag cancellation when editing this area. |
| Trailers, artwork and queue | `app/Library/LibraryMediaQueue.cs`, `TrailerDownload.cs`, `YouTubeTrailerSearch.cs`, `MediaDependencies.cs`, `LibraryTrailer.cs`, and `app/Settings.Cosmic.Media.cs`. Distinguish remote links, playable local files, and generated micro trailers. Preserve manual media assignments. |
| ROMs, Recomp and save sync | See the [ROM import guide](docs/winxotic-rom-import.md), `app/Library/RecompiledGameDiscovery.cs`, `RecompArtwork.cs`, and `ExoticSaveSync.cs`. Use disposable fixtures for import recovery and save conflict tests. |

### Data and verification

- The existing catalog and state use `phase4_library_catalog` and `phase4_library_state` in `%APPDATA%\GHelper\config.json`. Managed tooling is under `%LOCALAPPDATA%\WinXotic\MediaTools`. The default local trailer cache is `%LOCALAPPDATA%\WinXotic\Trailers`. Preserve these on upgrade and use a separate configuration for destructive or synthetic test cases.
- The RC passed targeted tests for stick deadzone, axis latching, repeat timing, directional row boundaries and confirm. Windows checks exercised 20 fullscreen enter/exit cycles, nested Back and focus restoration, all 14 HUD destinations, eight Performance categories, direct sidebar reordering and persistence, media validation and dependency fallback, and save conflict preservation.
- Checks used Windows UI and synthetic controller input. Physical controller input across every interface, long-session resource behavior, missing media for every title, and a signed end-to-end update still need verification. See the existing [completion register](WINXOTIC-COMPLETION-REGISTER.md) and [Ally media verification](docs/Ally-Media-Verification.md) for the respective historical test scope.

## Features at a glance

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

1. Download and run **WinXotic-v3.1.1-rc.2-Setup-x64.exe** from the release linked above. For portable use, download and extract the Windows x64 ZIP into a permanent folder.
2. Open **WinXotic** from the Start menu, or run **WinXotic.exe** in the extracted portable folder. The Windows x64 runtime is included.
3. Open **Home & Game Library → Open fullscreen library**. Choose **Add game** for a Windows executable or **Add ROM** for a single ROM or recursive ROM folder import. The [ROM import guide](docs/winxotic-rom-import.md) covers emulator setup, progress, cancellation, and recovery.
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

See the [v3.0.0 release notes](RELEASE-v3.0.0.md) for Exotic Remote, Cosmic customization, the fullscreen library and media system, and the original live streaming measurements.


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

## Unreleased integration work

Smart Library uses the existing WinXotic importer. Recompiled Games can read supported RecompLauncher installation records and scan existing Longshot and Hookshot folders without reinstalling them. App & System → Updates → Upstream components checks official release information on demand. Native recomp installation, updates, save discovery and Quick Resume are still in development. See the [integration audit](WINXOTIC-MASTER-INTEGRATION.md) and [signing enrollment guide](WINXOTIC-SIGNING.md).

## Local development v3.1.1-dev.1

- **Recomp Launcher** reads existing installations on first opening the page and fills a cover shelf. It uses the shared library, artwork cache, controller navigation and tracked game launcher. Import an existing custom folder using the page's import action.
- **Scarlett · Quick Resume** suspends and resumes a local game tracked by the fullscreen library. Save before suspending, especially where networked games cannot tolerate a pause. The short-lived guard resumes the process if WinXotic exits or crashes.
- **Power** provides tracked-game suspension before in-app Sleep or Hibernate and supports the Windows suspend/user-wake notifications delivered to the HUD. The toggle defaults on. Physical power-button policies remain owned by Windows. This is not Scarlett's upstream panel-off download mode, power-plan ownership daemon or persistent multi-game session manager.

## Local development v3.1.1-dev.2

Recomp Launcher populates covers for its entire installed inventory when the shelf opens. It reuses existing RecompLauncher art and cached WinXotic covers, checks the configured providers if automatic artwork is enabled, and generates an offline portrait cover when art is missing. Future Recomp imports get a cover automatically. Later provider artwork can replace the generated presentation while existing custom covers remain intact.

## Local development v3.1.1-dev.3

Quick Resume moved from the sidebar to Power. Finish downloads with screen off handles WinXotic-managed updates, trailers and media dependencies, with optional selection of an existing power profile. A successful session requests Sleep or Hibernate, and a failed transfer leaves automatic sleep disabled. The physical power button retains the Windows sleep action. Third-party download detection and Scarlett's physical power-button daemon are outside this build's scope.

## Local development preview v3.1.1-dev.13

This preview prepares the fullscreen library at its final client size, adds independent local micro trailers and validated clip generation, expands optional IGDB and YouTube discovery, and reports enrichment results by game. Health & Diagnostics can check library integrity and media-tool versions and export local logs and reports. The existing live installation and published releases are separate from this preview.

- **Micro trailers** are in the game's options. Import a local clip, preview it, or generate a clip from a local full trailer you are authorized to edit. Media and Metadata → Trailer Settings selects full, micro, micro followed by full, or static artwork presentation.
- **Enrichment** schedules one resumable backfill the first time you open the library in this preview. The console shows which media it found. Existing assignments take priority.
- **Providers** remain optional. Enter session credentials under Media and Metadata → Metadata and Providers. YouTube results are selected manually and previewed on YouTube. Supported local and Steam trailer playback uses the existing library player.
- **Diagnostics** are under Settings → Health & Diagnostics → Export ZIP. See the [development verification report](docs/winxotic-dev13-media-health.md) for test results and limitations.

## Local development preview v3.1.1-dev.14

WinXotic prepares the destination viewport and applies its dark theme before revealing nested dialogs and fullscreen library routes. The HUD reuses unchanged clipping regions and the trailer renderer keeps artwork visible during decoder startup. See the [transition verification notes](docs/winxotic-dev14-transitions.md).

## Local development preview v3.1.1-dev.15

The regular HUD reopens on Home and uses ordinary Windows window priority. The fullscreen launcher replaces the redundant Home library tile. Per-game profile and removal actions are now in the fullscreen library. Platform names render independently of optional logos. The new sidebar editor, YouTube link workflow, Game Details media shortcut, missing-media backfill command, and plain-text diagnostics extend existing WinXotic features. See the [dev.15 stability report](docs/winxotic-dev15-stability.md).
## WinXotic dev.19 direct sidebar reordering

Drag any icon directly with a mouse or touchscreen. Neighboring icons move as the insertion marker changes. Clicking or tapping opens the same destination after a reorder. The two bottom shortcuts start in their original positions and can move to any slot. The order is saved on drop. **Settings → Restore Default Sidebar Layout** resets it, and the existing sidebar editor still offers icon, visibility, and keyboard/controller controls.

Pre-Release WinForms checks exercised direct movement, animated intermediate bounds, insertion marks, navigation callbacks, canceled drops, Windows touch-message handling, movement across a scrollable rail, saved-layout reload, and the restore action. Physical touchscreen and controller hardware were outside this test.

# WinXotic dev.18 media and sidebar handoff

This build continues the dev.15 source at commit `230e224` and the dev.16 sidebar and media queue work. The existing WinXotic catalog uses `phase4_library_catalog` and `phase4_library_state` in `%APPDATA%\GHelper\config.json`. Managed tools are under `%LOCALAPPDATA%\WinXotic\MediaTools`. The default trailer cache is `%LOCALAPPDATA%\WinXotic\Trailers`.

## API-key-free trailer workflow

- **Media and metadata → Trailer Management** offers bulk full and micro imports, verification, queue inspection, cancellation, retries, dependency repair and updates, and diagnostics export. The fullscreen game menu retains local imports, Steam/YouTube searches, online link association, previews, replacement, and micro regeneration.
- The default discovery order uses saved approved local sources and Steam, followed by optional IGDB where available and public YouTube search via yt-dlp. YouTube discovery and public-link validation use no developer credentials. Approved YouTube channels are an optional filter. Retro matching uses the normalized title and platform, including aliases such as GBA and N64, and labels gameplay/promotional fallbacks. An ambiguous result stays in the queue with an explanation.
- Public YouTube results are watch links. Explicitly authorized retrieval and publisher-direct MP4, Steam video, and local imports feed the local cache. New local media is checked with FFprobe and decoded with FFmpeg. Compatible files are preserved as-is and incompatible files are converted to H.264/AAC MP4 as needed. Micro trailers use three muted scenes and a six-second target by default, with configurable scene count, duration, and height.
- The dependency manager probes local tools, checks upstream integrity information when provisioning managed executables, and retains the previous package for rollback. Repair skips working tools. WinXotic does not read browser credentials.
- The settings sidebar keeps optional visibility and icon customization. Right-click the rail, select **Edit Sidebar**, drag an icon to a marked insertion point, and use **Lock Sidebar** when finished. The existing layout editor provides **Move Up** and **Move Down** for non-drag input.

## Playnite reference

Reviewed darklinkpower's [Extra Metadata Loader](https://github.com/darklinkpower/PlayniteExtensionsCollection/blob/master/source/Generic/ExtraMetadataLoader/ExtraMetadataLoader.cs), its [media configuration and setup](https://github.com/darklinkpower/PlayniteExtensionsCollection/wiki/Extra-Metadata-Loader), [video retrieval service](https://github.com/darklinkpower/PlayniteExtensionsCollection/blob/master/source/Generic/ExtraMetadataLoader/Services/VideosDownloader.cs), [FFprobe and montage processing](https://github.com/darklinkpower/PlayniteExtensionsCollection/blob/master/source/Generic/ExtraMetadataLoader/VideosProcessor/VideoProcessor.cs), and [per-game paths](https://github.com/darklinkpower/PlayniteExtensionsCollection/blob/master/source/Generic/ExtraMetadataLoader/Helpers/ExtraMetadataHelper.cs). The current [Extra Metadata Tools module](https://github.com/darklinkpower/PlayniteExtensionsCollection/blob/master/source/Generic/ExtraMetadataTools/ExtraMetadataTools.psm1) also contains theme-media commands. The shared upstream repository is [MIT-licensed](https://github.com/darklinkpower/PlayniteExtensionsCollection/blob/master/LICENSE). WinXotic uses its own UI, queue, process runner, media paths, and matching code.

## Ally release and verification

Dev.17 automatically opened the persistent backfill on the existing RC72LA Ally X through its existing scheduled startup task. All 49 pre-existing local full trailers had passed FFprobe duration and FFmpeg decoding, and dev.17 generated and associated 49 micro trailers from those local sources. It provisioned yt-dlp without a Google key. Dev.18 improves retro platform classification, codec compatibility, package repair behavior, and queue checkpointing.

See [Ally verification](docs/Ally-Media-Verification.md) for the deployment and last observed production catalog counts. An online association and a downloaded local trailer are independent outcomes. A micro trailer requires a permitted local video.

## Earlier work and engineering references

The project history remains available in `git log --all`. The [completion register](WINXOTIC-COMPLETION-REGISTER.md), [master integration notes](WINXOTIC-MASTER-INTEGRATION.md), [feature inventory](WINXOTIC-FEATURE-INVENTORY.md), [feature matrix](WINXOTIC-FEATURE-MATRIX.md), [performance report](WINXOTIC-PERFORMANCE-REPORT.md), and [roadmap](WINXOTIC-ROADMAP.md) carry forward the prior release and engineering record.

Recent baselines include v3.1.0 distribution and Lossless Scaling hotkeys (`35695ca`), upstream discovery and release signing (`debca4e`), Recomp artwork and Scarlett Quick Resume (`c5d047e`, `da4337d`), Power integration (`bbe8b29`), fullscreen navigation (`9ea3b88`, `0222757`), bulk ROM import (`7b38c75`, `30876e7`), emulator profiles and diagnostics (`4f82b0e`, `b92b854`), media health and micro playback (`645921b`), and the dev.15 first-paint and navigation baseline (`230e224`).

Media entry points are `app/Library/LibraryMediaQueue.cs`, `TrailerDownload.cs`, `MediaDependencies.cs`, `YouTubeTrailerSearch.cs`, and `LibraryTrailer.cs`. The startup bridge is in `app/Settings.Cosmic.Media.cs`. Sidebar order is in `app/Settings.HudSidebar.cs`.

Build with .NET 10 using `dotnet publish app/GHelper.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64`. Use `Build-Exotic.ps1 -AdlxSdkRoot <SDK path> -PublishOutput <destination>` to build the native AMD ADLX bridge from source as well.
