# TaskbarLens · 栏镜

**系统状态，就在任务栏。**

TaskbarLens 是一个原生 Windows 任务栏监控工具，将 CPU、GPU、内存、网速、磁盘读写和受支持硬件的温度放在任务栏中。平时看一眼，点击对应位置即可展开详细图表。

项目受 [exelban/Stats](https://github.com/exelban/stats) 启发，使用 C#、WPF 和 Windows API 实现。它是独立的 Windows 项目，与原项目没有官方隶属关系。

![TaskbarLens 任务栏实际运行截图](docs/images/taskbar.png)

*实际运行截图。背景透出任务栏本身的颜色，数值来自本机采样。*

本分支为 **0.2.7 预览版**。如需测试新硬件适配，请从本分支构建。

## 功能

- **任务栏常显**：CPU 逐核柱状图、GPU 历史曲线、内存占用、CPU/GPU 温度、网络和磁盘吞吐量。
- **点击展开**：弹窗在点击位置上方展开，靠近屏幕边缘时自动避让；切换模块保留原位置。
- **透明背景**：保留任务栏原有的背景、渐变和模糊效果。
- **模块详情**：实时曲线、CPU/内存进程排行、磁盘容量和网络接口信息。
- **按需配置**：刷新间隔、监控网卡、主题、监控条宽度和托盘图标；可开启登录启动。
- **原生实现**：基于 .NET Framework 4.8，不依赖 Electron、WebView 或 Node.js。
- **本地采样**：无需账户，不上传监控数据；历史只保留当前运行期间的有效采样。

## 兼容范围

目标系统为 **Windows 10 / 11 x64**，需要 **.NET Framework 4.8**。本次在 Windows 11 的荣耀 Ryzen 5 7640HS / Radeon 760M 设备上实测。原有 Lenovo 82JQ / RTX 3060 路径保留。Windows 10、Intel 设备及其他驱动组合仍需实机验证。

| 能力 | 当前实现与限制 |
| --- | --- |
| CPU / 内存 | Windows 系统 API，包含总占用、逐核占用、内存分类及进程信息 |
| 磁盘 | 固定卷容量；所有物理磁盘合计的读写速率 |
| 网络 | 所选网卡的下载/上传速率、地址和累计流量 |
| GPU 占用 / 温度 | 优先使用 NVIDIA NVML。无有效 NVML 温度时尝试 Windows GPU Engine 和 WDDM，适用于提供相应接口的 AMD、Intel、NVIDIA 驱动 |
| CPU 温度 | Lenovo WMI、支持 CPU 温度传感器的 AMD ADL，以及正在运行的 LibreHardwareMonitor 通过 WMI 发布的 Intel / AMD 封装温度 |
| 任务栏 | 当前面向水平主任务栏；多显示器、竖向及第三方任务栏尚未充分验证 |

硬件或接口不支持时显示 `—`，不会用估计值代替温度。暂不包含风扇控制、超频、蓝牙、电池和远程监控。

## 开始使用

1. 从 [Releases](https://github.com/Xavier7776/taskbar-lens/releases) 页面下载 x64 发行包。
2. 解压到固定目录，运行 `StatsWindows.exe`。
3. 在任务栏查看监控条，点击 CPU、GPU 或内存区域打开详情；右键进入设置。

当前版本的可执行文件名仍为 `StatsWindows.exe`，窗口名称和设置目录沿用开发阶段的 Stats for Windows / StatsWindows 命名。

主窗口默认隐藏。打开设置/主窗口可使用托盘右键菜单，或运行：

```powershell
.\StatsWindows.exe --show
```

弹窗可固定；未固定时点击外部关闭，也可按 `Esc` 关闭。主窗口的关闭按钮会收起窗口；完全退出请使用右键菜单中的“退出 Stats”。登录启动默认关闭，可在设置中开启。

监控条会寻找任务栏空位。宽度可选 360 / 460 / 560 / 640 DIP；较窄时隐藏部分吞吐列，空位为 220 至 359 DIP 时显示紧凑布局，更窄时保留托盘入口。Windows 可能将托盘入口放进隐藏图标区域。

### 读取 CPU 温度

基础监控和主界面无需管理员权限。程序优先读取可用的 Lenovo 温度，随后检查 AMD 驱动的专用 CPU 传感器（ADL PMLog 32）。若两者均不可用，还可读取已有的 LibreHardwareMonitor WMI 服务发布的 CPU Package 或 Tctl/Tdie 温度。不会自动安装或启动额外工具，也不会将 ACPI 热区、SoC 或 GPU 温度用作 CPU 温度。

已适配的 Lenovo CPU 温度接口可能需要一次 Windows UAC 确认：在软件中选择“授权读取 CPU 温度…”，然后在 Windows 提示中点“是”。

只有只读温度辅助进程提升权限，主界面保持普通权限。辅助进程通过限制访问的本地命名管道返回温度，随主程序退出；重新启动软件后需要重新授权。程序不安装监控驱动或服务，不修改风扇、功耗或固件设置。

授权成功并不意味着当前硬件一定受支持；无有效读数时仍显示 `—` 并说明原因。当前 NVIDIA NVML 读取路径不需要这次 CPU 温度授权。

## 从源码构建

在 Windows PowerShell 或 PowerShell 中进入源码目录：

```powershell
# 编译到 bin/StatsWindows.exe
.\build.ps1

# 编译并运行基础采样自检
.\build.ps1 -Test

# 编译并启动
.\build.ps1 -Run
```

构建脚本使用系统的 .NET Framework C# 编译器，不下载第三方依赖。也可使用安装了 .NET Framework 4.8 开发工具的 Visual Studio 打开 `StatsWindows.csproj`。

正在运行的 EXE 不能直接覆盖，请先退出软件，或构建到独立目录：

```powershell
.\build.ps1 -OutputDirectory bin\staging
```

### 测试与打包

先完成默认构建，再执行：

```powershell
# 传感器字段、无效值和多引擎聚合测试，无需特定硬件
.\tests\run-sensor-tests.ps1

# 生产温度辅助代码的进程间通信测试，不触发 UAC
.\tests\run-ipc-tests.ps1

# 真实 WPF 窗口的定位、显示顺序和关闭回归测试
.\tests\run-ui-tests.ps1

# 生成发行包与源码包，输出到 dist/
.\tools\package.ps1
```

IPC 测试在普通权限下可能返回无效温度，它验证的是通信和进程生命周期。UI 测试需要交互式 Windows 桌面，会短暂显示测试窗口，不写入用户设置，也不请求温度授权。

## 实现概览

采样器在后台获取系统数据，主窗口、任务栏与模块弹窗共享同一份快照。CPU、网络和磁盘速率由真实采样计算，首次启动或采样中断后会重新建立基线；历史图最多保留 180 个样本，不预填模拟数据。

CPU 使用 `GetSystemTimes` 和 `NtQuerySystemInformation`，内存使用 `GlobalMemoryStatusEx` / `GetPerformanceInfo`，磁盘吞吐量来自 PDH，网络来自 `NetworkInterface`。GPU 优先使用 NVIDIA NVML。Windows 路径按适配器 LUID 和物理索引匹配进程计数器，累加同一引擎的使用率后取最忙引擎。每个逻辑适配器仅采集物理索引 0，温度使用同一适配器的 WDDM 数据。CPU 传感器编号见 [AMD ADL 定义](https://github.com/GPUOpen-LibrariesAndSDKs/display-library/blob/master/include/adl_defines.h)，GPU 温度单位见 [Microsoft 的 WDDM 文档](https://learn.microsoft.com/windows-hardware/drivers/ddi/d3dkmthk/ns-d3dkmthk-_d3dkmt_adapter_perfdata)。

Lenovo 温度适配使用 `LENOVO_FAN_METHOD`，旧 GameZone 接口仅作回退。

CPU 进程占比按整机逻辑处理器容量归一化；磁盘速率为物理磁盘合计，并非所选卷或单个进程的 I/O。

```text
src/          原生界面、采样器、任务栏与温度辅助进程
tests/        IPC 和 WPF 窗口回归测试
tools/        图标生成、任务栏诊断和打包脚本
assets/       应用图标
docs/         实现说明、验证记录和项目图片
licenses/     保留的上游许可
reference/    开发参考与测试记录
```

设置和日志位于 `%LOCALAPPDATA%\StatsWindows`：`settings.json` 为配置，`error.log` 为异常记录，`authorization.log` 为温度授权诊断。任务栏内部绘制样本不等同于最终屏幕截图，相关验证说明见 [docs](docs/)。

## 参与贡献

欢迎贡献其他硬件的温度适配、GPU 数据源、任务栏兼容性修复和测试。提交问题时，请说明 Windows 版本、CPU/GPU 型号、软件版本、复现步骤，以及必要的截图或错误信息。提交硬件适配时，请注明传感器来源和实际验证设备。

## 致谢与许可

- [exelban/Stats](https://github.com/exelban/stats)：项目结构、模块组织和界面交互参考。
- [LenovoLegionToolkit](https://github.com/BartoszCichecki/LenovoLegionToolkit)：Lenovo 温度接口与传感器映射参考。

本项目采用 [MIT License](LICENSE)。原 Stats 项目的许可保留在 [licenses/Stats-MIT.txt](licenses/Stats-MIT.txt)，并随发行包附带。具体源码分析范围和 Windows 实现差异见 [原项目分析](docs/analysis.md)。
