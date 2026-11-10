# 0.2.4 任务栏与弹窗验证

日期：2026-11-10，Asia/Shanghai。Windows 11，本机 Lenovo 82JQ / Ryzen 7 5800H / RTX 3060 Laptop GPU。

## 已修复

- 普通 GDI 子窗口虽然父句柄、位置、可见标志与命中测试正确，仍未出现在 Windows 11 实际任务栏合成中。启用分层窗口后，屏幕采样由 0 个蓝色图表采样点增加至 92 个，浅色底板由 52 个增加至 5601 个。用户随后确认“已经显示，点击也能展开”。
- 固定浅灰底板与用户的透明任务栏背景不同。最终版本使用 UpdateLayeredWindow 逐像素 alpha 合成，保留原有任务栏背景。alpha=1 的近透明空白区域维持完整的模块点击范围，字体采用灰度抗锯齿。
- 实际异常堆栈为 PopupWindow.Deactivated 中重复调用 Close，触发 Window.VerifyNotClosing。现在 OnClosing 先记录关闭状态，失焦、Esc、设置跳转、模块替换和退出均使用有状态保护的关闭入口。Closed 回调只清理自己的引用。

## 验证结果

1. 真实 WPF UI 回归测试通过，未处理异常数量为 0。覆盖连续 12 次打开/切换、活动窗口关闭引发失焦、设置激活后的重复关闭、外部激活关闭、固定保持、Esc、再次展开和退出。测试结果为 `reference/ui-test-result.json`。
2. 新版 IPC 集成测试通过，辅助进程正常退出，结果为 `reference/ipc-test-result.json`。普通权限下的 NaN 载荷仅用于验证通信，不视为实际温度。
3. 17:43:10 用户重新完成 UAC 后，新版本连接成功，首个实际温度 CPU=54°C、GPU=35°C；随后诊断为 CPU=51°C、GPU=35°C。来源仍为 Fan sensor 3/4，GPU 主读数使用 NVML。
4. `tools/diagnose-taskbar.ps1 -VerifyTransparency` 在只属于本程序的监控条区域采样，并短暂隐藏/恢复该窗口比较其下方真实任务栏。空白顶边的 93 个采样点，RGB 通道最大差异为 1、平均差异为 1.000（每通道范围 0–255）。符合 alpha=1 的近透明设计，没有固定底板。
5. 屏幕截图为 `reference/screenshots/taskbar-screen-0.2.4.png`。它来自实际屏幕合成，非 PaintStrip 内部绘制样本。当前子窗口父句柄与实际 Shell_TrayWnd 一致，尺寸为 560×48 DIP。
6. 在当前运行版本中，通过实际 Windows UI 打开 CPU 弹窗，目视确认 48°C、Lenovo WMI · 已授权；关闭弹窗并将主窗口收起。异常日志最后修改时间仍为旧版本的 17:36:01，未新增此次关闭错误。

## 运行状态与范围

工作区默认启动路径仍为 `bin/StatsWindows.exe`，当前版本为 0.2.4。主窗口已收起，任务栏与温度辅助进程继续运行。此次更新已重启应用，旧温度辅助进程通过断开管道正常退出，未修改系统任务栏或 UAC 配置。

实际任务栏测试覆盖当前 Windows 会话和水平主任务栏，尚未主动重启用户 Explorer 或验证不同第三方任务栏。旧版任务栏内部 PNG 不作为实际屏幕可见性的证据。
