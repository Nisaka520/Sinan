# RouteDeck.Harness/1 只读诊断报告

从控制台「网络诊断 → 脱敏报告」预览并保存 JSON。报告固定为打开预览时的快照，不包含命令、脚本、网络地址、设备名、个人标签、网卡标识、进程名、密钥、文件路径或自由文本。设备数量和配置状态仍可能属于私人信息，请在分享前核对。

## 数据约定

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

## 离线校验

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
