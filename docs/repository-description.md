# TaskbarLens 发布文案

项目名称：**TaskbarLens**  
中文名称：**栏镜**  
建议仓库名：`taskbar-lens`  
一句话介绍：**系统状态，就在任务栏。**

## GitHub About

中文：

原生 Windows 任务栏监控工具，实时显示 CPU、GPU、内存、网速、磁盘读写及受支持硬件的温度，点击对应位置展开详情。

英文：

A native Windows taskbar monitor for CPU, GPU, memory, network, disk activity, and supported hardware temperatures, with click-to-open details.

建议 Topics：

`windows` · `taskbar` · `system-monitor` · `hardware-monitor` · `cpu` · `gpu` · `wpf` · `csharp` · `dotnet-framework`

## 首次发布介绍

TaskbarLens（栏镜）是一个原生 Windows 任务栏监控工具。

我想把常用的系统指标放到随时能看到的位置：不需要一直开着任务管理器，也不用为了看一个温度切换窗口。因此做了这条嵌在任务栏中的监控条，平时显示 CPU、GPU、内存、网速、磁盘读写和受支持硬件的温度，点击对应位置即可展开图表与详情。

界面采用透明背景，保留任务栏原有的颜色；弹窗会跟随点击位置，并在靠近屏幕边缘时自动避让。实现基于 C#、WPF 和 Windows API，无需 Electron 或 Node.js，监控数据只在本机采样。

项目受 macOS 上的 exelban/Stats 启发，是独立的 Windows 实现。当前开源版本为 0.2.6，采用 MIT 许可，欢迎提交问题和改进。

目前温度支持仍有硬件限制：GPU 路径使用 NVIDIA NVML，CPU 温度适配已验证的 Lenovo WMI 接口，还不是跨品牌通用方案。欢迎有其他设备的朋友参与适配和验证。

## 当前命名边界

TaskbarLens 是对外项目名称。0.2.6 的可执行文件、窗口标题、设置目录和内部标识仍沿用开发阶段的 StatsWindows / Stats for Windows 名称，README 已说明实际启动文件及设置路径。此次文档整理不需要重启正在运行的程序。
