# 枢径 RouteDeck

个人网络管理中心，包含独立构建的实机版和离线演练版。测试包只在本地交付，未发布到 GitHub 或网站。

| 版本 | 入口 | 能做什么 |
| --- | --- | --- |
| Live 0.3.0 实机测试版 | RouteDeck.Live.exe | 查看网卡与流量、只读查询单台 Linux、导入和加密保存方案、在配置副本上演练中断与恢复、经管理员确认后切换 IPv4 网关和有序 DNS |
| Offline 0.3.0 Windows | RouteDeck.exe | 运行完整演练工作区，独立进程保护模拟配置，支持关闭到托盘 |
| Offline 0.3.0 HTML | RouteDeck.html 或 src/index.html | 浏览器直接打开，全部资源本地加载，页面内计时 |

**实机版可以真实写入 Windows。** 测试只在本机读取状态，写入、异常中断和恢复都使用模拟接口测试。实机变更仍处于未做真实写入验证的阶段。请优先用演练版熟悉流程。首次真实切换要确保能从本机恢复网络，避免影响正在使用的远程连接。

## 使用说明

- [项目进度](项目进度.md) 对照最初的五组产品需求，区分已交付、只做演练和待联调的部分。
- [实机版指南](live/使用说明.md) 说明网卡限制、导入、只读预检与演练、SSH、确认、恢复与本地加密文件。实机版使用独立的 C# WinForms 界面，未开放 WebView 或任意命令接口。没有安装后台服务。
- [演练版指南](desktop/演练说明.md) 覆盖设备拓扑、策略控制、进程分流、流量、诊断、方案文件和 Harness 数据契约。
- [验收记录](验收记录.md) 列出自动测试、实机只读范围和仍需验证的项目。

## 构建

Windows x64，.NET Framework 4.8 和系统 C# 编译器。桌面演练版需要 Microsoft Edge WebView2 Runtime。Windows 交付包未代码签名。各命令从仓库根目录执行。

~~~powershell
.\scripts\bundle.ps1
.\scripts\desktop.ps1
.\scripts\live.ps1
~~~

第一条把演练版内联为单文件。第二条额外编译 WebView2 宿主。第三条单独编译实机程序和模拟测试。实际使用无需 Node、Python、npm 或外网连接。vendor/webview2 中的 SDK 组件来自 Microsoft.Web.WebView2 1.0.2903.40，附原始 LICENSE 与 NOTICE。图标已预生成，修改 assets/mark.svg 后可在装有 Python、Playwright 和 Edge 时运行 scripts/icon.py。

## 验证与打包

~~~powershell
npm.cmd test
.\scripts\verify.ps1 -FullTime
python scripts/package.py
~~~

- npm test 只运行 JavaScript 模型测试，使用 Node.js 24，无第三方 npm 依赖。
- 完整验证另外依赖 Python、Playwright 和 Edge。默认不读取真实网卡。加 -ReadOnly 才会读取真实接口、路由和流量计数器，结果只打印数目和测试状态。可选的本地兼容检查 work\LiveChecks.exe --read-only --verify-import 只解析当前用户 _netapp 目录下旧工具源码的三个常量，不会保存或回显地址。
- -FullTime 会按真实时间等待确认期。浏览器剪贴板测试使用替身。窗口测试用内存网卡，断开的是测试用父进程。模拟测试不会执行生产写入适配器。
- tests/host.py 使用 OpenSSH 的 -G 参数打印测试地址对应的配置，不连接目标。Git sh 通过本地替身执行查询脚本。系统缺少对应客户端或 Git sh 时，会打印跳过原因。测试不依赖用户密钥。
- 打包按白名单取文件。dist/release 中生成两个独立 Windows 压缩包、单文件 HTML、源码包和 SHA256SUMS.txt。不会打包 work、用户目录、旧源码、个人配置或测试记录中的网卡地址。

## 代码地图

| 目录 | 内容 |
| --- | --- |
| live | Windows 只读查询、实机切换事务、内存演练、Linux 单机状态、加密存储、流量计数、管理员确认与回退 |
| desktop | WebView2 宿主、窗口和托盘、演练用独立倒计时 |
| src | 原生 HTML、CSS 与 JavaScript 模型、设备图、分流规则和离线方案 |
| tests | 纯模型、浏览器、Windows 进程和内存接口故障测试 |
| scripts | 本地编译、验证与打包 |

## 仍未接入

Live 可以手动发起固定的 Linux 只读 SSH 查询，需要该客户端已信任的主机身份和可用的公钥登录。尚未连接真实小主机联调。Mihomo 和 sing-box 仅可查看同名服务状态。路由器、云端服务控制、进程规则和代理开关只在演练版做模拟。没有安装本机代理内核，没有 TUN、系统代理改写或外部 AI 请求。名称建议使用本地字符匹配，诊断使用显式规则。Harness 仅能手动导出只读 JSON。本项目暂未授予公开发行许可，第三方组件按随附文件处理。
