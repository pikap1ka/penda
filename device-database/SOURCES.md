# 设备数据库来源说明

[origins.csv](origins.csv) 按原表顺序列出 **554 条记录**。它说明哪些参数能在公开资料中找到对应值。编号可能由多款设备共用，记录数不能用作已验证的设备数量。

| 原表 | 数据行 | 核对结果 |
| --- | ---: | --- |
| [Tablets.txt](Tablets.txt) | 325 | 269 行在 OTD1 找到编号，279 行在 LW1 找到编号。两组有重叠，合计覆盖全部 325 行。66 行带布局，其中 35 行指定了报告长度，31 行只核对量程。 |
| [Passive.txt](Passive.txt) | 227 | 226 行在 OTD2 找到相同编号、量程和报告长度。第 180 行另见 PR5249。174 行在 LW2 找到编号。 |
| [Special.txt](Special.txt) | 2 | 第 1 行依据 Q8W 公开样例识别标准笔。第 2 行对照公开参数，按集合另选布局。 |

## 如何读一行

- `Table` 是不含扩展名的表名。`Row` 在每张表内从 1 开始，只数数据行，跳过空行和以 `#` 开头的注释。例如 `Tablets` 第 1 行对应文件中两行注释之后的第一条设备记录。
- `Model` 沿用项目的品牌和型号。`VIDPID` 每组为 8 位十六进制数，前 4 位是厂商编号，后 4 位是产品编号。多个编号用逗号分隔。
- `OTD`、`Libwacom` 记录至少匹配一个编号的资料版本。`Extra` 指向补充证据或项目判断。空白表示该列未列出匹配依据。
- `Match` 的分数按本行去重后计数。例如「编号 4/4，量程 3/4，固件规则 3/4」表示 4 个编号都出现过，其中 3 个能对上 X、Y 和压力上限，另有 4 个固件标签中的 3 个符合规则。编号和标签分别计数，不能推定每种组合都成立。
- 对有布局的记录，OTD 先按同一编号核对三项量程，原表指定长度时还要同时满足输入报告长度。固件标签再与候选记录的字符串 201 规则逐个比对，忽略大小写。缺少六位数字尾缀的标签补入合成的 `_123456` 做格式检查。libwacom 仅核对编号及同编号下的固件标签，不据此判断压力布局。

## 公开资料版本

基础表使用第一组快照，被动表和特殊表使用第二组。表中链接指向核对过的版本。

