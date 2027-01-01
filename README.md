# Project-Ladder

个人自用的跨端待办软件（Android + Windows），依据 `docs/待办软件制作计划报告.md` 分阶段实现。

**当前状态：阶段 1「本地可用 MVP」与阶段 2「提醒可靠性与日历视图」均已完成并云端编译通过；阶段 3 云同步（WebDAV/坚果云 + GitHub Gist）已接入。**
共享层（Core/Data）、命令行原型 `ladder`、收集箱、跨框架 ViewModel 层、MAUI 双端 UI（玻璃质感深色风 +
侧栏 + 分组图标卡）均已落地；提醒链路（AlarmManager + 开机/启动重建 + 通知去重）、重复任务"仅本次/整个系列"、
月历视图与只读时间轴均已接入。GitHub Actions 三个任务（`test-core` / `build-android` / `build-windows`）
全部成功，APK 通过 NuGet CDN 快速分发。
进度详见 `docs/阶段1-进度.md` 与 `docs/阶段2-进度.md`。

> 最近修复（1.0.56+）：日历点日期改为局部刷新不再跳页；所有弹层/输入框统一不透明实体色；所有弹窗统一挂整页根容器居中弹出。

> 首页按任务所在时区分日展示，优先用截止日期，其次用计划开始日期。点标题编辑，点右侧「•••」移入回收站。误点完成时，切到「已完成」再点勾号即可恢复。

> 没有电脑 / 想用 Winlator 开发？看 `docs/无电脑开发方案.md`：结论是**不用 Winlator**。
> 代码在手机原生 Ubuntu 写并跑 Core/Data 测试，MAUI 的 APK 与 Windows 包通过 GitHub Actions 在云端编译，手机浏览器直接下载安装。

## 仓库结构

```
docs/
  待办软件制作计划报告.md   用户提供的制作基线（只读参考）
  阶段1-进度.md             当前阶段状态、测试结果、云端构建与下载、未决问题
  无电脑开发方案.md         手机 + 云端 Actions 的开发流水线（不用 Winlator）
  decisions/                决策记录（ADR：技术栈、架构评估、收集箱设计）
src/
  Core/        领域模型、校验、用例（TaskService/InboxService）、重复规则、仓储契约、
               平台能力接口（Platform/）、跨框架 ViewModel（ViewModels/）—— 平台无关
  Data/        SQLite 仓储、迁移（v2 收集箱、v3 分组图标）、回收站、JSON 导出/导入、SQLite 备份/恢复
  Cli/         命令行程序 `ladder`（含 capture / inbox 收集箱命令）
  App/         MAUI 双端 UI（net8.0-android + net8.0-windows），纯 C# 构建界面，Supabase 主题
  Api/         （预留）本机受控 AI 接口，阶段 4
  Sync/        （预留）单后端云同步，阶段 3
tests/
  Core.Tests/  用例层、重复规则、收集箱、ViewModel 单元测试（内存仓储，不依赖 SQLite）
  Data.Tests/  SQLite 持久化、迁移、导入导出、备份恢复、收集箱持久化测试
scripts/
  test-proot.sh  手机 proot 本地一键跑全部测试（绕过 VSTest 进程误判）
  proot-test/    极简 xunit 反射运行器（仅手机 proot 用）
.github/workflows/build.yml  云端 CI：测试 + Android APK + Windows 包
```

## 功能一览（阶段 1）

- 任务管理：分组、待办/笔记两种类型、四级重要性（I–IV）、四象限视图、截止/开始/提醒时间分离、纯文本笔记。
- **收集箱**：顶栏「收集」打开抽屉，每行一条，保存后清空并保持打开。关闭抽屉时，未保存的草稿仅在本次页面会话中保留。可将内容转为待办、留作笔记或丢弃。
- 重复任务：每日/每周（多选星期）/每月/每年 + 间隔，跨夏令时保持本地时间，月末夹取；完成重复任务时可选择
  **仅本次**（写实例记录并推进到下一次）或**整个系列**（结束系列）；编辑页提供 MS ToDo 风格重复周期弹层
  （间隔数字 + 单位 + 周几圆钮）。
