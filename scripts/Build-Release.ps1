[CmdletBinding()]
param(
    [ValidatePattern('^v?\d+\.\d+\.\d+$')]
    [string]$Version = 'v0.1.3',
    [string]$OutputDirectory,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repositoryRoot

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $repositoryRoot 'artifacts\release'
}

$versionTag = if ($Version.StartsWith('v')) { $Version } else { "v$Version" }
$plainVersion = $versionTag.Substring(1)
$packageVersion = "$plainVersion.0"
$releaseDirectory = Join-Path $OutputDirectory $versionTag
$signingDirectory = Join-Path $repositoryRoot "artifacts\signing\$versionTag"
$manifestPath = Join-Path $repositoryRoot 'JxrHdr.App\Package.appxmanifest'
$appProject = Join-Path $repositoryRoot 'JxrHdr.App\JxrHdr.App.csproj'
$cliProject = Join-Path $repositoryRoot 'JxrHdr.Cli\JxrHdr.Cli.csproj'
$testProject = Join-Path $repositoryRoot 'JxrHdr.Tests\JxrHdr.Tests.csproj'
$msixBuildDirectory = Join-Path $releaseDirectory 'msix-build'

[xml]$manifest = Get-Content -LiteralPath $manifestPath -Raw
if ($manifest.Package.Identity.Version -ne $packageVersion) {
    throw "Package.appxmanifest 的版本为 $($manifest.Package.Identity.Version)，但当前发布标签要求 $packageVersion。"
}

New-Item -ItemType Directory -Path $releaseDirectory -Force | Out-Null
New-Item -ItemType Directory -Path $signingDirectory -Force | Out-Null

dotnet restore .\JxrHdr.slnx --locked-mode --nologo
if ($LASTEXITCODE -ne 0) { throw 'NuGet 还原失败。' }

# Hosted runners do not necessarily include the Windows x64 runtime pack in the
# SDK installation. Restore it into this repository's local package cache.
dotnet restore $appProject --runtime win-x64 --nologo
if ($LASTEXITCODE -ne 0) { throw 'WinUI win-x64 运行时还原失败。' }

dotnet build $appProject --configuration Release --no-restore --nologo -v:minimal -p:Platform=x64
if ($LASTEXITCODE -ne 0) { throw 'WinUI Release 构建失败。' }

dotnet build $cliProject --configuration Release --no-restore --nologo -v:minimal
if ($LASTEXITCODE -ne 0) { throw 'CLI Release 构建失败。' }

if (-not $SkipTests) {
    dotnet test $testProject --configuration Release --no-restore --nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { throw '核心测试失败。' }
}

New-Item -ItemType Directory -Path $msixBuildDirectory -Force | Out-Null
$msixBuildDirectoryArgument = "$msixBuildDirectory\"
dotnet build $appProject --configuration Release --no-restore --nologo -v:minimal `
    -p:Platform=x64 `
    -p:GenerateAppxPackageOnBuild=true `
    -p:UapAppxPackageBuildMode=SideloadOnly `
    -p:AppxBundle=Never `
    -p:AppxPackageSigningEnabled=false `
    -p:AppxSymbolPackageEnabled=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    "-p:AppxPackageDir=$msixBuildDirectoryArgument"
if ($LASTEXITCODE -ne 0) { throw 'WinUI 自包含 MSIX 生成失败。' }

$certificatePfx = Join-Path $signingDirectory "JxrHdr-$versionTag-x64.pfx"
$certificateCer = [System.IO.Path]::ChangeExtension($certificatePfx, '.cer')
winapp cert generate --manifest $manifestPath --output $certificatePfx --password 'jxrhdr-release' --valid-days 3650 --export-cer --if-exists overwrite --quiet
if ($LASTEXITCODE -ne 0) { throw '发布证书生成失败。' }

$builtMsix = @(Get-ChildItem -LiteralPath $msixBuildDirectory -File -Recurse -Filter '*.msix')
if ($builtMsix.Count -ne 1) {
    throw "应生成唯一的 MSIX，实际找到 $($builtMsix.Count) 个。"
}

$msixPath = Join-Path $releaseDirectory "JxrHdr-$versionTag-x64.msix"
Copy-Item -LiteralPath $builtMsix[0].FullName -Destination $msixPath -Force
winapp sign $msixPath $certificatePfx --password 'jxrhdr-release' --quiet
if ($LASTEXITCODE -ne 0) { throw 'MSIX 签名失败。' }