| 标记 | 公开目录 | 完整提交号 |
| --- | --- | --- |
| OTD1 | [OpenTabletDriver 设备配置](https://github.com/OpenTabletDriver/OpenTabletDriver/tree/1cad28e3f6bc1616d4f01fbea127b105cddc0bbe/OpenTabletDriver.Configurations/Configurations) | `1cad28e3f6bc1616d4f01fbea127b105cddc0bbe` |
| LW1 | [libwacom 设备描述](https://github.com/linuxwacom/libwacom/tree/598bafeee5077131210f2f96e7a480f69c6061b3/data) | `598bafeee5077131210f2f96e7a480f69c6061b3` |
| OTD2 | [OpenTabletDriver 设备配置](https://github.com/OpenTabletDriver/OpenTabletDriver/tree/d85a311298329c4d14bc34eb51fd9ed96d64e787/OpenTabletDriver.Configurations/Configurations) | `d85a311298329c4d14bc34eb51fd9ed96d64e787` |
| LW2 | [libwacom 设备描述](https://github.com/linuxwacom/libwacom/tree/06e34fbd444346b8a3161e1ce4b7ebc45b8c48b2/data) | `06e34fbd444346b8a3161e1ce4b7ebc45b8c48b2` |

不同版本的参数可能变化。例如 `Tablets` 第 146 行 UGEE M708 V2 的坐标上限 50792 × 30461 与 OTD1 一致，OTD2 列出 50800 × 30480。`Tablets` 第 19 行 GAOMON GM156HD(TP) 的固件标签有 [LW1 记录](https://github.com/linuxwacom/libwacom/blob/598bafeee5077131210f2f96e7a480f69c6061b3/data/gaomon-gm156hdtp.tablet)，原条目也注明产品编号待核。

## 被动表的生成与修改

本版直接使用可编辑的 Passive.txt，无需运行转换工具。历史导入从 OTD2 的 Gaomon、Huion、XP-Pen、UGEE、VEIKK、Wacom 和 XenceLabs 目录读取 309 份 JSON。程序按编号、报文长度和解析类别筛选，将 X、Y、压力上限及固件标签映射到本项目的布局。随后按编号、标签与长度去重，排除冲突，使用项目字段排序。未纳入驱动命令、初始化数据或上游解析器实现。

当前 227 行中，226 行从 OTD2 快照转换，第 180 行另按 PR5249 补入。A50 与 S640 的 9 字节记录已由 OTD2 配置直接生成，取代早期手填值。行号、量程、识别顺序与修改前一致。其余列中的参数匹配只表示核对依据。

[OTD1 的项目声明](https://github.com/OpenTabletDriver/OpenTabletDriver/blob/1cad28e3f6bc1616d4f01fbea127b105cddc0bbe/Directory.Build.props) 列出 InfinityGhost。[OTD2 的项目声明](https://github.com/OpenTabletDriver/OpenTabletDriver/blob/d85a311298329c4d14bc34eb51fd9ed96d64e787/Directory.Build.props) 列出 InfinityGhost 与 X9VoiD。两版包许可标识均为 LGPL-3.0-or-later，仓库根 LICENSE 为 LGPL 第 3 版正文。项目作者列表不等同于逐项权利人清单。

## 补充标记

| 标记 | 记录与证据范围 |
| --- | --- |
| PR5249 | `Passive` 第 180 行 Wacom CTK-6120 的编号、量程和 192 字节长度与 [OpenTabletDriver 提案 #5249](https://github.com/OpenTabletDriver/OpenTabletDriver/pull/5249) 相符。核对时的提案提交为 `ef6c899f830e3d60ad4af558924bb44f7afa1412`。此处列为候选格式。 |
| ISSUE3971 | `Special` 第 1 行 UGEE Q8W 参照 [OpenTabletDriver 议题 #3971](https://github.com/OpenTabletDriver/OpenTabletDriver/issues/3971) 的公开样例。标准笔报告号为 7，长度为 10 字节。量程取自本机描述符，不外推到其他接口。 |
| OTD2-V1 | 第 166、168 行来自 [A50.json](https://github.com/OpenTabletDriver/OpenTabletDriver/blob/d85a311298329c4d14bc34eb51fd9ed96d64e787/OpenTabletDriver.Configurations/Configurations/VEIKK/A50.json) 和 [S640.json](https://github.com/OpenTabletDriver/OpenTabletDriver/blob/d85a311298329c4d14bc34eb51fd9ed96d64e787/OpenTabletDriver.Configurations/Configurations/VEIKK/S640.json)。选取 VeikkV1ReportParser 且输入长度为 9 字节的配置，读取型号、VID/PID、坐标和压力上限，映射为项目布局 L。忽略 A50 的 8 字节候选。未将报文长度解释为报告号，配置未指定 HID 用途页和用途。 |
| PTK670 | `Tablets` 第 269 行 Wacom PTK-670 另有项目 USB 实机测试记录。该记录只支持当时的测试条件，不能据此确认蓝牙或其他型号。 |
| PEN-K | `Special` 第 2 行 Huion GS1563 的编号、三项量程和长度可与 OTD2 核对。项目按笔集合另选 K 布局，字段偏移属于项目判断。 |

## 署名与适用范围

OpenTabletDriver 的资料由该项目贡献者维护，所核对快照的根许可为 LGPL 3.0。libwacom 许可文本中的版权署名为「Copyright © 2011 Red Hat, Inc.」。公开提案、议题样例请按相应项目和贡献者记录追溯。

公开参数能相互印证，不足以确定每行的原始编写者、再分发授权或设备兼容性。分发范围与随附声明见 [NOTICE](NOTICE)、[NOTICE.txt](NOTICE.txt)、[LGPL 3.0](LICENSES/LGPL-3.0.txt) 和 [GPL 3.0](LICENSES/GPL-3.0.txt)。
