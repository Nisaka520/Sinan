# 司南 Sinan

**0.36.1 正式版已通过实机验收。** 新版按网卡 GUID 定位恢复接口，支持显式授权的断网应急直连。GUI 双向保留往返及受保护正常重启恢复均已通过，物理断电未测。

> **[0.36.1 正式版 · Windows 网络切换版](https://github.com/Nisaka520/Sinan/releases/download/v0.36.1/Sinan-Switch-0.36.1-x64.zip)**　[切换与救援说明](live/切换版.md) · [验收范围](验收记录.md)
>
> 解压运行 Sinan.Switch.exe。切换会修改静态 IPv4 网关和 DNS，并注册临时系统恢复任务，可能中断代理。请保留旧工具和离线救援程序。

在一个窗口查看家庭网络拓扑、追踪应用的连接路径、核对代理分流。你也可以用示例设备演练线路故障，看看切换前需要检查什么。

**[下载 Windows x64 控制台](https://github.com/Nisaka520/Sinan/releases/download/v0.36.1/Sinan-Console-0.36.1-x64.zip)** · [离线体验 HTML](https://github.com/Nisaka520/Sinan/releases/download/v0.36.1/Sinan-0.36.1.html) · [校验清单](https://github.com/Nisaka520/Sinan/releases/download/v0.36.1/SHA256SUMS.txt) · [数字签名与验签](https://github.com/Nisaka520/Sinan/blob/main/docs/verification.md) · [全部版本](https://github.com/Nisaka520/Sinan/releases)

![司南网络总览，使用离线演练数据展示当前出口、拓扑、实时流量和最近事件](docs/console.png)

## 开始使用

- **查看自己的网络**　将控制台 ZIP 完整解压，普通权限运行 `RouteDeck.Console.exe`。需要 .NET Framework 4.8 和 Microsoft Edge WebView2 Runtime。控制台读取真实网卡，无法改写系统网关和 DNS。
- **先看界面**　下载并打开 `Sinan-0.36.1.html`。浏览器仅使用内置样本，刷新后重置。
- **核对下载**　在 PowerShell 运行 `Get-FileHash .\Sinan-Console-0.36.1-x64.zip`，将 SHA-256 与校验清单对照。可按上方验签指南核对 GitHub Actions 签名。Windows 程序尚无项目的 Authenticode 内嵌签名。

独立救援、Linux 保护工具和早期 Live 版本能更改系统配置。体验界面只需下载上面的 HTML。详见[控制台说明](console/使用说明.md)和[验收记录](验收记录.md)。

## English

The [0.36.1 release](https://github.com/Nisaka520/Sinan/releases/tag/v0.36.1) can change the IPv4 gateway and DNS and register a temporary recovery task. Version 0.36.1 passed a two-way GUI switch and recovery after a normal Windows restart. Physical power loss remains untested.

Sinan is a personal network dashboard for Windows. Explore device topology, check how applications reach the network, and rehearse outages using sample data. Extract the x64 console ZIP and run `RouteDeck.Console.exe` with .NET Framework 4.8 and the Edge WebView2 Runtime. The console reads network settings without changing the gateway or DNS. The standalone HTML demo runs offline. The interface is in Chinese. [Verify release signatures](https://github.com/Nisaka520/Sinan/blob/main/docs/verification.md) with GitHub CLI. Windows Authenticode signing is pending. The separate recovery tools and early Live builds can modify system settings.

## 版本与许可

项目原名 RouteDeck，0.34.1 起更名为司南。为兼容已有安装和数据，程序文件名继续使用 RouteDeck。历史提交按留存的版本源码重建，提交日期为归档日期。0.13 随 0.14 交付，0.30 至 0.33 随 0.34 交付。各阶段变更见[项目进度](项目进度.md)。

原创内容采用 [GPL-3.0-only](LICENSE)。第三方组件保留原许可，详见 [NOTICE.md](NOTICE.md)。

## 组件对照


| 版本 | 入口 | 能做什么 |
| --- | --- | --- |
| Switch 0.36.1 正式版 | Sinan.Switch.exe | 切换 IPv4 网关及 DNS、应急直连、核对出口、独立保护和手动快照恢复。 |
| Console 0.36.1 Windows | RouteDeck.Console.exe | WebView2 控制台，支持策略验证、智能运维、复查对比、健康中心、托盘告警、设备状态与拓扑、云主机查询、网关联查、策略组与应用双向查询、代理线路预检、变更前核对、分流试算、按应用查看流量、IPv6 与 UDP 诊断、异常趋势与断网保护。禁止改网。 |
| Console 0.36.1 HTML | Sinan-0.36.1.html | 浏览器预览十三个页面、八台示例设备、三套示例分流方案和五种失联演练。仅使用内存样本。 |
| Live 0.6.0 开发保护版 | RouteDeck.Live.exe | 网卡、流量、SSH、入口检测、加密方案、演练与预检。编译时禁用真实改网。 |
| Rescue 0.6.0 独立救援 | RouteDeck.Rescue.exe | 断网时读取现有快照，核对网卡后经管理员确认恢复原 IPv4 网关和有序 DNS。 |
| Linux Guard 0.5.0 | routedeck_guard.py | 小主机计时保护程序。支持对真实内核复验磁盘快照和恢复。实机部署使用 systemd。 |
| Offline 0.3.0 Windows | RouteDeck.exe | 运行完整演练工作区，独立进程保护模拟配置，支持关闭到托盘 |
| Offline 0.3.0 HTML | RouteDeck.html 或 src/index.html | 浏览器直接打开，全部资源本地加载，页面内计时 |

**切换版、独立救援和可选的 Guarded 构建可以真实写入 Windows，Linux 组件可以真实重启指定服务。** 常规测试使用模拟网卡。实机验收范围见[验收记录](验收记录.md)。

从 0.34.1 起，RouteDeck 更名为司南（Sinan）。已有安装、加密数据和报告格式沿用原有标识，旧版文件无需改名。

## 使用说明

**先核对代理草稿**。进入「代理分流 → 策略验证」，将对比基准改为「当前方案初始版本」，点「预览保护规则」。确认后只编辑当前草稿，可撤销。ChatGPT.exe、Codex.exe 和 codex-app-server.exe 固定预期为 PROXY。匹配草稿不代表这些应用已通过小主机。已有联查记录可用「对照出口快照」核对。

[隔离验证工具](lab/使用说明.md)可用 Python 在本机回放匿名的两份方案。命令 `python lab/replay.py lab/policy-trial-demo.json --allow-demo` 不调用代理内核，也不建立网络连接。

**先试一次复查**。打开单文件演练，进入「智能运维」，选「相关域名直连」，点击「设为对照」。将场景改为「复查通过」，在「复查对比」里看三项变化。再改为「采样过期」，检查域名出口会显示「缺少数据」。整个演练不访问网络。

Windows 版按本机配置、连接快照和已有网关读数生成 12 项结果。页面不会自动联查、切换网关、修复配置或调用外部模型。「检查本机」只读当前连接和路由，保护基准未匹配时不可用。通过状态限于该项的现有证据。

从「总览与切换 → 风险评估」查看当前 IPv4 路径和候选方案。记录保护基准后，控制台在读取配置时核对网卡、网关与 DNS，停用自身的直连入口测试。进入「断网保护 → GPT 连接路径」可手动核对当前连接的下一跳。该检查不建立新连接，无法证明端到端代理覆盖。

「小主机 → 网关联查」仅连接与当前基准一致的单台 IPv4 网关。普通账户手动查询后，可查看资源占用、内核转发状态、服务、Mihomo 出口类型和相关域名的分类计数。页面不提供代理控制或切换。详细依赖和匹配限制见[网关联查说明](console/使用说明.md#网关联查)。

「实时流量」分为网卡速率、应用流量、IPv6 与 UDP、异常趋势。打开离线 HTML，在「IPv6 与 UDP」依次点击「本机示例」「网关示例」可对照两端信息。切到「异常趋势」可用「演练趋势」检查跨网卡、直连与样本缺失。真实版不自动联查。详见[流量与覆盖说明](console/使用说明.md#流量与覆盖)。

「代理线路 → 变更前核对」提供 13 项检查，候选预检再加 2 项。点「固定对照」后可查看状态变化。本机与网关样本分别判断有效期。实际变更始终锁定。详见[变更前核对](console/使用说明.md#变更前核对)。

「代理线路」复用单次或定时联查结果。在 HTML 选择「健康中心 → 演示联查」，再进入「代理线路 → 节点 02 → 预检」。按提示在「策略验证」预览保护规则并更新草稿，回到同一候选即可体验 20 秒离线演练。演练只改临时模拟值，不测速、不切换真实节点。详见[线路演练说明](console/使用说明.md#线路切换离线演练)。

「健康中心」将本机路径监测与定时 SSH 分开。两项均默认关闭。前者只读取本机路径和连接，后者需在原生窗口授权。托盘图标随状态改变，可选择开启 Windows 提醒。刷新配置、保存网关方案或完全退出都会停止两项监测。后台监测需先开启「系统设置 → 关闭到托盘」再关闭窗口。详见[监测间隔、数据与退出](console/使用说明.md#健康中心)。

「设备资产 → 同步状态」只把已登记资产与当前网卡的邻居缓存比对。列表、拓扑和详情区分近期可达、存在缓存、未知和已过期。已绑定公钥身份的自有云 Linux 资产可在原生窗口确认后单次查询，详见[条件和范围](console/使用说明.md#自有云主机)。

从「设备资产」详情进入「分流方案」，也可以从「代理分流 → 设备」维护关联。更改随分流草稿加密保存。演练报告在「断网保护」页面导出，所有结果均为模拟。

在「系统设置」中选择启动遮罩、关闭到托盘和流量图范围，点击「记住当前设置」确认。Windows 版支持在应用内查看 GPL 全文和第三方许可、核对本地控制台 ZIP 的版本与 SHA-256。版本号取自文件名，校验只说明与清单一致，不核验发布者身份。设置页显示 GitHub 仓库名，软件不会自动联网更新。

首次体验可打开单文件 HTML，进入「代理分流 → 历史」。选择旧版本，预览后恢复到草稿，再点「撤销恢复」。在「批量试算」可下载默认隐藏应用名称的 CSV 或 JSON。演练数据在刷新后重置。

Windows 从 0.11 起使用独立的 linked-history.bin 保存最近 10 个加密版本，包含设备关联。首次加载依次尝试 0.9 至 0.10 的 rule-history.bin、0.8 的 rulesets.bin、0.7 的 rules.bin。确认保存或清理后才建立新文件，旧文件保留且不再同步。恢复只替换编辑内容，保存不会应用代理配置。

- [新版控制台指南](console/使用说明.md) 包含分类建议、加密备份、分流试算、SSH 身份绑定、断网演练和网络访问边界。
- [运维与 Harness 报告说明](console/Harness.md) 列出两份报告的字段和离线校验方法。综合诊断使用 scripts/check_insight.py，本机检查使用 scripts/check_report.py。
- [代理内核校验说明](lab/使用说明.md) 介绍如何导出匿名样本、离线生成两种合成配置，以及单独在已有本地容器环境中检查语法。
- [断网自救](断网自救.md) 说明何时回退、保护范围、服务入口检测及离线恢复操作。
- [Linux 离线保护](linux/离线保护.md) 说明小主机保护程序的部署条件、流程和限制。
- [项目进度](项目进度.md) 对照最初的五组产品需求，区分已交付、只做演练和待联调的部分。
- [实机版指南](live/使用说明.md) 说明网卡限制、导入、只读预检与演练、SSH、确认、恢复与本地加密文件。实机版使用独立的 C# WinForms 界面，未开放 WebView 或任意命令接口。没有安装后台服务。
- [演练版指南](desktop/演练说明.md) 覆盖设备拓扑、策略控制、进程分流、流量、诊断、方案文件和 Harness 数据契约。
- [验收记录](验收记录.md) 列出自动测试、实机只读范围和仍需验证的项目。

## 构建

Windows x64，.NET Framework 4.8 和系统 C# 编译器。新版控制台和桌面演练版需要 Microsoft Edge WebView2 Runtime。设备库使用系统 winsqlite3.dll，无需安装数据库服务。Windows 交付包未代码签名。各命令从仓库根目录执行。

~~~powershell
.\scripts\bundle.ps1
.\scripts\desktop.ps1
.\scripts\live.ps1
.\scripts\console.ps1
~~~

第四条可单独执行，构建 dist/Console/RouteDeck.Console.exe、随附组件、单文件界面样本和隐藏窗口测试程序。控制台不会编译 Windows 网络写入适配器。第三条默认构建上一版开发保护窗口和单独的救援程序。仅在准备隔离实机测试时，才需显式运行 scripts/live.ps1 -EnableWrites 编译 dist/Guarded/RouteDeck.Guarded.exe。此文件不进入开发包，编译不会自动运行。独立救援工具只读取既有快照，不能切换到自定义目标。

第一条把演练版内联为单文件。第二条额外编译 WebView2 宿主。第三条分别编译开发版、独立救援和模拟测试。Windows 基本功能不依赖 Node、Python 或 npm。网关联查的可选密码模式需要系统安装的 Python 和 Paramiko，公钥模式使用 OpenSSH。小主机上的扩展采样需要 Python 3。演练与离线救援无需外网，服务入口检测需要访问所选站点。Linux 组件另需 Python 3 和 systemd。vendor/webview2 中的 SDK 组件来自 Microsoft.Web.WebView2 1.0.2903.40，附原始 LICENSE 与 NOTICE。图标已预生成，修改 assets/mark.svg 后可在装有 Python、Playwright 和 Edge 时运行 scripts/icon.py。

## 0.36.1 临时系统任务

在管理员确认切换后，司南通过 Windows 任务计划程序注册临时的 Sinan-Recover-* 任务。SYSTEM 进程必须先独立核对原网卡，失败则不切换。若切换进程异常退出，任务会在取得事务锁后尝试恢复。若发生意外重启，开机触发器延迟 15 秒启动，等待网卡就绪后核对。仅处理创建后 24 小时内仍未确认的切换。保留或完成回退时解除保护并清理任务。

用户救援快照保存在 %LOCALAPPDATA%\RouteDeck\Live。临时机器快照使用机器级 DPAPI，目录 %ProgramFiles%\Sinan Network Recovery 仅允许管理员和 SYSTEM 访问。恢复程序可能缓存在该目录，不能自行启动。自动恢复遇到快照损坏、网卡不匹配、IPv6 变化、外部路由或不完整的 DNS 列表时会停止写入。请使用原 Windows 用户运行 RouteDeck.Rescue.exe 核对，切勿手动套用其他网卡的快照。

## 出口核对

切换器与[本机验收脚本](scripts/实机验收说明.md)共用出口查询逻辑。国内侧优先使用 [IPIP](https://www.ipip.net/myip.html) 的 IPv4 入口，失败再请求 4.ipw.cn。国际侧先查 [ipify](https://www.ipify.org/)，失败再查 checkip.amazonaws.com。两侧同时查询，单侧成功后不再访问其备用站。返回地址仅用于本次比较，验收报告记录站点与结果。相同或不同只能反映这两个请求的实际出口。

## 0.36.1 切换版的本地构建

在仓库根目录运行下列命令。构建不启动切换器，不改动网卡。仅需要只读版时省略 -WithSwitcher，打包时也省略 --with-switcher。

~~~powershell
.\scripts\desktop.ps1
.\scripts\live.ps1
.\scripts\console.ps1 -WithSwitcher
.\tests\switch.ps1
python tests/switch_ui.py
python scripts/package.py --with-switcher
.\scripts\build-acceptance.ps1 -ReuseSwitchBuild
~~~

## 验证与打包

~~~powershell
npm.cmd test
.\scripts\verify.ps1 -FullTime
python scripts/package.py
.\tests\release.ps1
~~~

- npm test 只运行 JavaScript 模型测试，使用 Node.js 24，无第三方 npm 依赖。
- 完整验证另外依赖 Python、Playwright 和 Edge。默认不读取真实网卡。加 -ReadOnly 才会读取真实接口、路由和流量计数器，结果只打印数目和测试状态。可选的本地兼容检查 work\LiveChecks.exe --read-only --verify-import 只解析当前用户 _netapp 目录下旧工具源码的三个常量，不会保存或回显地址。
- -FullTime 会按真实时间等待确认期。浏览器剪贴板测试使用替身。窗口测试用内存网卡，断开的是测试用父进程。模拟测试不会执行生产写入适配器。
- tests/CatalogChecks.cs 在 work 中创建临时 SQLite 库，测试加密、事务、并发冲突和界面消息。tests/assets_ui.py 用 Edge 离线上下文检查演练版设备流程、图形和遮罩。测试宿主不访问正式设备库。
- tests/insight.test.js 验证快照有效期、路径变化和两端趋势。tests/insight_ui.py 核对六种窗口、场景隔离、复查与固定预览。tests/insight_report.py 验证离线脚本，原生测试对照预览与实际序列化字节。
- tests/ops_ui.py 覆盖设备导入预览、分类采纳、诊断、报告下载和规则片段互转。Windows 测试宿主对临时文件做合并与加密草稿测试。无需安装代理内核。
- tests/policy_trial.test.js 和 tests/trial_panel_ui.py 检查两套草稿的路径、附加预期、匿名导出、容量与撤销。tests/replay_checks.py 独立解析两种格式并模拟双版本容器调用。tests/policy_interop.ps1 使用固定随机种子生成 512 对草稿，交叉核对 JavaScript、Python 与本机构建的 .NET 导出结果。
- tests/profiles_ui.py 在离线浏览器中验证分流方案管理、独立撤销、批量试算与接入风险提示。原生测试用临时加密文件检查旧草稿迁移、冲突保护和满容量重载。
- tests/journal_ui.py 覆盖历史预览、恢复、撤销、保留上限、清理与文件下载。tests/lab_checks.py 只使用模拟运行器核对内核参数、超时和清理限制，无需 Docker。
- tests/settings_ui.py 核对六组尺寸的设置页操作。tests/release.ps1 在打包后调用本次编译的校验函数检查实际 ZIP，并比对程序集版本和嵌入的两份声明。测试不会加载候选压缩包里的程序。
- tests/safety_ui.py 覆盖保护路径偏离、应用试算、关联转移与恢复、过期引用、演练报告下载和清理。原生测试在临时目录核对旧版本迁移与新文件保护，仅用替身测试连接统计。「GPT 连接路径」只读取本机路由、接口、连接和邻居缓存。
- tests/gateway.py 用本地替身验证 SSH 会话、来源筛选、端口冲突、域名边界、接口错误和大小限制。tests/gateway_ui.py 验证六种尺寸、失效样本和地址遮罩。测试不会登录实际主机。
- tests/coverage.test.js、tests/coverage_ui.py 及原生测试验证按应用流量统计、双来源历史、跨网卡提示、缺失与零值、清除和过期。
- tests/line_review.js 验证预检、核心应用阻断和回退计时。tests/line_safety_ui.py 检查两端样本过期、候选回退条件与固定对照。tests/line_drill_ui.py 拦截演练期间的宿主调用，验证过期、取消、确认和联查中断。tests/proxy_ui.py 覆盖策略组、近期延迟中位数和应用筛选。tests/app_routes.py、tests/gateway.py 与原生 WebView2 测试使用本机替身核对应用归属和匿名格式。
- tests/HealthWatchChecks.cs、tests/GatewayWatchChecks.cs 和 tests/watch_ui.py 验证定时授权、通知限频、托盘、时间线、资源曲线、超时和迟到的结果。网关采样完全使用本机替身。
- tests/presence_ui.py 使用模拟网卡及缓存，检查状态有效期、遮罩和三种图。tests/CloudChecks.cs 和 tests/cloud_ui.py 覆盖资产条件、受保护的目标路由、固定状态格式与单次确认。自动测试没有真实 SSH 登录。
- tests/host.py 使用 OpenSSH 的 -G 参数打印测试地址对应的配置，不连接目标。Git sh 通过本地替身执行查询脚本。系统缺少对应客户端或 Git sh 时，会打印跳过原因。测试不依赖用户密钥。
- Linux 离线故障测试使用 tests/rollback.py，禁止实际服务管理和外部进程。Windows 入口检测使用注入的固定结果。
- 内核实验室的 matrix.py 可批量检查 Mihomo 与 sing-box 的六份合成策略，并逐项输出结果。使用方法见 [代理内核离线校验](lab/使用说明.md)。
- 内核实验室的 traffic_lab.py 可在 Linux 隔离环境验证实际 TCP 与 UDP 分流、DNS 解析，以及上游故障和恢复。
- 源码包的 lab/guard_lab.py 核对磁盘快照和回退。lab/systemd_lab.sh 在独立 systemd 实例中验证正式计时器、服务重启和跨启动恢复。traffic_lab.py 同时支持 Windows 原生回环及 Linux 隔离环境。
- 打包按白名单取文件。dist/release/0.36.1 中生成新版控制台、开发版、救援版、Linux 保护包、演练版、单文件 HTML、源码包和 SHA256SUMS.txt。不会打包 work、用户目录、旧源码、个人配置或测试记录中的网卡地址。

- 0.34 将监测过期提示、事件中心、详细版诊断报告、安装升级和拓扑关系核对合并交付。用 tests/ops34_ui.py 检查离线交互。打包后执行 tests/setup.ps1，在 work 子目录模拟安装、升级、回退与卸载。使用方法见[控制台指南](console/使用说明.md)。

## 代码地图

| 目录 | 内容 |
| --- | --- |
| console | 控制台前端、WebView2 宿主、网络只读查询、本机资产库、独立凭据窗口及浏览器样本 |
| lab | 独立的匿名样本校验工具、使用说明和示例 |
| live | Windows 只读查询、实机切换事务、内存演练、Linux 单机状态、加密存储、流量计数、管理员确认与回退 |
| desktop | WebView2 宿主、窗口和托盘、演练用独立倒计时 |
| src | 原生 HTML、CSS 与 JavaScript 模型、设备图、分流规则和离线方案 |
| tests | 纯模型、浏览器、Windows 进程和内存接口故障测试 |
| scripts | 本地编译、验证与打包 |

## 仍未接入

0.12 的手动网关联查已通过临时密码在授权小主机进行只读验证。0.14 的定时联查、云主机登录和 0.15 的远端代理快照使用模拟数据验证。0.16 已在本机只读核对保护路径、应用归属和 UDP 绑定。网关字节统计和 UDP 分类用替身验证。公钥模式只在本地替身和 OpenSSH 参数展开测试中验证。Mihomo 仅查询本机回环接口，sing-box 只读服务状态。两者均未接入配置下发或启停。控制台的分流草稿不会接管网络。没有安装本机代理内核，没有 TUN、系统代理改写或外部 AI 请求。分类建议和诊断使用本地规则。Harness 仅能手动导出只读 JSON。
