# 司南下载文件验签

司南使用 GitHub Actions 和 Sigstore 为已发布文件的 SHA-256 摘要签名。验签通过表示文件内容与本仓库签名确认的版本一致。原文件无需修改，下载时不必另存签名文件。

## 验证 Windows 控制台

安装 [GitHub CLI](https://cli.github.com/) 并登录后，在下载目录打开 PowerShell，运行以下命令。

```powershell
gh attestation verify .\Sinan-Console-0.34.4-x64.zip --repo Nisaka520/Sinan --signer-workflow Nisaka520/Sinan/.github/workflows/release-signatures.yml --source-ref refs/heads/main --deny-self-hosted-runners --predicate-type https://github.com/Nisaka520/Sinan/attestations/release-integrity/v1
$LASTEXITCODE
```

返回码为 `0` 表示验证通过。验证其他文件时，只替换命令里的 ZIP 路径。例如在解压目录中可以改为 `.\RouteDeck.Console.exe` 或 `.\Setup.ps1`。若验证失败，请先核对路径、网络、登录状态和版本。仍无法验证时，请暂停运行并从[发布页](https://github.com/Nisaka520/Sinan/releases)重新下载。

## 0.36.0 预发布版

验证切换版时，将上方命令的文件名换成 `Sinan-Switch-0.36.0-x64.zip` 或解压后的 `Sinan.Switch.exe`。如需限定本次签名所用的源码提交，在命令末尾加上 `--source-digest 12d31bf1b8e73e8380997a761682c19f69f837e8`。本地单独生成的实机验收包不属于 GitHub 发布附件。

[本次签名任务](https://github.com/Nisaka520/Sinan/actions/runs/50468518482) 核对全部 51 个发布附件，包括本次 10 个。内容相同的文件共用摘要。三组签名覆盖 [49 个发布附件摘要](https://github.com/Nisaka520/Sinan/attestations/83855125)、[199 个归档内容摘要](https://github.com/Nisaka520/Sinan/attestations/83855131) 和 [341 个程序及脚本摘要](https://github.com/Nisaka520/Sinan/attestations/83855137)。已在本机核对三个签名中的摘要清单，原始切换版 ZIP 验签通过，修改后的副本被拒绝。

## 历史签名范围

2026-12-19 对 v0.1.0 至 v0.34.4 共 33 个已发布版本补签。相同内容复用一条摘要。点击下表的记录可查看 GitHub 保存的签名证明。

| 签名记录 | 摘要数 | 范围 |
| --- | ---: | --- |
| [发布附件](https://github.com/Nisaka520/Sinan/attestations/83844643) | 41 | 项目上传的完整归档、压缩包、HTML 和校验清单 |
| [归档内容](https://github.com/Nisaka520/Sinan/attestations/83844651) | 198 | 历史包中的 ZIP 和 HTML |
| [程序及脚本](https://github.com/Nisaka520/Sinan/attestations/83844656) | 325 | EXE、DLL、PowerShell、Python、Shell 脚本及 systemd 单元 |

[签名任务](https://github.com/Nisaka520/Sinan/actions/runs/50463086235)按[发布清单](release-sha256.txt)校验原始附件，再读取归档内容。签名确认的是发布文件的完整性。历史版本没有在签名任务中重新构建。GitHub 自动生成的 Source code (zip / tar.gz) 不在这份清单内，源码请下载发布附件中的 Source.zip。

Windows 程序尚无项目的 Authenticode 内嵌签名，系统仍可能提示未知发布者。验签通过也不能保证程序安全。早期 Live、独立救援和保护工具能够修改系统配置。
