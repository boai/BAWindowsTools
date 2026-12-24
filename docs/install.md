# BAWindowsTools 安装指南

本指南适用于 Windows 完整版 **1.0.0-beta.2**（x64 便携版）。应用免费开源，采用 MIT 许可。

## 系统要求

- Windows 11 22H2（build 22621）或更高版本
- x64 架构
- 完整版为**未签名**的便携压缩包，无需安装程序

当前不支持 Windows 10、Windows ARM64。macOS 版本仅用于开发预览，请勿作为日常工具使用。

## 下载

1. 打开 [GitHub Releases](https://github.com/boai/BAWindowsTools/releases)。
2. 下载最新版本的两个文件：
   - `BAWindowsTools-win-x64.zip`：程序本体
   - `SHA256SUMS`：SHA-256 校验和
3. 请只从官方 Releases 下载，不要使用来源不明的第三方镜像。

## 校验 SHA-256

下载完成后建议先校验压缩包，确认文件完整且未被篡改。

Windows PowerShell（在下载目录中执行）：

```powershell
Get-FileHash .\BAWindowsTools-win-x64.zip -Algorithm SHA256
```

将输出的 `Hash` 与 `SHA256SUMS` 中对应行的哈希值比对（忽略大小写）。格式为：

```text
<小写哈希>  BAWindowsTools-win-x64.zip
```

macOS：

```bash
shasum -a 256 BAWindowsTools-win-x64.zip
```

Linux：

```bash
sha256sum BAWindowsTools-win-x64.zip
```

如果哈希不一致，请删除文件后重新下载；不要运行校验失败的程序。

## 运行

1. 将 `BAWindowsTools-win-x64.zip` **完整解压**到任意本地目录，例如 `C:\Tools\BAWindowsTools` 或 `%LOCALAPPDATA%\Programs\BAWindowsTools`。不要直接在压缩包预览窗口中运行。
2. 双击 `BAWindowsTools.App.exe` 启动。
3. 如果出现 SmartScreen 提示“Windows 已保护你的电脑”，点击“更多信息”，再点击“仍要运行”。

出现 SmartScreen 提示是因为当前版本没有代码签名，Windows 无法验证发布者身份。你可以先按上一节核对 SHA-256，确认文件来自官方 Releases 后再运行。

## 数据位置

应用数据统一保存在：

```text
%LOCALAPPDATA%\BAWindowsTools
```

其中包括设置、日志、文件变更记录和隔离区。程序目录本身不保存用户数据，因此升级或替换程序文件不会影响设置。

关于隔离区的磁盘空间：隔离区位于 `%LOCALAPPDATA%\BAWindowsTools\quarantine`。如果被清理的文件与隔离区位于同一磁盘卷，移入隔离区**不会立即释放磁盘空间**，只有隔离区文件被永久删除后才真正释放；如果源文件位于其他磁盘卷，移入隔离区会立即释放源卷空间。

应用内「隔离区」页可查看已隔离文件并恢复到原位置（目标位置已存在同名文件时可选择「恢复并重命名」），也可永久删除单个文件、清理过期项或清空全部；永久删除、清理过期项与清空全部均需二次确认。隔离区默认保留 30 天，可在页面改为 7 / 14 / 30 / 60 / 90 天，过期项会在应用启动时自动永久删除，也可点击「清理过期项」立即清理。

## 更新（当前为 beta）

当前版本提供应用内更新检查，但最后一步需要手动完成：

1. 打开应用内“关于与更新”页面，手动检查更新。
2. 发现新版本后，在应用内下载更新包；应用会校验下载文件的 SHA-256。更新包保存到 `<用户目录>\Downloads\BAWindowsTools Updates\`。
3. 关闭 BAWindowsTools。
4. 解压新版本压缩包，覆盖原程序目录即可。设置、日志等数据在 `%LOCALAPPDATA%\BAWindowsTools`，不受影响。

说明：当前**不支持静默自动替换安装**，需要手动解压覆盖；后续版本会接入更完整的更新流程。Microsoft Store 版本尚未发布，后续将由 Microsoft Store 负责更新。

## 网络行为

- 只有在用户主动点击“检查更新”或“下载更新”时才会联网。
- 不包含遥测，不会自动上传文件或使用数据。

## 卸载

1. 关闭 BAWindowsTools。
2. 如果隔离区中还有需要保留的文件，可在应用内「隔离区」页恢复；若隔离区数据损坏或需绕过应用处理，仍可从 `%LOCALAPPDATA%\BAWindowsTools\quarantine` 手动复制文件。
3. 删除程序目录（解压位置）。
4. 删除 `%LOCALAPPDATA%\BAWindowsTools`，以清除设置、日志、变更记录和隔离区。

注意：删除 `%LOCALAPPDATA%\BAWindowsTools` 会同时永久删除隔离区中尚未复制出来的文件。

## 常见问题

**可以在 Windows 10 上运行吗？**

不可以。当前仅支持 Windows 11 22H2（build 22621）及以上版本的 x64 系统。

**可以在 macOS 或 Linux 上使用吗？**

不能作为正式功能使用。macOS 版本仅用于开发预览，清理、去广告、磁盘等 Windows 相关功能不可用。

**检查更新失败怎么办？**

先确认网络可以访问 GitHub，检查代理、VPN 或防火墙设置后重试。也可以直接打开 GitHub Releases 手动下载新版本。

**杀毒软件报毒或拦截怎么办？**

未签名的便携程序可能被启发式规则误报。请先核对 SHA-256 与官方 Releases 是否一致；如仍不放心，可以从源码自行构建。不建议直接关闭杀毒软件。

**覆盖新版本后需要重新配置吗？**

不需要。设置和日志位于 `%LOCALAPPDATA%\BAWindowsTools`，与程序目录分离。