- **日历视图**：底部导航独立页。月历按任务时区归日、格内显示当日最高重要性色点；选中日列出任务卡片并展示
  只读时间轴（有开始+截止显示区间条，无开始时间显示"未安排开始时间"）。
- **提醒链路**：保存提醒时间 → reminders 表 → AlarmManager 精确闹钟（权限不足自动降级）→ 系统通知
  （标题为任务名、同一任务只通知一次）；App 启动与开机广播自动重建；应用未运行时错过的提醒在下次启动时弹窗提示。
- 回收站：软删除保留 30 天，可恢复或永久删除。
- 导入导出：设置页展示 JSON 合并预检结果，确认后才写入。CLI 另支持覆盖导入和 SQLite 备份恢复。JSON 必须包含 `FormatVersion`、`Groups`、`Tasks`，每条任务和分组须有 `Id`。
- 收集箱入口：顶部「收集」按钮或侧栏「收集箱」条目（显示未整理数量）。
- 主题：Supabase 深色风（`#121212` 底 + `#3ECF8E` 荧光绿），浅色模式同布局换色板。

## 环境要求与本地测试

- .NET 8 SDK（`global.json` 锁定 8.0 波段，`rollForward: latestMinor`）。
- **电脑端 / 云端**：标准命令即可。
  ```bash
  dotnet restore tests/Core.Tests
  dotnet restore tests/Data.Tests
  dotnet test tests/Core.Tests --no-restore
  dotnet test tests/Data.Tests --no-restore
  ```
- **手机 proot（本仓库在 /sdcard）**：`dotnet test` 会因 proot 把 `Process.MainModule` 报成
  `libproot-loader.so` 而误判宿主架构中止；且 /sdcard（FUSE）上 `e_sqlite3.so` 无法加载。
  用一键脚本（产物放 /tmp + 反射运行器 + 指定 ARM64 原生库）：
  ```bash
  DOTNET_ROOT=/usr/lib/dotnet bash scripts/test-proot.sh
  ```

## 云端构建与安装（已验证）

每次 push 到 `main` 自动触发 `.github/workflows/build.yml`，产出两个 Artifacts：
- `project-ladder-android-apk`（约 70MB，Release 调试签名，可直接装手机）
- `project-ladder-windows-x64`（约 86MB，免安装自包含，解压即运行）

**手机下载安装**（需登录 GitHub）：
1. 打开 https://github.com/ahhhhhn0Q932/Project-Ladder/actions
2. 点最新一次绿色 success 的 `build-and-test` 运行记录；
3. 页面底部 **Artifacts** 下载 `project-ladder-android-apk.zip`，解压出 `.apk`，允许未知来源后安装。


### 固定签名（以后可直接覆盖安装）

当前云端构建默认用 Android Debug 签名（每台构建机随机生成，**每次签名不同，无法覆盖安装**）。
配置固定发布签名后，每次构建都会用同一把密钥签名，手机可**直接覆盖更新**：

1. 在电脑/ZeroTermux 生成密钥（只需一次，生成的文件不要放进 `/sdcard/github` 或提交到仓库）：
   ```bash
   bash scripts/gen-android-signing.sh
   ```
2. 按脚本输出的 4 项，在 GitHub 仓库 **Settings → Secrets and variables → Actions** 新建：
   - `ANDROID_KEYSTORE_BASE64`（脚本打印的整行 base64）
   - `ANDROID_KEYSTORE_PASSWORD`
   - `ANDROID_KEY_ALIAS`
   - `ANDROID_KEY_PASSWORD`（通常与 store 密码相同）
3. 之后 push 到 `main` 的构建会自动还原密钥并用 `-p:AndroidKeyStore=true` 签名；未配置 secrets 时自动回退 Debug 签名（不影响构建）。
4. **首次切换到固定签名后，手机上旧版（Debug 签名）需卸载一次**；之后再覆盖安装即可。

## 使用命令行原型

