# 司南只读诊断报告

## RouteDeck.Insight/2 详细诊断

在精简报告预览中选择「详细版与建议」。保留 12 项检查，增加 capturedAt、localAt、gatewayAt 三个 UTC 毫秒时间戳。两端未取得有效时间时记 0。summary 按 blocked、review、unknown 和 ok 计数。actions 按检查顺序列出未通过项的 id 和固定建议 step。原生端根据状态重建统计和建议。下方校验器同时支持两种格式，并检查采样时间范围、统计与建议是否一致。详细版不含实时连接、凭据、地址或自由文本。

## RouteDeck.Insight/1 综合诊断

从「智能运维 → 综合诊断」或「复查对比」选择「脱敏报告」。保存的是打开预览时的全量当前状态。原生程序只接受 12 个固定状态值，按固定顺序重建 JSON。顶层仅含 schema、source、readOnly 和 checks。schema 为 RouteDeck.Insight/1，source 为 desktop 或 demo，readOnly 固定为 true。单项仅含 id 和 status。状态含义与下方 Harness 相同。

| 顺序 | id | 判断范围 |
| --- | --- | --- |
| 1 | baseline | 保护路径与最近的监测结果 |
| 2 | recovery | 待处理恢复快照 |
| 3 | adapter | 默认网卡与 IPv4 路由 |
| 4 | dns | 配置和基准顺序 |
| 5 | tcp | IPv4 TCP 目标下一跳 |
| 6 | ipv6 | IPv6 活动、跨网卡与分段路由 |
| 7 | udp | 本机绑定与网关来源级 UDP 分类，状态依据网关出口 |
| 8 | egress | 已选 TCP 的代理、直连、拒绝与未核实记录 |
| 9 | domain | 匹配记录中的 OpenAI 相关域名出口 |
| 10 | service | Mihomo 服务和 IPv4 转发 |
| 11 | resources | 小主机 CPU、内存与根分区 |
| 12 | trend | 近 30 分钟的路径和出口异常 |

~~~powershell
python scripts/check_insight.py .\insight.json
python scripts/check_insight.py .\insight-demo.json --allow-demo
~~~

校验器默认拒绝演练报告。交付目录中可以省略 scripts/。退出码 0 表示 12 项均通过，1 表示需核对或未判断，2 表示拒绝文件，3 表示有受阻项。随附示例含三项需核对，允许演练后预期返回 1。脚本拒绝重复键、顺序错误、额外字段和超过 4096 字节的输入。

报告不含时间、原始计数、路径、地址、对照、建议或日志，仍可能反映设备状态。文件未签名，校验通过只能证明格式符合约定，不能据此确认真实来源、授权执行或宣称模型连通。

## RouteDeck.Harness/1 本机检查

从控制台「智能运维 → 本机检查 → Harness 报告」预览并保存 JSON。报告固定为打开预览时的快照，不包含命令、脚本、网络地址、设备名、个人标签、网卡标识、进程名、密钥、文件路径或自由文本。设备数量和配置状态仍可能属于私人信息，请在分享前核对。

### 数据约定

- schema 固定为 RouteDeck.Harness/1，readOnly 固定为 true。source 为 desktop 或 demo。报告没有签名，来源字段仅为声明。不要据此授权任何真实操作。
- counts 为四个非负整数。active 是在用设备数，archived 是已归档数，connections 是上下级连接与额外双向连接之和，每条边只计一次，isolated 是无连接的在用设备数。设备库不可用时 counts 为 null。
- checks 固定为下表八项，顺序不可变。每项仅包含 id 和 status。状态 ok 表示该项本地检查通过，review 表示需核对，blocked 表示发现阻碍，unknown 表示缺少判断依据。

| id | 检查内容 |
| --- | --- |
| adapter | 是否读到默认接口，以及有无静态切换限制 |
| route | IPv4 活动默认路由是否为一条 |
| dns | 是否有 IPv4 DNS 配置且没有重复条目 |
| plan | 网关与 DNS 顺序是否匹配任一已保存方案 |
| recovery | 是否存在待核对的恢复快照 |
| meter | 是否有可用的本次流量采样 |
| inventory | 本机设备库能否读取 |
| links | 在用设备是否登记了连接 |

### 离线校验

在源码根目录运行以下命令。校验器仅使用 Python 3 标准库，可独立复制到其他目录。使用交付目录中的单独脚本时，将命令中的 scripts/ 去掉。

~~~powershell
python scripts/check_report.py .\report.json
python scripts/check_report.py .\harness-demo.json --allow-demo
~~~

| 退出码 | 含义 |
| --- | --- |
| 0 | 格式有效，八项本地检查均为 ok |
| 1 | 有需核对或未判断项 |
| 2 | 文件不可读、超过 4096 字节、版本或字段错误、统计矛盾，或默认拒绝了示例报告 |
| 3 | 至少一项受阻，优先检查是否有未处理的恢复快照 |

报告只说明配置和本地采样情况。即使返回 0，也不能判断外网可达、模型可以回复或代理出口已切换。校验脚本不发起连接、不执行报告数据、不更改设备或网络。
