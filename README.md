<div align="center">

# ProxMan

**A fast, modern, lightweight Windows proxy, multi-hop chain, TUN & Tor client**

[![Version](https://img.shields.io/badge/version-v2.5.1-38bdf8?style=flat-square)](https://github.com/MehranMsba/ProxMan/releases/latest)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-6366f1?style=flat-square)](#requirements)
[![.NET](https://img.shields.io/badge/.NET-8.0%20WPF-512bd4?style=flat-square)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)
[![Core](https://img.shields.io/badge/cores-sing--box%20%7C%20Tor-10b981?style=flat-square)](#included-cores)

[**English**](README.md) · [**فارسی**](README.fa.md)

[Download Latest Release](https://github.com/MehranMsba/ProxMan/releases/latest) · [Features](#features) · [Installation](#installation) · [Build from Source](#build-from-source)

</div>

---

## Overview

**ProxMan** is an Obsidian-dark desktop proxy client for Windows built with `.NET 8 WPF` (zero external NuGet dependencies) and powered by **`sing-box`** and the **`Tor Expert Bundle`**. It starts quickly, runs elevated by default for seamless TUN and per-app routing, and brings graphical multi-hop proxy chaining, automatic Iran domain bypass, Tor routing, and per-app rules into a single clean interface.

> The entire application UI, tooltips, dialogs, and logs are in **English**.

---

## Features

### Proxy & Subscription Management
- **Multi-protocol support**: Import subscriptions (`vless://`, `vmess://`, `trojan://`, `ss://`, etc.) or add manual **SOCKS5**, **HTTP**, and **SSH Tunnel** nodes through a clean dedicated dialog (with masked password fields and private-key file picker).
- **Configurable Mixed Port**: Choose any local port for combined HTTP/SOCKS5 traffic.
- **Auto-updating subscriptions**: Refresh subscriptions on a configurable schedule (e.g., every 5 hours), either **Direct** or **Via Active Proxy**.
- **Persistent usage tracking**: Displays per-node and per-subscription data usage (including `subscription-userinfo` headers when provided by your server), tracks all hops equally in a chain (including SOCKS5, SSH, and Tor), preserves counters across subscription updates, and supports manual resets.

### Graphical Multi-Hop Proxy Chaining
- **Visual Chain Builder**: Drag-and-drop canvas with smooth Bezier connections, scrollable node list, chain renaming, and chain-wide subscription wrapping.
- **Per-hop health probe (`Test Chain`)**: Test connectivity against a target endpoint and see exactly how far traffic reaches along your chain visually on the canvas.
- **Auto-Heal on subscription update**: If a node in an active chain is modified or removed during a subscription refresh, ProxMan automatically substitutes the fastest healthy available node so the chain stays intact.

### Integrated Tor Network
- Appears as a built-in selectable node **and** as a valid hop in **any position** of a proxy chain (`Tor → Proxy` via detour, or `Proxy → Tor` via an internal local SOCKS5 bridge).
- Dedicated **Tor** management view: toggle bridges on/off, enter custom bridge lines, and select **Exit Node country** (bundled `geoip` & `geoip6` included).

### TUN Mode & Iran Direct Routing
- **Loop-free TUN (`ProxManTUN`)**: Works for both single proxies and multi-hop chains with private/local route exclusions (`route_exclude_address`) to prevent routing loops. Only created when TUN Mode is enabled.
- **Smart Iran Direct bypass**: Automatically routes Iranian domains and hosts directly. Choose between multiple popular GitHub rule sources (or a merged list) with auto-update support (Direct or Via Proxy), plus a built-in **Domain Route Tester** to verify whether any domain goes `DIRECT` or `PROXY`.

### Per-App Routing Rules (ProxyBridge-style)
- Live TCP connection monitor with async loading indicator showing active applications and their remote endpoints.
- Define per-application rules (`PROXY`, `DIRECT`, or `BLOCK`) with full edit, toggle, and delete support.
- **Per-rule Windows notifications**: Enable notifications per rule, controlled by a **Global Notify Mask** and a strict **3-second cooldown** (once per connection) so alerts never spam you.

### Modern UX, Monitoring & Security
- **Real-time dual traffic graphs**: Separate live charts for **Total Throughput (DL/UL)** and **Routing Split (PROXY vs DIRECT)**.
- **Dedicated Logs view**: ANSI-cleaned, auto-scrolled to the latest entry, defaulting to an `IMPORTANT (No Debug)` filter so logs stay readable.
- **Single-instance & Tray-first**: Only one instance runs at a time; closing (`✕` or `Alt+F4`) minimizes to the System Tray (blue icon when disconnected, green when connected). Exit cleanly from the Tray menu.
- **Windows Auto-Startup**: Optional elevated Task Scheduler startup (`ProxMan_AutoStart`) configurable in Settings and during installation.
- **Encrypted local secrets**: Passwords, keys, and sensitive fields in `data/config.json` are encrypted at rest with Windows **DPAPI** (`CurrentUser`).
- **Built-in core updater**: Asynchronously checks installed vs latest `sing-box` and `Tor Expert Bundle` versions on startup and supports in-place updates (Direct or Via Proxy).

---

## Requirements

- **Windows 10 / 11 (x64)**
- **Administrator privileges** (requested automatically by default for TUN & routing)
- **[.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)** *(the installer checks for it automatically and guides you if missing)*

---

## Installation

### Option 1: Single-File Installer (Recommended)
1. Download **`ProxMan-Setup-v2.5.1.exe`** from the [**Releases page**](https://github.com/MehranMsba/ProxMan/releases/latest).
2. Run the installer (it installs `ProxMan`, `sing-box`, and the full `Tor Expert Bundle` with `geoip`/`geoip6` and pluggable transports in one package).
3. Choose whether to create a Desktop shortcut and enable elevated **Windows Auto-Startup**.
4. Existing `data/` settings and subscriptions are automatically preserved when upgrading.

### Option 2: PowerShell Installer Script
If you have the bundled folder alongside the script:
```powershell
.\installer\Install-ProxMan.bat
```

### Included Cores
The release installer bundles:
- **`sing-box`** (v1.14.11) — core proxy engine, chaining, TUN, DNS, and routing
- **`Tor Expert Bundle`** (v14.0.7) — `tor.exe`, `lyrebird.exe`, `snowflake-client.exe`, `conjure-client.exe`, `geoip`, and `geoip6`

---

## Build from Source

### Prerequisites
- [.NET 8.0 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)
- (Optional) [Inno Setup 6](https://jrsoftware.org/isinfo.php) to compile the installer

### Build the Application
```powershell
dotnet build AetherV2.sln -c Release
```
Output executable:
```text
src\AetherV2\bin\Release\net8.0-windows\ProxMan.exe
```

### Build the Single-File Installer
Populate `installer\bundle\bin\` with `sing-box.exe` and the extracted `Tor Expert Bundle` (`tor\tor\tor.exe`, `tor\data\geoip`, `tor\data\geoip6`), then run:
```powershell
powershell -ExecutionPolicy Bypass -File .\installer\Build-Installer.ps1 -SyncFromRelease
```
The compiled setup executable is placed in:
```text
installer\output\ProxMan-Setup-v2.5.1.exe
```

---

## Privacy & Security Notes

- Local configuration files (`data/`), logs, crash dumps, downloaded cores, and compiled installer outputs are excluded via `.gitignore`.
- Sensitive credentials stored by ProxMan at runtime are protected using Windows DPAPI (`CurrentUser` scope) — they cannot be read as plaintext in `data/config.json`.
- Always double-check before sharing your local `data/` directory or crash logs publicly.

---

## Author

Designed & engineered by **Mehran Msba**
