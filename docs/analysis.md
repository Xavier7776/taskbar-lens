# Stats 的结构分析与 Windows 复现

本文保留最初源码研究和 0.1 首版的实现记录，后文的首版功能范围不代表当前版本。TaskbarLens 当前功能与硬件限制以 [README](../README.md) 为准，后续任务栏、温度及弹窗修复见本目录的版本验证记录。

## 材料与分析边界

下载源：https://github.com/exelban/stats。
源码 checkout：`95ff9fb0c0bbb45e035f01b4f553d6d9afe37344`（下载时 master）。
发布包：https://github.com/exelban/stats/releases/download/v3.0.26/Stats.dmg。
发布包 SHA-256：`a29a092d53a97adf0266fe895a5020d64e0d02c839c2b182e72bda3fc03533b8`。
源码 checkout 和发布包是分别取得的材料，未验证二者逐字节对应。

使用了用户安装的 REA MCP：`open_binary` 打开 CPU `config.plist` 和官方 DMG，`inspect_artifact` 建立带哈希的基础 inventory，最后 `close_binary` 释放会话。原始返回保存在 `reference/rea-evidence.json`。

还使用 `inspect_managed_artifact` 对完成的 Windows EXE 做了独立静态检查，确认 x86-64 PE/CIL 格式与 0.1.0.0 程序集版本；此记录在 `reference/rea-windows-artifact.json`，不代表对原版二进制完成反编译。

REA 明确返回：本 Windows 主机只能观察 DMG 根文件及其哈希，包内文件 inventory 需要 macOS 适配器。`inspect_plist` 也返回 `capability_unavailable`，原因是原生 macOS 工具需要 macOS。本次没有挂载 DMG、反编译 Mach-O、运行 macOS App 或观察其运行时行为。以下功能与结构结论来自公开源码，外观来自原项目 README 截图；不能把根文件 inventory 当作完整逆向的证明。

## 原项目架构

Stats 是 Swift/AppKit 常驻菜单栏应用。`Stats/Supporting Files/Info.plist` 的 `LSUIElement` 表示它以菜单栏工具方式工作。模块分为 CPU、RAM、GPU、Disk、Net、Sensors、Battery、Bluetooth、Clock 和 Remote。

每个模块通常包含 `main.swift`、`readers.swift`、`popup.swift`、`settings.swift`、`config.plist`，以及预览和通知等代码。共享 Kit 提供 Reader、PopupWindow、MenuBar 和 Mini / LineChart / BarChart / PieChart / Speed 等组件。

核心路径为：模块配置选择 Reader 与 widgets → Reader 定时采样 → 回调记录有效历史与通知消费者 → 托盘 widget 和 popup 展示同一组数据。`Kit/module/reader.swift` 对长间隔、休眠和时间跳变导致的无效历史进行过滤，避免把累计值直接当瞬时值。

`Kit/constants.swift` 给出的弹窗内容宽度为 264 point、外侧 margin 为 8 point、header 为 42 point、separator 为 30 point、process row 为 22 point。首版 Windows 内容稍加宽至 320 DIP，以容纳中文、接口信息和 Windows 控件；保留紧凑的独立模块、圆环、历史曲线、细分隔线与进程表。

## 核心模块如何移植

| 原版源码 | 原版方法 | Windows 首版 |
| --- | --- | --- |
| `Modules/CPU/readers.swift` | `host_processor_info` 逐核差分，`host_statistics` 用户/系统/空闲差分 | `GetSystemTimes` 总计差分；`NtQuerySystemInformation(SystemProcessorPerformanceInformation)` 逐线程差分 |
| `Modules/RAM/readers.swift` | `host_statistics64`、`vm_statistics64`、`sysctlbyname`；区分 app/wired/compressed/swap | `GlobalMemoryStatusEx`、`GetPerformanceInfo`；展示物理已用/可用、提交量、缓存和内核池 |
| `Modules/Disk/readers.swift` | Disk Arbitration / IOKit 卷与存储统计 | `DriveInfo` 固定卷容量；PDH `PhysicalDisk(_Total)` 读写速率，使用英文计数器 API 避免中文系统计数器名称差异 |
| `Modules/Net/readers.swift` | 接口发现与累计字节差分；网络/连接细节 | `NetworkInterface` 接口字节差分，显式处理初次采样、计数器重置、断开和接口切换 |
| `Kit/module/widget.swift` | AppKit 菜单栏项 | `NotifyIcon` 多模块系统托盘图标，图标数值和 tooltip 实时更新 |
| `Kit/module/popup.swift` | 原生 NSPanel 弹窗 | WPF 原生弹窗，可固定，失焦关闭，Esc 关闭；不嵌入 WebView |

Windows CPU 进程百分比用进程 CPU 时间差除以真实采样耗时，再除以逻辑处理器数。单进程的多核总占比范围为 0–100%，不是把每个核分别当成 100%。进程名称相同也保留不同 PID，PID 复用通过开始时间区分。

## Windows 代码布局

- `Models.cs`：偏好设置、采样快照、历史样本、进程/卷/接口模型与单位。
- `Native.cs`：Win32/NT/PDH 互操作，磁盘计数器资源生命周期。
- `Monitor.cs`：后台单采样器；避免重入；CPU/网络差分、进程排序数据、内存、卷容量和 180 点历史。
- `Visuals.cs`：主题、矢量图标、圆环、历史图表、逐核柱状图和共用控件。
- `ModuleView.cs`：主窗口和托盘弹窗共享的四个模块及组合总览。
- `Windows.cs`：主窗口、设置和模块 popup。
- `Program.cs`：单实例、托盘图标、设置写入、登录启动、退出清理和数据自检。

## 明确的差异与后续边界

当前版本按用户确认仅实现四个核心模块。没有 GPU、SMC 温度、风扇控制、蓝牙、电池、多时区、远程上传等内容。未进行 Windows 安装器、签名或跨机器硬件兼容性验证。

Windows 的通知区域不提供 macOS 可自由排布的任意宽度菜单栏项；此版使用独立小图标和 tooltip，无法在原生托盘直接呈现原版长条文本和宽历史图。磁盘 I/O 是全局总量，网络是所选接口总量，未采集每进程磁盘/网络 I/O。后续要拓展这些能力，需要对应 Windows 数据源与性能验证，不能复制 macOS SMC/IOKit 调用。
