# Changelog

## v0.1.4 — 2026-08-09

首个正式二进制 GitHub Release。

- 移除非必需的 ReadyToRun 优化依赖，使 Release 能在干净的 GitHub Windows runner 上构建。
- 发布自包含的 x64 WinUI MSIX 安装包、当前版本公钥证书、一键安装脚本及 SHA-256 校验清单。
- 发布无需 .NET 安装的 `jxrhdr.exe` x64 CLI 便携包。

## v0.1.3 — 2026-08-09

GitHub Windows runner 的 x64 运行时还原修订。

- 显式还原 x64 .NET 运行时包，避免依赖构建机缓存。

## v0.1.2 — 2026-08-09

自包含二进制发布验证。

- 完成自包含的 x64 WinUI MSIX、CLI 便携包、安装脚本与校验清单的本机端到端构建验证。

## v0.1.1 — 2026-08-09

二进制分发与发布自动化基础。

- 提供自包含的 x64 WinUI MSIX 安装包、当前版本的公钥证书和一键安装脚本。
- 提供无需 .NET 安装的 `jxrhdr.exe` x64 便携版压缩包。
- 提供 GitHub Actions 发布流程：推送 `v*` 标签后自动构建、签名并将附件发布到 GitHub Releases。

## v0.1.0 — 2026-08-09

首个可用版本。

- WinUI 3 图形界面：拖放 JPEG XR 文件/文件夹、递归扫描、历史任务复用与 PowerRename 风格输出预览。
- 输出规则：同目录后缀、指定目录保留原名，以及跳过、自动编号、覆盖三种重名策略。
- 转换链路：JXR FP16 scRGB → BT.2020 PQ → HEVC Main10 HEIC，并为每张成功文件回读核验 HDR 元数据。
- 成功行可直接打开输出 HEIC 或输出文件夹。
- 提供 `jxrhdr.ps1` CLI，支持预览、JSON、递归、输出目录与重名策略参数。
- 运行时原生工具与 .NET 包依赖均保留在项目目录布局内；不需要 WSL、Python 或 FFmpeg。

验证结果：WinUI/CLI 全量构建为 0 警告、0 错误；核心单元测试 6/6 通过，UI 自动化测试 15/15 通过。
