# Zapret Launcher

Modern C# / WPF (.NET 8) graphical shell for [zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) — full replacement for `service.bat` and `utils/test zapret.ps1`, with a beautiful acrylic UI, automatic updates and background tests.

> Современная графическая оболочка (C# / WPF / .NET 8) для zapret-discord-youtube: полная замена `service.bat` и `utils/test zapret.ps1` — акриловый интерфейс, автообновления и фоновые тесты без единой консоли.

## Features / Возможности

- **Standalone installer** — downloads the latest zapret release from GitHub on first run and extracts it (default `C:\Program Files\ZAPRET`, path selectable).
- **Full `service.bat` parity** in native C# (no bat/PowerShell windows):
  - install / reinstall / remove the `zapret` service from any `general*.bat` strategy (args parsed exactly like upstream: `start` line, `^` continuations, `%BIN%`→`.\`, `%LISTS%`→`..\lists\`, `%LUA%`→`..\lua\`);
  - Game Filter (mode `disabled|all|tcp|udp` + TCP/UDP port ranges, `game_filter.enabled`);
  - YouTube WebSocket (`ws-fake|ws-disorder|ws-disorder2`, `youtube_ws.enabled`);
  - IPSet switch (`any` / `none` / `loaded` cycle), user list stubs (`*-user.txt`);
  - status, WinDivert conflict auto-fix, conflicting services cleanup;
  - active fakes info, targets, TCP timestamps helper.
- **Automatic update check on startup + automatic installation** (with confirmation): GitHub Releases API with `.service/version.txt` fallback; stops the service, backs up user files, replaces the install, restores the same strategy and starts it again. Auto-refreshes IPSet and hosts.
- **Backups** created before every update (toggle in settings) with one-click rollback from the UI.
- **Background tests** (native C# port of `utils/test zapret.ps1`): Standard (HTTP / TLS1.2 / TLS1.3 + ping over the 16 upstream targets), DPI TCP 16-20 suite (hyperion-cs suite.v2.json), Diagnostics — modes Full / Standard / DPI / Diagnostics and scope All / Selected / Current. The service and ipset are managed automatically and always restored (`finally`).
- **Full report**: analytics table, ★ Best strategy, per-target details, history (last 50 runs), `.txt` reports.
- **Silent startup diagnostics** showing only a summary and warnings (BFE, proxy, TCP timestamps, Adguard/Killer/Check Point/SmartByte, VPN services, DoH, hosts entries, Cyrillic path, OneDrive, WinDivert leftovers, conflicting services) + fix buttons and Discord cache cleanup.
- **Acrylic / glass UI** — Windows 11 DWM acrylic backdrop with Windows 10 acrylic fallback, dark & light themes.
- **RU / EN** switchable localization.
- **Tray icon, autostart (scheduled task with admin rights), logs**.
- Single-instance, UAC self-elevation, `--tray` mode.

## Build / Сборка

Requirements: Windows 10/11, .NET 8 SDK.

```bash
dotnet build ZapretLauncher.sln -c Release
dotnet publish src/ZapretLauncher/ZapretLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

CI: `.github/workflows/ci.yml` builds on every push (artifact `ZapretLauncher-win-x64`) and publishes a GitHub Release on `v*` tags.

## Usage / Использование

1. Download `ZapretLauncher-vX.Y.Z-win-x64.exe` from [Releases](../../releases) (a single self-contained exe — no installer needed) and run it (UAC prompt is expected — the app manages a Windows service).
2. On first run choose the install folder — the latest zapret release is downloaded and extracted automatically.
3. Pick a strategy on the **Strategies** page and press *Install as service*.
4. **Tests** page: choose mode + scope and press *Run* — results-only UI with analytics and the best strategy.
5. The launcher checks for updates at startup and offers to install them; backups are enabled by default.

## Notes / Примечания

- The app does not modify upstream files except `game_filter.enabled`, `youtube_ws.enabled`, `lists/*-user.txt` stubs and `utils/check_updates.enabled` — everything else is downloaded from the official release.
- Antivirus software may flag WinDivert — this is expected (same as upstream).
- Disable Secure DNS (DoH) for best results (checked by the built-in diagnostics).
