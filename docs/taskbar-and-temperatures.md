# 0.2 任务栏与温度实现

## 任务栏

用户指定的外观参考为 `reference/taskbar-target.png`。实现为本进程拥有的原生 Win32 子窗口，父窗口是实际 `Shell_TrayWnd`；没有向 Explorer 注入代码或修改其布局/文件。UI Automation 只读获取任务栏按钮边界，同时避开其他进程嵌入的子窗口，在空位绘制监控条。

程序使用 PerMonitorV2 DPI，上下两行显示 CPU 逐核图和总占用、GPU 小曲线及占用、内存、CPU/GPU 温度、网络速率和磁盘读写。根据可用宽度隐藏可选吞吐列。菜单支持设置、CPU 温度授权和退出。重启 Explorer 时会重新寻找任务栏并创建自己的子窗口；该恢复分支尚未通过主动重启用户 Explorer 来测试。

普通启动默认仅常显任务栏条，主窗口隐藏。点击对应区域打开 CPU/GPU/RAM 等弹窗。通知区域只保留一个默认恢复入口。旧 0.1 偏好设置第一次升级时迁移到该布局；后续用户修改会保存。

## 温度

当前硬件：Lenovo 82JQ，AMD Ryzen 7 5800H，NVIDIA GeForce RTX 3060 Laptop GPU。

GPU 从已安装驱动的系统目录 `nvml.dll` 读取，初始化后复用连接，每两秒更新温度和利用率，退出时关闭。使用已有驱动兼容的 `nvmlDeviceGetTemperature`；接口的单位和初始化要求见 [NVIDIA NVML 查询文档](https://docs.nvidia.com/deploy/nvml-api/latest/api/group__nvmlDeviceQueries.html) 与 [初始化文档](https://docs.nvidia.com/deploy/nvml-api/latest/api/group__nvmlInitializationAndCleanup.html)。

CPU 使用本机 `root\WMI:LENOVO_FAN_METHOD.Fan_GetCurrentSensorTemperature`，明确指定 CPU SensorID=3、GPU SensorID=4；旧 `LENOVO_GAMEZONE_DATA.GetCPUTemp/GetGPUTemp` 仅作回退。传感器映射参考 [LenovoLegionToolkit 的 SensorsControllerV2 实现](https://github.com/BartoszCichecki/LenovoLegionToolkit/blob/master/LenovoLegionToolkit.Lib/Controllers/Sensors/SensorsControllerV2.cs)，并已在当前机器实际核对。普通用户实际查询返回“拒绝访问”，因此采用独立辅助进程的 UAC 授权，而非给整个 UI 提权。该辅助进程只读取温度，不调用风扇设置或其他 `Set*` 方法，不安装新的监控库或内核驱动。

本地管道使用随机 GUID 名称和显式 ACL，仅允许当前用户及本地管理员。辅助进程验证管道服务端 PID 以及其程序路径，接收的协议命令只有固定 `sample`，返回有长度上限的两个温度数值。主程序断开后辅助进程结束；过期或无效读数不作为温度继续展示。

不将主板 ACPI 热区当作 CPU，不估算温度，不把失败读数变成 0°C。这是本机 Lenovo/NVIDIA 的实际适配，不代表跨厂商的完整传感器兼容性。

## 0.2.1 授权启动修正

用户反馈此前没有看到 UAC，故不能仅凭错误 1223 将失败归因为用户主动取消。新版先显示并激活 Stats 主窗口，再把其 HWND 作为 `ShellExecuteEx` 的 owner，在独立 STA 线程初始化 COM 并调用 `runas`，设置 `SEE_MASK_NOASYNC` 与进程句柄保留。只有辅助进程隐藏，系统安全确认流程保持由 Windows 管理。调用要求参考 [Microsoft SHELLEXECUTEINFO 文档](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/ns-shellapi-shellexecuteinfoa)。

`authorization.log` 区分请求发起、系统 Shell 调用、创建进程、管道连接和首个实际读数。辅助进程提前退出时报告退出代码，避免无条件等到连接超时。未修改 UAC 策略或绕过系统确认。

## 0.2.2 实际修复和验证

之前用户的两次授权其实成功，但父进程在 `EndWaitForConnection` 前释放了 `AsyncWaitHandle`，随后抛出 ObjectDisposedException，造成连接关闭。现在保持等待句柄直到完成 End 操作后再释放，并加入实际进程间连接/消息往返/退出集成测试。

修复通信后，旧 GameZone 路径仍没有提供有效温度。接入 Fan sensor 3/4 后，本机首个已授权采样于 2026-11-10 17:16:05（Asia/Shanghai）返回 CPU=66、GPU=36；WPF 面板和任务栏内部渲染数据持续更新，CPU 观察到 58–67°C。传感器源的原始诊断保留在本地授权日志中，温度验证见 `verification-0.2.2.md`。实际任务栏可见性在后续版本单独修复。

## 0.2.4 任务栏合成与弹窗关闭

Windows 11 的 XAML 任务栏会遮住普通 GDI 子窗口，即使父窗口、尺寸、可见标志和命中测试均正确。首先给当前窗口启用 WS_EX_LAYERED 后，实际屏幕中的图表与底板出现，用户也确认可见并可展开；但固定浅灰底与用户任务栏颜色不同。

最终改为 [UpdateLayeredWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-updatelayeredwindow) 逐像素 alpha 合成。保留用户任务栏本身的颜色、渐变和模糊，字形使用灰度抗锯齿；alpha=1 的近透明底保留模块空隙的点击区域。没有修改 Explorer 的背景或其他窗口。

点击报错的实际堆栈为 `PopupWindow.Deactivated -> Window.Close -> VerifyNotClosing`。关闭当前活动弹窗会再次触发 Deactivated，旧代码在关闭期间又调用 Close。现在 OnClosing 先标记状态，所有关闭入口统一通过 CloseSafely；旧窗口的 Closed 回调只清理自身引用，不会清空新弹窗。真实 WPF 回归测试覆盖重复切换、设置跳转、失焦、固定、Esc 和退出。
