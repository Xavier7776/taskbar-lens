# 本地开发参考与测试输出

此目录用于保存本机测试生成的 JSON、手动验证截图和上游下载材料。公开仓库仅保留这份说明，其他内容由 `.gitignore` 排除，不参与构建。

- `tests/run-ipc-tests.ps1` 生成 `ipc-test-result.json`。
- `tests/run-ui-tests.ps1` 生成 `ui-test-result.json`。
- `tools/diagnose-taskbar.ps1` 可将实际任务栏截图保存到指定位置。

历史验证文档中提及的本机文件未随公开仓库分发。公开展示的任务栏截图位于 `docs/images/taskbar.png`。原项目材料可以从 [exelban/Stats](https://github.com/exelban/stats) 获取，上游源码和安装包都不是构建本项目的依赖。
