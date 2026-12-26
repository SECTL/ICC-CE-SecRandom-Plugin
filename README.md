# SecRandom 闪抽 · ICC-CE

在 [ICC-CE](https://github.com/InkCanvasForClass/community) 中点击「闪抽」，由同一台电脑上的 [SecRandom](https://github.com/SECTL/SecRandom) 按当前名单、抽取规则和通知设置执行一次闪抽。插件只发起请求，不读名单，也不在白板中另行抽取或展示结果。

## 安装

在 [Releases](https://github.com/SECTL/ICC-CE-SecRandom-Plugin/releases) 中选择一个 `.icpx` 文件。两个包使用相同的插件 ID，切换版本前请先卸载旧包。

| 包 | 宿主 | 入口 |
| --- | --- | --- |
| stable 正式版 | ICC-CE 1.8.1.5，插件 API 1.15.0 | 在浮动及白板工具栏中添加闪抽组件，保留内置抽签功能。 |
| enhanced 增强版 | 需要包含 [上游 PR #907](https://github.com/InkCanvasForClass/community/pull/907) 的工具栏替换接口的构建，插件 API 1.16.0 | 在已有抽签入口的位置提供闪抽，支持工具栏、更多菜单、收纳面板和独立快抽浮窗。停用后可恢复原入口。 |

1. 启动桌面版 SecRandom 3.2.0 或更高版本，完成首次设置，开启自动化 IPC，并设置好闪抽名单。两款软件需以同一系统用户运行。
2. 在 ICC-CE 插件管理页导入所选文件并启用插件。使用正式版包时，如果工具栏未显示按钮，可在组件库中添加「SecRandom 闪抽」。
3. 点击闪抽。需要验证时，在 SecRandom 中完成。抽取中按钮暂时禁用。连接或响应超时后请先检查抽取记录，插件不会自动重试抽取。

支持 `system.integration.status` 中 `quickDraw` 字段的 SecRandom 会提前返回课程、集控或功能限制。按钮置灰时可悬停查看原因，解除后自动恢复。旧客户端在实际抽取时校验限制，可能无法提前置灰。

## 从源码构建

使用 Windows、PowerShell 7 和 .NET 10 SDK。正式版使用 ICC-CE 源码标签 `1.8.1.5`。增强版另需包含 PR #907 的源码（验证时使用 `lzy98276/community` 的 `b7f92960`）。

```powershell
./build.ps1 -HostRoot ../community-1.8.1.5
./build.ps1 -HostRoot ../community-with-pr907 -Enhanced
```

安装包分别输出至 `out/stable` 和 `out/enhanced`。插件使用 [SecRandom 集成 SDK 1.2.0](https://github.com/SECTL/SecRandom-Integration-SDK)，宿主提供 InkCanvas.PluginSdk 和 InkCanvas.Controls。图标来自 SecRandom。按 GPL-3.0-only 分发，见 [LICENSE](LICENSE)。
