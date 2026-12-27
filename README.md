# Project-Ladder

个人自用的跨端待办软件（Android + Windows），依据 `docs/待办软件制作计划报告.md` 分阶段实现。
当前状态：**阶段 1「本地可用 MVP」的共享层与命令行原型已落地**，UI 层与阶段 0 的平台验证尚未开始（详见 `docs/阶段1-进度.md`）。

> 没有电脑 / 想用 Winlator 开发？先看 `docs/无电脑开发方案.md`：结论是**不用 Winlator**，代码在手机原生 Ubuntu 写并跑 Core/Data 测试，MAUI 的 Android APK 与 Windows 包通过 GitHub Actions（`.github/workflows/build.yml`）在云端编译，手机浏览器直接下载安装。

## 仓库结构

```
docs/
  待办软件制作计划报告.md   用户提供的制作基线（只读参考）
  decisions/                 决策记录（ADR）
  阶段1-进度.md              当前阶段状态、测试结果、未决问题
src/
  Core/      领域模型、校验、用例（TaskService）、重复规则、仓储契约  —— 平台无关
  Data/      SQLite 仓储、迁移、回收站、JSON 导出/导入、SQLite 备份/恢复
  Cli/       命令行程序 `ladder`，在共享层之上提供可用的本地 MVP
  Api/       （预留）本机受控 AI 接口，阶段 4
  Sync/      （预留）单后端云同步，阶段 3
tests/
  Core.Tests/   用例层与重复规则单元测试（内存仓储，不依赖 SQLite）
  Data.Tests/   SQLite 持久化、迁移、导入导出、备份恢复测试
```

## 环境要求

- .NET 8 SDK（本机已通过 apt 安装 `dotnet-sdk-8.0`）
- 测试运行：本仓库位于 `/sdcard`（FUSE），其上的 `e_sqlite3.so` 原生库无法被 .NET 加载，
  因此**测试和产物需要放到内部存储**（/tmp）运行：

```bash
# 首次
dotnet restore

# 编译
dotnet build

# 运行测试（产物放 /tmp，避免 /sdcard 上原生 SQLite 库加载失败）
dotnet test --artifacts-path /tmp/ladder-art
# 或使用脚本
bash scripts/test.sh
```

## 使用命令行原型（阶段 1 MVP）

```bash
dotnet build src/Cli -v q
# 直接运行产物（同样建议放 /tmp，见下方说明）
cp -r src/Cli/bin/Debug/net8.0 /tmp/ladder-cli && cd /tmp/ladder-cli
export LADDER_DB=/tmp/ladder.sqlite
dotnet ladder.dll --help
dotnet ladder.dll add "写周报" --imp II --group 工作 --due "2026-12-20 18:00" --remind "2026-12-20 17:30"
dotnet ladder.dll list --today
dotnet ladder.dll done <ID>
dotnet ladder.dll rm <ID>            # 移入回收站（可恢复）
dotnet ladder.dll restore <ID>
dotnet ladder.dll export /tmp/out.json
dotnet ladder.dll import /tmp/out.json --mode merge --dry-run
dotnet ladder.dll backup /tmp/backup.sqlite
dotnet ladder.dll restore-db /tmp/backup.sqlite --yes
```

> 环境说明：/sdcard（FUSE）上的构建产物加载 `e_sqlite3` 会失败（`DllNotFoundException`），
> 所以把输出目录复制到 /tmp 再运行，或 `dotnet publish -o /tmp/ladder-cli`。

## 设计要点

- **所有写入经过校验**：`TaskValidator` + `TaskService`，UI、导入、AI 接口都必须走同一层。
- **日期语义分离**：`StartAt`（计划开始）、`DueAt`（截止）、`RemindAt`（提醒）互不替代；全天任务只存本地 00:00 并按任务时区解释。
- **时间存储**：UTC ISO-8601 + `TimeZoneId`（任务原始时区）；重复规则按任务时区的本地日历计算，跨夏令时保持墙上时间。
- **软删除**：删除先进入回收站（`status = Trashed` + `deletedAt`），30 天后才可清理；同步前不硬删除。
- **四象限**：由 `Importance` 显式映射（I→紧急且重要 …），不依赖日期文字；颜色之外必须有文字/图形标记。
- **重复任务**：支持每日/每周（多选星期）/每月/每年 + 间隔；锚定日期缺失（如每月 31 日落在 2 月）做月末夹取；留了 `repeatSeriesId` 供阶段 2 的“仅本次 / 整个系列”区分。
- **导入导出**：可读 JSON（`FormatVersion = 1`）；导入先预检（错误全部列出）再执行；覆盖导入前自动做 SQLite 备份。
- **数据库**：SQLite + WAL + 外键；`PRAGMA user_version` 顺序迁移，迁移在事务内执行。

## 待用户确认的问题（来自计划报告 §8.7）

1. 是否接受 .NET MAUI 路线？（当前共享层为 net8.0，可在 Android/Windows 的 MAUI 项目直接引用）
2. 首版同步后端选择（WebDAV 为首选，阶段 3 才接）。
3. Android 目标机型和最低系统版本。
4. Windows 最低版本（Win10 1809+ ？）。
5. 是否允许 AI 接口写入（默认只读，写入需令牌与 scope）。
6. 依赖链是否必须硬阻止完成（当前实现：默认抛出 `PredecessorNotDoneException`，可用 `--force` 强制完成）。
