# 0.2.2 温度验证结果

日期：2026-11-10，Asia/Shanghai。版本：0.2.2；Lenovo 82JQ / Ryzen 7 5800H / RTX 3060 Laptop GPU。

## 结论

CPU 温度已实际正常读取，并在 CPU 主详情页及展开弹窗中显示和更新。GPU 温度也正常显示。任务栏内部绘制样本有有效数据，但本轮未充分验证任务栏在实际桌面合成后可见；用户随后报告不可见，后续修复见 `verification-0.2.4.md`。

## 证据

1. 普通数据自检通过：CPU、内存、4 个固定卷、网络与物理磁盘读写均有效。
2. IPC 集成测试通过，使用真实子进程和生产辅助代码，覆盖异步连接等待句柄生命周期、父进程 PID/路径校验、sample 请求/响应、连接断开后辅助进程正常退出。结果在 `reference/ipc-test-result.json`。普通权限下测试载荷为 NaN，不将它当作温度测量。
3. 用户完成本次 UAC 后，授权日志依次出现 `shell-success`、`helper-connected` 和有效首个采样：17:16:05 CPU=66 / GPU=36。
4. 同次日志记录 `Fan sensor 3=66; sensor 4=36`，明确本机使用的实际温度源。
5. 后续任务栏诊断显示 CPU=67° / GPU=37°；又在实际 CPU 弹窗中观察到 58°，可见读数在更新，而非静态填充值。
6. 通过 Windows Computer Use 激活 Stats、打开 CPU 详情和 CPU 弹窗，目视确认温度圆环和详情文字，来源显示“Lenovo WMI · 已授权”。
7. 任务栏子窗口的父句柄仍与实际 Shell_TrayWnd 一致，尺寸为约 560×48 DIP。

图片：`reference/screenshots/taskbar-strip-0.2.2.png` 为内部渲染样本；`reference/screenshots/cpu-popup-0.2.2.jpg` 为实际弹窗截图。

## 修复

- 在 `EndWaitForConnection` 完成之前不释放 AsyncWaitHandle。
- 将已有连接正常断开作为辅助进程的正常退出处理。
- 本机温度采集优先使用 Lenovo Fan sensor 3/4，而不是仅依赖旧 GameZone 方法。
- 保留无效值和具体错误诊断，绝不填充默认温度。

## 范围

验证覆盖当前机器当前运行会话。未验证其他厂商、不同联想固件或长期休眠恢复。退出主程序会关闭只读辅助进程，下次运行需要再次授权。

此记录替代 0.2 阶段“CPU 尚未实测”的状态；旧验证文档作为历史保留。
