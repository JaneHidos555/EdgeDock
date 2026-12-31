# 代码签名说明 / Code signing

[Portside v2.18.2](https://github.com/JaneHidos555/EdgeDock/releases/tag/v2.18.2) 的两个 Windows 便携包中的 `Portside.exe` 和兼容程序 `EdgeDock.exe` 均未使用 Authenticode 签名。Windows 可能显示“未知发布者”。

请从 [GitHub Releases](https://github.com/JaneHidos555/EdgeDock/releases) 下载。解压前可以在下载目录运行以下 PowerShell 命令，将结果与发布页同名 ZIP 旁的 SHA-256 逐一比对。如果不一致，请勿运行。

```powershell
Get-FileHash -Algorithm SHA256 -Path .\Portside-*-portable.zip
```

校验值可帮助确认下载文件与发布附件一致，无法验证发布者身份。

## English

The executables in both Windows portable packages for v2.18.2 are unsigned. Windows may show “Unknown publisher”.

Download from [GitHub Releases](https://github.com/JaneHidos555/EdgeDock/releases). Before extracting, run the PowerShell command above in your download folder. Compare each SHA-256 hash with the matching ZIP on the release page. Do not run a mismatched file. A matching hash confirms file integrity but cannot establish publisher identity.











