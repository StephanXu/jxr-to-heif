# JXR HDR

一个本地 Windows 工具，把 Windows HDR 截图的 JPEG XR (`.jxr` / `.wdp` / `.hdp`) 转成适合 iPhone 查看的 10-bit HDR HEIC。

> 我只是想把我的 HDR 游戏截图发给微信好友！

这就是这个工具最初的发心：让 Windows 的 HDR 游戏截图能以正确的 PQ/BT.2020 HEIC 形式离开电脑，而不是在传输前悄悄变成 SDR 或普通 8-bit 图片。微信等第三方应用最终是否保留 HDR，仍取决于其客户端和发送路径；本工具负责把源文件转换成可交付、可核验的 HDR HEIC。

它不使用 WSL、Python 或 FFmpeg。所有项目包都由根目录的 `NuGet.config` 还原到 `.packages/`，运行所需的原生工具也随项目放在 `tools/x64/`。

## 图形界面

启动后直接拖入文件或文件夹：

- 可开关“包含子文件夹”；
- 先显示来源、输出位置、输出名和重名状态；
- 同目录输出默认加 `_HDR10`，避免碰到原文件；
- 其他文件夹输出默认保留原文件名；
- 已有文件可选择跳过、自动编号或覆盖；
- 每行可以勾选；输出文件名始终按底部的后缀、输出位置和重名策略生成；
- 成功行以完成图标表示已回读校验，可直接打开 HEIC 或其输出文件夹；
- 已完成任务会保留输入范围、递归、输出策略、质量和结果计数。重新载入时会重新扫描、重新检查重名。
- 窗口最小尺寸为 1060×680 有效像素，避免缩窄时打乱预览表格和输出设置。

开发运行：

```powershell
.\Start-JxrHdr.ps1
```

或直接使用 WinUI 工作流脚本：

```powershell
.\BuildAndRun.ps1 JxrHdr.App\JxrHdr.App.csproj -Detach
```

## 下载与安装

从 GitHub Releases 下载与系统匹配的 x64 附件：

- `JxrHdr-vX.Y.Z-x64-installer.zip`：图形界面的自包含 MSIX 安装包。解压后运行 `Install-JxrHdr.ps1`，它会把随包的公钥证书导入当前用户的受信任人员存储，再安装应用；不需要管理员权限。
- `jxrhdr-vX.Y.Z-x64-portable.zip`：无需安装 .NET 的 CLI 便携版，解压后运行 `jxrhdr.exe --help`。

当前首个二进制发布版本为 `v0.1.1`。MSIX 使用项目随附的自签名证书，Windows 会显示发行者为 `Stephan Xu`；这适合个人/小范围分发。若以后需要让所有用户无需导入证书即可安装，应替换为受信任 CA 的代码签名证书。

## CLI

`jxrhdr.ps1` 是 CLI 的快捷入口。先看预览、再执行最稳妥：

```powershell
.\jxrhdr.ps1 "C:\Pictures\HDR" --recursive --dry-run
.\jxrhdr.ps1 "C:\Pictures\HDR" --recursive --output "D:\HEIC" --auto-rename
```

常用参数：

```text
-r, --recursive          搜索子文件夹
-o, --output <文件夹>    输出到指定文件夹；默认与源文件同目录
    --suffix <文本>       同目录输出的文件名后缀；默认 _HDR10
-q, --quality <0-100>    HEVC 质量；默认 95
    --overwrite           覆盖已有文件
    --auto-rename         重名时自动加 (2)、(3)…
    --dry-run             仅显示 PowerRename 风格预览
    --json                输出 JSON
    --no-history          不保存本次 CLI 历史
```

## HDR 输出链路和验证

实际链路为：

```text
JXR FP16 scRGB
  → DirectXTex: BT.2020 PQ 16-bit 无损中间数据（80 nit SDR 白点）
  → 逐图计算 MaxCLL / MaxFALL
  → libheif + x265: HEVC Main10 4:2:0 HEIC
  → heif-info 回读核验
```

每个文件只在目标目录下创建一个隐藏的临时工作文件夹。只有当回读确认分辨率、10-bit、BT.2020、PQ、limited range 和内容亮度标记均正确后，才会把 HEIC 移到最终位置；失败或取消时会清理临时文件。

本项目已用实际 JXR 样片验证输出为 3840×2160、10-bit、BT.2020、PQ、limited range，且写入 `MaxCLL=944`、`MaxFALL=148`。

微信等社交应用是否保留 HEIC 的 HDR 取决于其客户端和发送路径，应用不能承诺第三方不会压缩或转码；iPhone/系统照片对单层 PQ HEIC 是本工具的目标兼容性。

## 构建与测试

```powershell
dotnet restore JxrHdr.slnx
dotnet build JxrHdr.slnx --no-restore
dotnet test JxrHdr.Tests\JxrHdr.Tests.csproj --no-restore
```

WinUI 的可重复 UI 自动化检查：

```powershell
.\tests\ui-tests.ps1 -AppPid <BuildAndRun.ps1 输出的 ProcessId>
```

## 分发和许可

首个源码版本为 [`v0.1.0`](CHANGELOG.md)，首个二进制发布版本为 [`v0.1.1`](CHANGELOG.md)。

`tools/x64/heif-enc.exe` 静态包含 x265 Main10。该组合主要适合个人/内部使用；若计划公开、闭源或商业分发，请先审阅 GPL、LGPL 以及 HEVC 专利许可义务。已随仓库附带的许可证和说明见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
