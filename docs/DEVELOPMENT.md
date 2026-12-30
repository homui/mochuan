# 开发与测试

## 环境

使用 Windows 10 或 11、.NET Framework 4.8 和 PowerShell。脚本调用系统 Framework 目录下的 `csc.exe`，优先选择 64 位目录。使用 C# 5 兼容语法。常规编译不使用 NuGet，不需要股票客户端、Python 或第三方 API 密钥。

在项目根目录执行以下命令。

```powershell
.\src\Build.ps1
.\src\InkBar410.exe
```

`-ExampleCatalog` 强制使用仓库示例，便于对齐持续集成环境。程序入口为 `src/Sheet.cs` 中的 `Program.Main`。如果已有同一实例在运行，再次启动会唤起该实例。测试新程序前可从系统托盘退出旧实例。

## 离线名录

公开源码含 `src/Example-Shares.tsv`，每行是市场编号、点号、六位代码、制表符和名称。普通构建优先嵌入本机的 `src/A-Shares.tsv`，不存在时使用示例。

如需扩充本机名录，可准备有权使用的 UTF-8 TSV 文件。也可以按下面的命令主动请求腾讯全市场列表，检查生成的行数、来源使用条件和示例记录后再复制。

```powershell
.\src\Build.ps1 -Target ExportCatalog
Get-Content .\artifacts\ExportCatalog\A-Shares.tsv -Encoding UTF8 -TotalCount 5
```

确认使用新名录后执行下列命令。若已有本机名录，先自行备份，避免覆盖。

```powershell
Copy-Item -LiteralPath .\artifacts\ExportCatalog\A-Shares.tsv -Destination .\src\A-Shares.tsv -Confirm
.\src\Build.ps1
```

公开发布流程总是从导出的示例版源码构建。请勿提交个人整理的名录及真实自选文件。

## 测试

```powershell
.\src\Build.ps1 -Target Test -ExampleCatalog
```

默认测试采用构造数据和临时目录。WinForms 用例会创建透明测试窗口，请在有图形桌面的 Windows 会话运行。测试输出保存在 `artifacts/Test`。

| 用例 | 覆盖范围 |
| --- | --- |
| FlowTest | 成交额时间对齐、计量单位与异常值 |
| MiniRegression | 行情刷新与排序时一行模式保持所选股 |
| ManualTest | 搜索、手动分组、备份与损坏文件 |
| DisplayTest | 显示偏好、首字母和搜索 |
| QuickAddTest | 多组添加、排序变化及并发保存 |

`.\src\Build.ps1 -Target LiveTest` 运行联网用例，访问真实行情服务并生成测试图片，覆盖五档、成交、历史图、返回与排名。仅在本机按需运行。数据源变动、休市、暂停交易和网络错误都可能影响结果。不要将真实服务响应提交为测试样本。

## 源码地图

| 文件或模块 | 职责 |
| --- | --- |
| `Sheet.cs`、`Draw.cs`、`InkBar.cs` | 主表、托盘、快捷键、显示与窗口取景 |
| `Local.cs`、`LocalSources.cs`、`TongHua.cs` | 本机客户端发现和只读解析 |
| `Manual.cs`、`ManualEditor.cs`、`QuickAdd.cs` | 手动自选、编辑和快捷添加 |
| `Sources.cs`、`Quotes.cs`、`Rapid.cs`、`Live.cs` | 偏好、报价、刷新与异步请求 |
| `Panel.cs`、`Navigation.cs`、`Online.cs`、`Market.cs`、`Flow.cs` | 详情导航、板块、市场与成交额统计 |
| `Chart.cs`、`Series.cs`、`Intraday.cs`、`History.cs`、`Auction.cs` | 图表、分时、历史回看与竞价 |
| `Depth.cs`、`Trades.cs` | 五档盘口与分时成交 |

## 可选的拼音字表重建

仅更新拼音数据时需要。在独立 Python 环境安装 `pypinyin==0.55.0`，进入 `src` 后运行 `python -X utf8 make_initials.py`。检查生成的 `StockSpelling.cs` 和第三方许可声明，重新执行离线测试。
