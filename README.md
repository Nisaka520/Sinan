# 司南 Sinan

司南是 Windows 上的个人网络管理工具。你可以在主路由直连与小主机分流之间切换，也可以只查看网络拓扑、应用连接和代理路径。

## [1.0.1 正式版下载](https://github.com/Nisaka520/Sinan/releases/tag/v1.0.1)

| 下载 | 适用场景 | 打开方式 |
| --- | --- | --- |
| [**一体化管理中心（推荐）**](https://github.com/Nisaka520/Sinan/releases/download/v1.0.1/Sinan-Switch-1.0.1-x64.zip) | 日常切换静态 IPv4 网关与有序 DNS，支持 IPv4/TLS 多源出口定位、免弹窗直查、小窗出口速览与统一加密备份 | 完整解压，普通权限启动 `RouteDeck.Console.exe` |
| [只读控制台](https://github.com/Nisaka520/Sinan/releases/download/v1.0.1/Sinan-Console-1.0.1-x64.zip) | 查看拓扑、流量、代理分流和应用路径，不修改网关和 DNS | 完整解压，启动 `RouteDeck.Console.exe` |
| [离线体验 HTML](https://github.com/Nisaka520/Sinan/releases/download/v1.0.1/Sinan-1.0.1.html) | 使用内置样本体验界面和故障演练 | 浏览器直接打开，刷新后重置 |
| [独立救援](https://github.com/Nisaka520/Sinan/releases/download/v1.0.1/Sinan-Rescue-1.0.1-x64.zip) | 断网后核对原网卡与现有快照，经确认可尝试恢复 | 用原 Windows 用户运行 `RouteDeck.Rescue.exe` |
| [源码包](https://github.com/Nisaka520/Sinan/releases/download/v1.0.1/Sinan-1.0.1-Source.zip) | 审查与本地编译 1.0.1 | 解压后从包内 README 的构建章节开始 |

Windows x64 程序需要 .NET Framework 4.8，控制台还需 Microsoft Edge WebView2 Runtime。一体化版执行切换时会创建临时恢复任务，切换过程中可能中断代理连接。请预先保留旧工具与[断网自救说明](断网自救.md)。

[SHA-256 清单](https://github.com/Nisaka520/Sinan/releases/download/v1.0.1/SHA256SUMS.txt) · [GitHub 数字签名与验签](https://github.com/Nisaka520/Sinan/blob/main/docs/verification.md) · [全部版本](https://github.com/Nisaka520/Sinan/releases) · [控制台说明](console/使用说明.md)

## 一体化版快速上手

在「总览与切换」点击「查出口与定位」，或在小窗口点击「查出口」，即可直接发起只读查询（免重复确认弹窗）；启用「保留后自动查询」时才需一次授权并在切换成功后自动查询一次，没有定时定位。查询采用原生 IPv4 Socket + TLS 1.2（过滤 AAAA 记录避免双栈撞车），展示中文地区、运营商、命中站点、耗时与智能分流结论（如「已分流 · 国内外双出口」「直连一致」「未分流 · 国际源走直连」「全局代理 · 国内源亦经代理」）。查询站点能看到出口地址。归属地来自站点数据库，可能与机房所在地不同。仅有地址时仍可比较两次请求的出口。

联查小主机后，「当前服务节点」沿策略组的当前选择查看落地节点。多组并存时优先显示顶层手动选择或故障转移链路。延迟取自内核已有记录。旁边另列同一来源地址的 TCP 和 UDP 活跃连接，长连接可能仍由上一个节点承载。共享地址、缺失链路或快照截断会影响统计。点击「隐藏网络地址」可遮住地址、组名和节点名，同时保留地区和运营商。名称只用于当前快照的内存展示，历史与报告不保存名称。

单次和定时网关联查会在原生窗口预填与当前网关匹配的 SSH 身份。优先使用当前网卡保存的身份，其次查找资产库中唯一匹配的在用设备。密码不预填，修改用户名、端口或输入临时密码后不会沿用旧密钥路径。存在匹配免密身份时，可直接点击「一键联查」免重复弹窗；如需更换账户或配置可选的本机 Mihomo 控制口端口与 DPAPI 加密 Bearer Secret（仅限 `127.0.0.1`），点击「联查设置…」。

「代理线路」提供 0–100 线路健康评分与会话内延迟趋势（纯只读观测，仅保存在本机内存，绝不自动改网）。「实时流量 → 应用流量」与「代理线路 → 分流记录」在 3 个固定核心应用之外支持最多 7 个自定义关注应用，并可一键扫描本机活跃 TCP 进程前 12 名点选添加。进程名仅留在 Windows 本机，不发往小主机，开启隐私遮罩时自动显示为「自定义应用 1–7」。

1.0.0 默认使用原生 Windows API（`iphlpapi.dll` + 进程内 CIM）高速读取网卡，实机只读 19 字段对拍一致（约 214 ms vs PowerShell 2122 ms），并保留 `Inspect.ps1` 作为安全兜底。满血一体化版默认精简日常导航，仅保留高频日常入口与「代理线路」三页签，可在「系统设置 → 切换与启动」打开「显示高级草稿与规划页」恢复离线规划页。

「系统设置 → 本机配置」支持当前 Windows 用户 DPAPI 统一配置加密备份与恢复（包含方案、偏好、关注应用与设备资料，不含凭据、密码、控制口密钥、自启项和恢复快照），恢复前预览确认并支持异常回滚。「系统设置 → 版本与更新」提供按需手动只读检查 GitHub 新版本（零后台轮询、零自动下载，严格仓库 tag 链接白名单）及离线 SHA-256 校验本地包。

**唯一主入口是「司南网络管理中心」 `RouteDeck.Console.exe`。** 完整解压一体化包 `Sinan-Switch-1.0.1-x64.zip`，保留全部同目录文件。点击右上角「小窗口」即可在同一个管理中心里使用 380 × 216 的极简双按钮视图（「主路由直连」与「小主机分流」），底部状态条联动显示当前落地节点或出口归属地与耗时（支持「测节点」与「查出口」），点击展开图标返回完整面板。一体化版默认关闭收进系统托盘后台常驻，左键单击托盘图标即可唤回当前窗口。进入「总览与切换 → 本机路径 → 管理方案」保存两条路径，随后可从卡片、小窗口或控制台托盘直接切换。控制台始终保留，切换过程中只需在独立的管理员确认窗和保护窗中操作。

- 同目录的 `Sinan.Switch.exe` 是受 SHA-256 校验的后台执行组件，没有独立主窗或托盘，日常无需打开。WebView2 只提出固定动作，执行组件自行读取本机方案和快照。
- `RouteDeck.Rescue.exe` 是独立离线急救工具。在控制台无法正常恢复时，用原 Windows 用户核对快照。
- 常用方案可在两次检测和最终复核通过后自动保留。可在「系统设置 → 切换与启动」调整自动保留、后台出口查询和登录静默启动。在「运维日志」中查看或清空最近 50 条加密切换历史。
- 同版本的只读控制台与离线 HTML 仅用于查看或演练。

[一体化操作说明](live/切换版.md) · [控制台说明](console/使用说明.md) · [验收记录](验收记录.md)

1.0.1 已通过全量离线回归与源码独立自举。1.0.0 已通过原生接口 19 字段实机只读对拍。0.36.1 已通过实机双向切换与 Windows 正常重启后的恢复验收。1.0.1 未重复该套跨重启实测，物理断电未测。

![司南控制台离线样本](docs/console.png)

## English

[Sinan 1.0.1](https://github.com/Nisaka520/Sinan/releases/tag/v1.0.1) refactors exit IP and geolocation lookup onto native IPv4-bound sockets with strict TLS 1.2 (filtering AAAA records to prevent dual-stack conflicts), expands domestic and international lookup providers (`myip4.ipip.net` / `ip.useragentinfo.com` / `4.ipw.cn` and `api-ipv4.ip.sb` / `ipwho.is/?lang=zh-CN` / `ipinfo.io` / `api4.ipify.org` / `checkip.amazonaws.com`), removes redundant confirmation dialogs on manual clicks, adds Chinese region localization, matched source and latency display, smarter split-routing verdicts, and compact-window exit lookup. Extract the entire Switch archive and open `RouteDeck.Console.exe` as a regular user. Keep the verified companion alongside it. Switching can change the IPv4 gateway and DNS and create a temporary recovery task. Choose the read-only Console ZIP or the offline HTML demo to explore without switching.

This release passed the full offline suite and clean source rebuild. Native 19-field read-only parity was verified on 1.0.0, and the two-way GUI switch and recovery after a normal Windows restart were tested on 0.36.1. Physical power loss remains untested. See [signature verification](https://github.com/Nisaka520/Sinan/blob/main/docs/verification.md) for GitHub attestations. Windows Authenticode signing is pending.

## 版本与许可

项目原名 RouteDeck，0.34.1 起更名为司南。为兼容已有安装和数据，程序文件名继续使用 RouteDeck。历史提交按留存的版本源码重建，提交日期为归档日期。0.13 随 0.14 交付，0.30 至 0.33 随 0.34 交付。各阶段变更见[项目进度](项目进度.md)。

原创内容采用 [GPL-3.0-only](LICENSE)。第三方组件保留原许可，详见 [NOTICE.md](NOTICE.md)。

### 兼容组件

保留早期 Live、离线演练和 Linux Guard 源码，便于旧版用户维护和迁移。独立救援和 Guarded 构建可修改 Windows 网络配置，Linux 保护工具可重启指定服务。

## 使用说明

**先核对代理草稿**。进入「代理分流 → 策略验证」，将对比基准改为「当前方案初始版本」，点「预览保护规则」。确认后只编辑当前草稿，可撤销。ChatGPT.exe、Codex.exe 和 codex-app-server.exe 固定预期为 PROXY。匹配草稿不代表这些应用已通过小主机。已有联查记录可用「对照出口快照」核对。

[隔离验证工具](lab/使用说明.md)可用 Python 在本机回放匿名的两份方案。命令 `python lab/replay.py lab/policy-trial-demo.json --allow-demo` 不调用代理内核，也不建立网络连接。

**先试一次复查**。打开单文件演练，进入「智能运维」，选「相关域名直连」，点击「设为对照」。将场景改为「复查通过」，在「复查对比」里看三项变化。再改为「采样过期」，检查域名出口会显示「缺少数据」。整个演练不访问网络。

Windows 版按本机配置、连接快照和已有网关读数生成 12 项结果。页面不会自动联查、切换网关、修复配置或调用外部模型。「检查本机」只读当前连接和路由，保护基准未匹配时不可用。通过状态限于该项的现有证据。

完整版在「断网保护 → 核对路径与基准」查看当前 IPv4 路径和候选方案。默认静默自检，可在系统设置关闭「仅在异常时提示路径风险」以启用严格基准提醒。只读和离线版的「风险评估」仍在总览。记录保护基准后，控制台在读取配置时核对网卡、网关与 DNS，停用自身的直连入口测试。进入「断网保护 → GPT 连接路径」可手动核对当前连接的下一跳。该检查不建立新连接，无法证明端到端代理覆盖。

「小主机 → 网关联查」仅连接与当前基准一致的单台 IPv4 网关。普通账户手动查询后，可查看资源占用、内核转发状态、服务、Mihomo 出口类型和相关域名的分类计数。页面不提供代理控制或切换。详细依赖和匹配限制见[网关联查说明](console/使用说明.md#网关联查)。

「实时流量」分为网卡速率、应用流量、IPv6 与 UDP、异常趋势。打开离线 HTML，在「IPv6 与 UDP」依次点击「本机示例」「网关示例」可对照两端信息。切到「异常趋势」可用「演练趋势」检查跨网卡、直连与样本缺失。真实版不自动联查。详见[流量与覆盖说明](console/使用说明.md#流量与覆盖)。

「代理线路 → 变更前核对」提供 13 项检查，候选预检再加 2 项。点「固定对照」后可查看状态变化。本机与网关样本分别判断有效期。代理配置的实际变更始终锁定。详见[变更前核对](console/使用说明.md#变更前核对)。

「代理线路」复用单次或定时联查结果。在 HTML 选择「健康中心 → 演示联查」，再进入「代理线路 → 节点 02 → 预检」。按提示在「策略验证」预览保护规则并更新草稿，回到同一候选即可体验 20 秒离线演练。演练只改临时模拟值，不测速、不切换真实节点。详见[线路演练说明](console/使用说明.md#线路切换离线演练)。

「健康中心」将本机路径监测与定时 SSH 分开。两项均默认关闭。前者只读取本机路径和连接，后者需在原生窗口授权。托盘图标随状态改变，可选择开启 Windows 提醒。刷新配置、保存网关方案或完全退出都会停止两项监测。关闭窗口后继续监测需启用「系统设置 → 关闭到托盘」。0.38.1 一体化版默认启用，单击托盘图标即可唤回当前窗口。此前已保存的偏好优先。详见[监测间隔、数据与退出](console/使用说明.md#健康中心)。

「设备资产 → 同步状态」只把已登记资产与当前网卡的邻居缓存比对。列表、拓扑和详情区分近期可达、存在缓存、未知和已过期。已绑定公钥身份的自有云 Linux 资产可在原生窗口确认后单次查询，详见[条件和范围](console/使用说明.md#自有云主机)。

从「设备资产」详情进入「分流方案」，也可以从「代理分流 → 设备」维护关联。更改随分流草稿加密保存。只读和离线版可在「断网保护」页面导出演练报告，所有结果均为模拟。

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

## 切换保护与临时系统任务

在管理员确认切换后，司南通过 Windows 任务计划程序注册临时的 Sinan-Recover-* 任务。SYSTEM 进程必须先独立核对原网卡，失败则不切换。若切换进程异常退出，任务会在取得事务锁后尝试恢复。若发生意外重启，开机触发器延迟 15 秒启动，等待网卡就绪后核对。仅处理创建后 24 小时内仍未确认的切换。保留或完成回退时解除保护并清理任务。

用户救援快照保存在 %LOCALAPPDATA%\RouteDeck\Live。临时机器快照使用机器级 DPAPI，目录 %ProgramFiles%\Sinan Network Recovery 仅允许管理员和 SYSTEM 访问。恢复程序可能缓存在该目录，不能自行启动。自动恢复遇到快照损坏、网卡不匹配、IPv6 默认路由变化、外部路由或不完整的 DNS 列表时会停止写入。请使用原 Windows 用户运行 RouteDeck.Rescue.exe 核对，切勿手动套用其他网卡的快照。

## 出口核对

一体化控制台与[本机验收脚本](scripts/实机验收说明.md)共用出口查询逻辑，通过原生 IPv4 Socket + TLS 1.2（过滤 AAAA 记录）发起单次绑定连接，单站超时 4 秒、支持 `Content-Length` 与 `chunked` 解码。国内侧依次尝试 `myip4.ipip.net`、`ip.useragentinfo.com` 和 `4.ipw.cn`；国际侧依次尝试 `api-ipv4.ip.sb`、`ipwho.is/?lang=zh-CN`、`ipinfo.io`、`api4.ipify.org` 和 `checkip.amazonaws.com`。两侧并行查询，单侧成功后不再访问其备用站。返回地址仅用于本次比较，相同或不同只能反映这两个请求的实际出口。

## 本地构建 1.0.1

在仓库根目录运行下列命令。构建不启动网络管理中心，不改动网卡。仅需要只读版时省略 -WithSwitcher，打包时也省略 --with-switcher。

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
- 打包按白名单取文件。dist/release/1.0.1 中生成新版控制台、开发版、救援版、Linux 保护包、演练版、单文件 HTML、源码包和 SHA256SUMS.txt。不会打包 work、用户目录、旧源码、个人配置或测试记录中的网卡地址。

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