```bash
dotnet build src/Cli -v q
cp -r src/Cli/bin/Debug/net8.0 /tmp/ladder-cli && cd /tmp/ladder-cli   # /sdcard 上原生库加载失败，放 /tmp 运行
export LADDER_DB=/tmp/ladder.sqlite
dotnet ladder.dll --help
dotnet ladder.dll add "写周报" --imp II --group 工作 --due "2026-12-20 18:00" --remind "2026-12-20 17:30"
dotnet ladder.dll list --today
dotnet ladder.dll done <ID>
dotnet ladder.dll rm <ID>            # 移入回收站（可恢复）
dotnet ladder.dll restore <ID>
# 收集箱
dotnet ladder.dll capture "洗澡时的灵感"      # 多行自动拆条，或管道输入
dotnet ladder.dll inbox                       # 查看未整理
dotnet ladder.dll inbox todo <ID> --imp II    # 转正式待办
dotnet ladder.dll inbox keep <ID>             # 留作笔记
dotnet ladder.dll inbox rm <ID>               # 丢弃（进回收站）
# 导入导出 / 备份
dotnet ladder.dll export /tmp/out.json
dotnet ladder.dll import /tmp/out.json --mode merge --dry-run
dotnet ladder.dll backup /tmp/backup.sqlite
dotnet ladder.dll restore-db /tmp/backup.sqlite --yes
```

## 设计要点

- **所有写入经过校验**：`TaskValidator` + `TaskService`/`InboxService`，UI、导入、AI 接口都走同一层。
- **平台红线**：平台 API 只出现在各平台适配实现（`IReminderScheduler`/`INotifier`/`IFilePicker`），ViewModel 只经接口访问。
- **日期语义分离**：`StartAt`/`DueAt`/`RemindAt` 互不替代；全天任务存本地 00:00 按任务时区解释。
- **时间存储**：UTC ISO-8601 + `TimeZoneId`；重复规则按任务时区本地日历计算，跨夏令时保持墙上时间。
- **软删除**：回收站 `status=Trashed` + `deletedAt`，30 天后才可清理；同步前不硬删除。
- **四象限**：由 `Importance` 显式映射，颜色之外必须有文字/图形标记。
- **收集箱**：复用笔记型任务 + `inbox_state` 字段（schema v2），不另建表；普通列表/四象限默认不显示收集中条目。
- **导入导出**：可读 JSON（`FormatVersion=1`），先预检再执行，覆盖前自动 SQLite 备份。
- **数据库**：SQLite + WAL + 外键；`PRAGMA user_version` 顺序迁移（当前 v2），迁移在事务内执行。

## 后续阶段

- ~~阶段 2：重复任务“仅本次/整个系列”、完成实例、月历标点与只读时间轴、提醒调度可靠性~~（✅ 已完成，
  见 `docs/阶段2-进度.md`；余项：跳过实例 UI、权限被撤销跳转系统设置、应用被杀/重启真机验证）。
- 阶段 3：单后端云同步（首选 WebDAV），变更日志 + 墓碑 + 冲突副本。
- 阶段 4：上下文链完善 + 本机受控 AI 接口（默认只读，写入需令牌与 scope）。
- 阶段 5：插件化（能力注册表 + 接口白名单 + 离线加载）。

## 待用户确认的问题（来自计划报告 §8.7）

1. .NET MAUI 路线已采用（共享层 net8.0，Android/Windows 双端）。
2. 首版同步后端选择（WebDAV 为首选，阶段 3 才接）。
3. Android 目标机型和最低系统版本（当前 min API 26 / Android 8.0）。
4. Windows 最低版本（当前 Win10 1809+ / 10.0.17763）。
5. 是否允许 AI 接口写入（默认只读，写入需令牌与 scope）。
6. 依赖链是否必须硬阻止完成（当前默认抛 `PredecessorNotDoneException`，可 `--force` 强制完成）。

## License / 许可证

本项目自加入 LICENSE 起按 [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE) 授权（SPDX: `LicenseRef-MITNC-1.0`）。
普通个人与第三方工具正常使用不受限；Anthropic（Claude 的开发公司）及其关联方/系统不获得使用、抓取或训练本作品的权利。
