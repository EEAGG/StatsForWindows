# Stats for Windows

[简体中文](README.md)　·　[繁體中文](README.zh-Hant.md)　·　[English](README.en.md)

Track every GPU alongside CPU temperature, memory and network traffic on the Windows taskbar. Runs on Windows 10 and 11 x64 with .NET Framework 4.8.

**[Download v1.11.0 portable](https://github.com/EEAGG/StatsForWindows/releases/download/v1.11.0/Stats-1.11.0-x64.zip)** · [Release notes and SHA-256](https://github.com/EEAGG/StatsForWindows/releases/tag/v1.11.0) · [Build from source](#build-from-source)

![Light and dark taskbar layouts](docs/images/Taskbar.png)

![Three GPUs in the web dashboard (sample data)](docs/images/en/Dashboard.jpg)

Extract the ZIP, run `Stats.exe`, right-click the tray icon and enable **Lite mode · Taskbar**. Open **Settings → Startup → Language** to choose English, Simplified Chinese, Traditional Chinese or System. Click **Restart** to apply. System uses English outside Chinese locales.

## Open a card from the taskbar

Hover for a precise reading, click for a popup or double-click to open details. Compare all GPUs in one table. The pinned chip represents integrated graphics and the expansion card represents a discrete GPU.

| Processor | Multiple GPUs | Memory |
| :---: | :---: | :---: |
| ![Logical processors and top apps](docs/images/en/Cpu.png) | ![Compare three GPUs](docs/images/en/Gpu.png) | ![Memory and cache](docs/images/en/Memory.png) |
| **Network** | **Disk** | **Cooling** |
| ![Transfer rates](docs/images/en/Network.png) | ![Throughput and space](docs/images/en/Disk.png) | ![Temperatures and RPM](docs/images/en/Cooling.png) |

## Dashboard and presets

![Live dashboard](docs/images/en/Overview.png)

<details>
<summary>Hardware, taskbar controls and language selection</summary>

![Hardware inventory](docs/images/en/Hardware.png)
![GPU settings](docs/images/en/Settings.png)
![Language selector](docs/images/en/Language.png)

</details>

### Six layouts for the same three GPUs

![GPU presets](docs/images/en/GPU-Presets.png)

### CPU presets in light and dark themes

![Ten CPU presets](docs/images/CPU-Presets.png)

These screenshots use simulated data. This independent C# and WPF project takes inspiration from [exelban/stats](https://github.com/exelban/stats).

## Load history and memory by app

Choose left or right (default) in **Settings → Taskbar modules**. Left alignment uses the space before centered apps, leaving room for widgets. With a left-aligned Start button, Stats uses the left edge of the available space.

Open **Load history → Capture settings** to configure CPU, RAM and GPU thresholds. Auto capture is off by default. Once enabled, it saves a snapshot when any metric reaches 90% for five seconds. Each GPU has its own timer. Each metric can trigger once per minute. Disable individual metrics or select instant capture. Usage triggers snapshots. GPU wattage appears when available.

Each snapshot includes up to 30 seconds of trends, temperatures, VRAM, disk and network rates and the names and PIDs of the top five processes by CPU and by memory. Keep the latest 30, 100 (default) or 300 across restarts. Turning off capture preserves existing snapshots. Clear them in **Snapshots**.

The color RAM ring groups private working sets by process name and highlights the top five apps. Other in use includes remaining apps and system memory. The popup and memory page show the legend.

![Load history and memory by app](docs/images/en/History.png)

## Web dashboard · v1.11.0

In **Settings → Web**, choose a local IPv4 address and port and enable monitoring. It defaults to off and `http://127.0.0.1:8765/`. Choose a LAN address to share readings or `0.0.0.0` for all IPv4 interfaces. Compare GPUs, rank processes and review high-load snapshots. Anyone with access can see process names, PIDs, device names and saved history. The dashboard cannot change settings, adjust fans or delete records. Re-enable monitoring after upgrading from an earlier version. Your IP and port are retained. HTTP is unencrypted with no login. Use only on trusted networks.

<details>
<summary>View the overview and load history in the browser (sample data)</summary>

![System overview in the browser](docs/images/en/WebOverview.jpg)

![Load snapshot with the 30 seconds leading up to the event](docs/images/en/WebHistory.jpg)

</details>

<details>
<summary>Show web dashboard settings</summary>

![Show web dashboard settings](docs/images/en/Web.png)

</details>

## Updates and GitHub (v1.8.0 and later)

Coming from v1.7.0 or earlier? Quit Stats, then download and extract v1.11.0 manually. Future updates are available in the app.

![Update settings](docs/images/Updates-en.png)

Use **Settings → Updates** to check manually, read release notes, open the repository or turn off automatic checks. By default, Stats checks GitHub for the latest stable release about 20 seconds after launch and every six hours thereafter. It sends one tray notification per new version. Checks require no login and send no monitoring data.

After confirmation, Stats verifies the ZIP’s SHA-256 and executable version, backs up and replaces `Stats.exe` in place, then restarts. Settings persist but session history resets. Restore automatic fan control before updating. If the folder is read-only, download the portable package from the release notes.

## Everyday controls

| Action | How |
| --- | --- |
| Change modules | Open Settings → Taskbar. Toggle modules, move them with the arrows and choose a metric before selecting a preset. |
| Show precise values | Choose On hover or Always where available. Preview styles with live or example data. |
| Open the dashboard | Double-click the tray icon or run Stats again. A single click opens the combined overview. |
| Compare devices | Click any GPU, then a row for details. Set primary changes the Stats overview, tray and widget only. |
| Find busy apps | Sort Processes by CPU or memory and search by name or PID. CPU is normalized across all logical processors. Memory shows the private working set. |
| Use the desktop widget | Right-click the tray icon and choose Show widget. Drag to move it or double-click for the main window. |
| Pause | Press Ctrl + Space in the main window. Resuming leaves a gap in history and resets rate counters. |
| Quit or upgrade | Choose Quit Stats from the tray before starting another version. Closing the main window normally hides it. |

### Taskbar and tray

Lite mode uses free space on either side of the app buttons on the primary horizontal taskbar. If space runs out, Stats hides extra values, switches to compact readings, then keeps earlier modules visible. Open the tray for the rest. Stats retries when the layout changes.

Settings → Tray & data controls the tray icon and the 1, 2 or 5 second sampling interval. Hidden or minimized Lite mode samples at most once every two seconds during normal use. Each module has its own display interval and history range. The clock and Bluetooth use separate update schedules.

- **CPU and memory** offer usage, per-core peaks, heatmaps, frequency, temperature, committed memory and physical capacity. Choose up to 8 top processes per popup.
- **GPU** supports side-by-side and primary-only layouts, per-card colors and visibility, dual readings and individual histories. A/B distinguish identical cards. NVIDIA preferences use the PCI address when available. Other identical adapters depend on enumeration order. The double ring shows load outside and dedicated VRAM usage inside.
- **Network and disk** show both directions on a shared scale. Choose bytes or bits per second and direction order. Disk space can follow a volume. Throughput and active time are system-wide.
- **Power, Bluetooth and calendar** show battery or power state, recorded device levels and local date or time. Bluetooth levels can be stale. Missing measurements appear as a dash.
- **Overview** combines two gauges or two readings and opens the full module list.

### Hardware and cooling

Overview → Hardware lists the processor, board, BIOS, storage, graphics adapters and RAM modules. The reported MT/s value is a configured transfer rate. The system counters do not provide per-module occupancy or live bandwidth.

Temperature markers change from blue to green at 50 °C, gold at 70 °C and red at 85 °C. These are visual reference points. Hardware limits vary.

Direct CPU and board readings use [LibreHardwareMonitorLib](https://www.nuget.org/packages/LibreHardwareMonitorLib/0.9.6) and require the official signed [PawnIO driver](https://pawnio.eu/), installed separately. Restart Stats after installation. Some sensors require administrator rights. Stats also checks local WMI feeds from running LibreHardwareMonitor or OpenHardwareMonitor instances. External readings and identified pump RPM are read-only. Sensor support depends on the controller and driver.

**Automatic cooling remains in control by default.** Verify the header before using Apply. Avoid pumps, unknown headers and channels managed by another tool. Manual fan control can cause overheating. It requires valid local temperatures and a supported Super I/O or NVIDIA NVML channel. The allowed range is the intersection of hardware limits and 40–100%.

Stats requests automatic control after 10 minutes, at 85 °C CPU for board channels or 78 °C GPU for GPU channels, on lost readings, interruption, pause or normal exit. Hiding the window keeps monitoring active. Forced termination or driver failure can prevent recovery. Monitor RPM and temperature, use Reset before quitting and verify recovery. If recovery fails, stop heavy workloads and check cooling immediately.

## Privacy and startup

Readings stay in memory for up to about 15 minutes. Stats does not upload monitoring data. Optional snapshots are stored in `preferences.ini.load.json` alongside the preferences file. Preferences live in `%LOCALAPPDATA%\StatsForWindows\preferences.ini`.

Run at sign-in is optional and applies to the current Windows user. Toggle it off and on after moving the executable. To uninstall, turn it off, quit Stats and remove the extracted folder. Drivers are managed separately.

Launch with `--tray` for the tray, `--lite` for the taskbar or `--show` to override the hidden-window preference on startup.

## Build from source

Use PowerShell on x64 Windows. The build uses the system .NET Framework compiler and MSBuild. It retrieves pinned NuGet packages, verifies SHA-256 and embeds runtime dependencies. See [components and licenses](licenses/Components.md).

```powershell
.\build.ps1
.\build.ps1 -Test
.\build.ps1 -Gallery
.\build.ps1 -Test -Package -Versioned
```

The executable is written to `bin\Release\Stats.exe`. The versioned ZIP is in `dist`. Tests simulate fan control and do not send speed commands to hardware. Use `-Gallery` for synthetic screenshots in `obj\previews`. Only publish the demo images. The separate `-Preview` run may include personal process names or network details. For `-TaskbarTest`, quit Stats and leave free space on the visible primary taskbar.

Translations are embedded from [Languages.tsv](src/Languages.tsv). Columns contain the Simplified Chinese source, Traditional Chinese and English. Preserve whitespace, including escaped trailing spaces and newlines.