$signature = Get-AuthenticodeSignature -LiteralPath $msixPath
if (-not $signature.SignerCertificate -or $signature.SignerCertificate.Subject -ne 'CN=Stephan Xu') {
    throw 'MSIX 签名证书与清单中的发行者不匹配。'
}

$msixArchive = [System.IO.Compression.ZipFile]::OpenRead($msixPath)
try {
    $hasWindowsAppRuntime = @($msixArchive.Entries | Where-Object FullName -match 'WindowsAppRuntime').Count -gt 0
    if (-not $hasWindowsAppRuntime) {
        throw 'MSIX 未包含 Windows App SDK 运行时，不能作为自包含安装包发布。'
    }
}
finally {
    $msixArchive.Dispose()
}

$installerStage = Join-Path $releaseDirectory 'installer'
New-Item -ItemType Directory -Path $installerStage -Force | Out-Null
Copy-Item -LiteralPath $msixPath -Destination $installerStage -Force
Copy-Item -LiteralPath $certificateCer -Destination (Join-Path $installerStage (Split-Path -Leaf $certificateCer)) -Force
Copy-Item -LiteralPath (Join-Path $repositoryRoot 'scripts\Install-JxrHdr.ps1') -Destination $installerStage -Force
@"
JXR HDR $versionTag — x64 安装说明

1. 保持本目录中的 .msix、.cer 和 Install-JxrHdr.ps1 在一起。
2. 在 PowerShell 中运行：
   powershell -ExecutionPolicy Bypass -File .\Install-JxrHdr.ps1
3. 安装后从开始菜单启动“JXR HDR”。

本版本使用 Stephan Xu 的自签名证书。安装脚本只将该公钥证书导入当前用户的 TrustedPeople 存储；不需要管理员权限。
"@ | Set-Content -LiteralPath (Join-Path $installerStage 'INSTALL.txt') -Encoding utf8

$installerZip = Join-Path $releaseDirectory "JxrHdr-$versionTag-x64-installer.zip"
Compress-Archive -Path (Join-Path $installerStage '*') -DestinationPath $installerZip -Force

$cliStage = Join-Path $releaseDirectory 'cli-portable'
New-Item -ItemType Directory -Path $cliStage -Force | Out-Null
dotnet restore $cliProject --runtime win-x64 --nologo
if ($LASTEXITCODE -ne 0) { throw 'CLI win-x64 运行时还原失败。' }
dotnet publish $cliProject --configuration Release --runtime win-x64 --self-contained true --no-restore --output $cliStage -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true --nologo -v:minimal
if ($LASTEXITCODE -ne 0) { throw 'CLI 便携版发布失败。' }

$cliExecutable = Join-Path $cliStage 'jxrhdr.exe'
if (-not (Test-Path -LiteralPath $cliExecutable)) {
    throw "未找到 CLI 可执行文件：$cliExecutable"
}

& $cliExecutable --help
if ($LASTEXITCODE -ne 0) { throw 'CLI 便携版自检失败。' }

$cliZip = Join-Path $releaseDirectory "jxrhdr-$versionTag-x64-portable.zip"
Compress-Archive -Path (Join-Path $cliStage '*') -DestinationPath $cliZip -Force

Copy-Item -LiteralPath $certificateCer -Destination (Join-Path $releaseDirectory "JxrHdr-$versionTag-x64.cer") -Force
@"
# JXR HDR $versionTag

本版本提供：

- `JxrHdr-$versionTag-x64-installer.zip`：自包含的 WinUI MSIX 图形界面安装包。
- `jxrhdr-$versionTag-x64-portable.zip`：不需要额外 .NET 运行时的 CLI 便携版。
- `JxrHdr-$versionTag-x64.cer`：MSIX 的自签名公钥证书；安装脚本会自动使用它。

MSIX 是自包含的，包含 Windows App SDK 运行时。该证书仅用于本项目的小范围分发；请仅在确认下载来自本 GitHub Release 时导入它。
"@ | Set-Content -LiteralPath (Join-Path $releaseDirectory 'RELEASE_NOTES.md') -Encoding utf8

$hashPath = Join-Path $releaseDirectory 'SHA256SUMS.txt'
Get-ChildItem -LiteralPath $releaseDirectory -File |
    Where-Object Name -ne 'SHA256SUMS.txt' |
    Sort-Object Name |
    ForEach-Object {
        $hash = Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256
        "$($hash.Hash.ToLowerInvariant())  $($_.Name)"
    } | Set-Content -LiteralPath $hashPath -Encoding ascii

Get-ChildItem -LiteralPath $releaseDirectory -File | Select-Object Name, Length
