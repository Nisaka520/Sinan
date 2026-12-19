# 枢径 RouteDeck · 离线交互预览

## 打开

- 双击 RouteDeck.html，或双击源码的 src/index.html。两者均可直接运行，不需要 npm、服务器或联网。
- 在 Windows x64 上完整解压桌面包，双击 RouteDeck.exe。依赖已安装的 .NET Framework 4.8 和 WebView2 运行时。此测试构建未签名。程序与运行库放在同一目录。
- 两个入口使用同一套页面。浏览器中的窗口按钮和托盘为模拟操作。Windows 版支持实际的窗口控制、边缘缩放和托盘，默认关闭退出，按本次会话设置可关闭到托盘。双击托盘图标恢复，右键完全退出。

## 建议演练顺序

1. 按 Alt+1 预览主路由直连，或按 Alt+2 预览小主机分流。已配置的方案不能重复提交。
2. 检查旧值、新值、DNS 顺序和不变的 IPv6，按 Enter 模拟写入。20 秒内保留，随后用顶部按钮恢复一次。再次切换可用 Esc 撤销，或等待倒计时结束。
3. 选择断网、DNS 部分写入或外部出口超时，比较核验状态和默认焦点。超时不会阻止保留，出口只代表示例请求。
4. 选择网卡消失场景，或在倒计时中勾选撤销时网卡离线再撤销。失败后所有切换被锁定，可查阅 JSON 和离线命令，随后模拟重连并重试恢复。
5. 用网卡框切换 DHCP、虚拟网卡、VPN，或选择多默认网关场景，验证写入禁用说明。顶栏可切到只读视图。Ctrl+R 刷新，Ctrl+Shift+T 模拟探测。部分浏览器会保留快捷键，可改用界面按钮。
6. 设备拓扑、共享策略、进程分流、实时流量为结构预览。运维日志显示本次会话内的事件，默认不导出。

## 数据和边界

本机只读探测也使用示例数据，不枚举真实网卡。所有网关、DNS、出口和在线数均为模拟值。没有外网探测、提权、命令执行、代理进程或远端连接。离线命令针对文档网卡，仅供检查文本，不应粘贴到真实系统执行。恢复证据只在点击复制后写入剪贴板。桌面宿主只接收窗口和托盘消息。

计时与快照在当前页面内，托盘不承担恢复职责。完全退出或重新加载会丢弃状态。WebView2 运行时使用本地 RouteDeckPreview 配置目录。此版本不能恢复实际网络配置。

## 源码与验证

- src/index.html、styles.css、model.js、app.js 分别负责入口、设计变量和布局、演练状态、交互与视图。desktop/RouteDeck.cs 是 Windows 宿主。
- scripts/bundle.ps1 将前端内联到 dist/RouteDeck.html。scripts/desktop.ps1 从本地文件生成 Windows x64 包，使用系统 Framework64 的 C# 编译器。无需下载组件。vendor/webview2 包含 Microsoft.Web.WebView2 1.0.2903.40 的必要组件及 LICENSE、NOTICE。
- Node.js 24 可选执行 node --test tests/model.test.js。浏览器测试需已安装 Python、Playwright 和 Edge，执行 python tests/browser.py --real 可按实际时长验证。测试用替身接收剪贴板文本，不覆盖用户剪贴板。
- 对导出的桌面程序传入 --self-test 可测试窗口内渲染、切换、撤销、托盘隐藏与还原。返回码 0 为通过。
- 托盘图标可由本地 SVG 和 scripts/icon.py 重建，现成 ICO 已包含在源码中。
