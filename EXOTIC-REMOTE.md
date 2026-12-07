# Exotic Remote

Exotic Remote is an optional WinXotic interface for PC streaming. It uses Moonlight Qt for the paired client, rendering, codec negotiation, audio and input forwarding. Sunshine remains the host. WinXotic does not ship or link either project in the installer. Setup can retrieve a pinned upstream package and verifies its exact size and SHA-256 before use.

1. On the gaming PC, install Sunshine, initialize its local HTTPS interface, and publish the apps you want to stream. Desktop is available when published by the host.
2. On the Ally, open Exotic Remote → Host and client setup. WinXotic detects an existing Moonlight client. You can point it at a portable installation or explicitly approve the verified Moonlight 6.2.0 portable installer.
3. Open Connected PCs and select Use existing Moonlight PCs. Refresh Remote games to verify authorization. For a new host, discover it or enter its hostname, LAN IP, or private VPN IP. Approve the PIN in Sunshine. WinXotic stores the host address and identifier, and Moonlight keeps the pairing keys.
4. Open Remote games. Refresh the host catalog, select an application, and start the stream. Choose **Start with live HUD preview** to display the stream behind the catalog, or **Start selected stream** for regular play. Use the catalog disconnect button or the Moonlight shortcut to disconnect. WinXotic restores the current catalog and selection when the Moonlight process exits.
5. Choose video, audio and input settings before connecting. Presets represent requested settings. Moonlight reports supported statistics through its own overlay.

## Supported boundaries

Discovery uses an on-demand local IPv4 DNS-SD request and can miss hosts on VPNs, isolated networks, or networks without local announcements. Manually saved hostnames and private VPN addresses still work through Moonlight. The network test checks the default Sunshine streaming TCP port and includes connection setup time. It does not measure stream latency. Use the local website on the host to revoke paired clients. Removing a PC from WinXotic removes the shortcut.

The current phase uses a separate Moonlight render window. Automatic codec and decoder selection is the default for untested PCs. HEVC and hardware decoding can be requested explicitly. HDR is disabled for these profiles. The embedded renderer, main-library integration, host companion, remote power, Wake-on-LAN, virtual display, adaptive controls, and dedicated WinXotic streaming telemetry are future milestones. Installing Sunshine uses the official x64 MSI and Windows elevation. No WinXotic services, public network forwarding or firewall rules are created by this feature.

## Upstream

- [Moonlight Qt, GPL-3.0](https://github.com/moonlight-stream/moonlight-qt) and [pinned v6.2.0 release](https://github.com/moonlight-stream/moonlight-qt/releases/tag/v6.2.0).
- [Sunshine, GPL-3.0](https://github.com/SunshineStream/Sunshine) and [Sunshine configuration documentation](https://docs.lizardbyte.dev/projects/sunshine/latest/).
- [Moonlight Common C, GPL-3.0](https://github.com/moonlight-stream/moonlight-common-c), evaluated for a future native renderer. Native linking would also require Windows decoding, presentation, audio, input and pairing infrastructure and a source/license review for the combined distribution.
- [Winhanced public streaming documentation](https://winhanced.com/support/), used as a functional reference.


## Performance and power

Exotic Battery requests 1080p60 at 18 Mbps, Balanced 1080p60 at 28 Mbps, Performance 1080p120 at 45 Mbps, Maximum Quality 1080p120 at 70 Mbps and Remote Internet 1080p60 at 15 Mbps. WinXotic saves editable settings. In Network diagnostics, Evaluate last stream reports backend measurements and offers a recommendation. Requested bitrate differs from actual throughput. A static desktop may deliver fewer frames than the requested maximum.

The optional panel refresh setting selects a mode Windows reports for the current resolution. WinXotic restores the original mode on exit if the panel is still in the mode applied for the stream. The streaming profile currently leaves TDP, CPU boost, fans, AMD effects, and the host configuration under their existing owners. No 8 W operating claim is made.

Use the WinXotic hotkey for the HUD during a stream. Moonlight background gamepad forwarding is off for WinXotic launches. Use Ctrl+Alt+Shift+Q or Disconnect this stream to close the session and leave the remote app running.