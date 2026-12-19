<p align="center">
  <img src="docs/images/smartshutdown-logo-solid.png" alt="SmartShutdown logo" width="104">
</p>

<h1 align="center">SmartShutdown</h1>
<p align="center">Shut down your appliances from one portable Windows app.</p>

[Downloads](https://github.com/TheGITofTeo997/smartshutdown/releases) · [Quick start](#quick-start) · [Security](SECURITY.md)

<p align="center">
  <img src="docs/images/dashboard.png" alt="SmartShutdown dashboard in the dark theme with three example devices" width="900">
</p>

<details><summary>Light theme preview</summary><img src="docs/images/dashboard-light.png" alt="SmartShutdown dashboard in the light theme" width="900"></details>

## Quick start

1. Download the portable Windows x64 ZIP from **Releases**, extract it, and run `SmartShutdown.exe`. No installer or separate .NET runtime is required. The executable is unsigned.
2. Select **Add** and choose a profile. Windows (This PC) needs only a name and an optional icon; SSH fields are shown only for remote devices. Use the pencil to change details or choose a custom icon.
3. On each remote device card, open the key menu. Import its SSH private key, enter its passphrase if needed, and verify the server's SHA-256 fingerprint. The detect button retrieves the fingerprint without logging in; compare it with a trusted source before accepting it.
4. Click any device card to select it, then review the confirmation and start. Click the card again to deselect it. Selected cards have a highlighted outline and a Selected badge. Nothing is selected by default. The fixed-size window keeps a scrollable device list for larger fleets. Cards have a pointer-following glass highlight. Drag the three-line handle to reorder the cards; a preview of the entire card follows the pointer. You can also focus the handle and use the arrow keys. The theme button in the footer switches between Light, Dark and Follow Windows. Card order and theme preferences are saved. Click the Activity heading to hide the log without clearing it. The device currently shutting down is dimmed and shows a spinner.

<img src="docs/images/add-device.png" alt="Add device dialog showing the device profile and SSH settings" width="510">

<img src="docs/images/add-windows.png" alt="Add Windows dialog with a name and optional icon, without SSH settings" width="510">

*The screenshots use fictional devices and example addresses. The app and its own activity messages follow the Windows display language: Italian on Italian Windows, English otherwise.*

## Updates

At startup, SmartShutdown checks this repository for a newer stable release. You can also check from **Updates** in the footer. If an update is available, approve the prompt to download it. SmartShutdown checks the SHA-256 digest published by GitHub, closes, and reopens from the same writable local folder. It keeps the old executable until the new window opens and attempts to restore it if startup fails. Your saved devices and credentials stay in place. If you are updating from 2.1.1 or earlier, replace the EXE manually once to get the new updater.

## Device profiles

| Profile | Where it runs | What it does |
| --- | --- | --- |
| Debian | Remote, over SSH | Requests a graceful system power-off. |
| OPNsense | Remote, over SSH | ProtectLi preset: on root SSH sessions, the built-in /usr/local/etc/rc.halt is launched through FreeBSD daemon with a five-second delay so SSH can acknowledge the launch. For non-root sudo, allow only the exact halt command. This PC stays on if acknowledgement or reachability checks fail. |
| ASUSTOR ADM | Remote, over SSH | Requests normal power-off with `/sbin/poweroff`; non-root accounts need sudo permission for `/sbin/poweroff`. |
| Windows (This PC) | Local | Shuts down the Windows PC running SmartShutdown. |

Remote accounts need permission to shut down their device. Configure that on the host. SmartShutdown does not grant remote privileges or install an agent.

For ASUSTOR ADM, [set up SSH key access](https://www.asustor.com/en-gb/online/College_topic?topic=124) and pin the server fingerprint before using the preset. The NAS must expose `/sbin/poweroff` and permit the SSH account to request it. Leave **sudo password** blank for direct or passwordless shutdown, or provide it if sudo asks for the account password. Do not grant general passwordless sudo just for this preset. Firmware and account policies vary; try the NAS alone before including it in a sequence with This PC.

## Device reachability

While the app is open, it checks remote devices about every 15 seconds, with at most four devices checked concurrently and no overlapping polling rounds. It sends one ping and tries the configured SSH port only if the ping does not reply. The check never logs in or sends a command.

A pulsing green dot means reachable. After two failed checks, the dot turns red and the device cannot be selected for shutdown. Its settings and reorder controls still work. If a selected remote becomes unreachable, the app also deselects This PC to avoid an unexpected local shutdown. An unavailable device is not necessarily powered off: firewalls and network interruptions can also block both probes.

## Shutdown safety

Optional **Shutdown group** (1–99) in each remote device's settings controls the order. Selected devices in the same group start in parallel; the next group starts only after the previous group passes verification. A blank group means group 1 for ordinary hosts, or after the numbered groups for OPNsense so it cannot cut the network path early. Only override the router's group if its position is safe on your network. Review the selected groups before confirming. If **This PC** is selected, it runs last and is not dispatched after any failure, cancellation, or unverified shutdown. Already-sent commands cannot be recalled.

Remote verification checks both the command result and subsequent reachability. Ping and TCP cannot prove that a machine lost power.

## Storage and credentials

Each SSH host can use a private key with an optional passphrase, or a password if the host permits password authentication. A saved key takes priority; SmartShutdown does not fall back to a password if that key is rejected. The **SSH password** and **sudo password** are separate optional fields in Add/Edit Device. The latter is for non-root accounts that must authenticate with sudo for the preset shutdown command. Secrets are encrypted at rest using Windows DPAPI for the current Windows user. Changing a host's address, port or username does not carry its saved passwords to the new endpoint. SmartShutdown pins the verified server identity and refuses a different key. The app does not modify the source key file.

The executable is portable; the device list is stored in `%LOCALAPPDATA%\SmartShutdown\devices.v2.json`. Encrypted credentials are not designed to move with the EXE to another Windows account. See [SECURITY.md](SECURITY.md).

## Build from source

Build on Windows with the .NET 10 SDK:

```powershell
dotnet publish SmartShutdown/SmartShutdown.vbproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:RuntimeFrameworkVersion=10.0.14 -o ./artifacts/portable-win-x64
```

The optional `--self-test <result-file>` mode uses temporary settings and simulated devices. It does not send any shutdown commands.
