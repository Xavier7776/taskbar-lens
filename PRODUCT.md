# TaskbarLens · 栏镜

<!-- impeccable:product-schema 1 -->

## Platform
Native Windows desktop (WPF), Windows 10/11 x64.

## Stack
Delegated by the user: native Windows implementation. C# / WPF on the built-in .NET Framework 4.8, with Win32 sampling and notification-area integration. No browser runtime.

## Users and Purpose
The user wants exelban/Stats reproduced on Windows. Initial priorities were CPU, memory, disks and networking. The subsequent pinned screenshot specifies a compact horizontal monitor embedded in the actual Windows taskbar, with click-to-expand details and both CPU/GPU temperatures.

## Operating Context
Run locally and start hidden. Keep graphs and values visible inside the taskbar, click the corresponding region to inspect a popup, and configure modules through the optional settings window. A notification-area icon remains as a recovery/menu entry. Real sampled values are required; unavailable measurements must stay unavailable.

## Brand Commitments
Preserve Stats' compact module popovers, circular utilization gauges, blue/red charts, thin section dividers, process tables, and configurable tray widgets. The supplied reference is https://github.com/exelban/stats.

## Evidence on Hand
`upstream/` contains the source checkout and its MIT license. `reference/popups.png` and `reference/menus.png` are the original README's visual references. `reference/Stats-v3.0.26.dmg` is the official release. REA can hash/inventory its root on this Windows host, but cannot mount it or parse macOS resources here.

## Capabilities and Constraints
Version 0.2 adds a taskbar-owned child window, NVIDIA NVML GPU utilization/temperature, and Lenovo WMI CPU/GPU temperatures. Version 0.2.2 uses the verified Lenovo Fan sensor 3/4 readings; GameZone is fallback only. Version 0.2.4 uses a layered, per-pixel alpha taskbar surface and guards popup close reentry. The local Lenovo CPU interface requires UAC consent; a separate read-only helper provides the data through an access-controlled local pipe. Neither a driver nor a service is installed. Existing CPU/memory/disk/network/history/preferences features remain. Fan control, Bluetooth, battery, clocks, remote monitoring and broad cross-vendor sensor support remain outside scope.

## Principles
Use actual Windows measurements, keep sampling off the UI thread, preserve the original module structure, and state platform differences plainly.
