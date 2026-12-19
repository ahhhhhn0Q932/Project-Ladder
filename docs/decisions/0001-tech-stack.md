# 0001 技术栈与存储方案（草案，待阶段 0 验证）

- 状态：草案（依据计划报告 §2 的推荐路线，用户尚未逐项确认）
- 日期：2026-12-19

## 决策

1. **应用框架**：计划报告推荐 .NET MAUI（C#），共享层放 `net8.0` 类库，Android 与 Windows 各自用原生控件。
   当前共享层（Core/Data）与 CLI 原型已按此落地；`src/App` 的 MAUI 工程因当前手机环境缺少 MAUI workload 和 Android SDK 未创建。
2. **本地数据库**：SQLite（Microsoft.Data.Sqlite + e_sqlite3），开启外键与 WAL，`PRAGMA user_version` 顺序迁移。
3. **ID**：UUIDv7 格式字符串（时间有序，多端生成不冲突）。
4. **时间**：数据库存 UTC ISO-8601 字符串 + 任务原始时区 `TimeZoneId`；全天任务按任务时区本地 00:00 存储；
   所有日期运算（重复规则、本地日期筛选）都按任务时区进行。
5. **删除**：软删除进回收站（`status = Trashed` + `deletedAt`），30 天后可清理；不直接同步已删记录。
6. **导入导出**：可读 JSON（`FormatVersion = 1`）+ 完整 SQLite 备份；导入先预检，覆盖前自动备份。
7. **提醒**：阶段 1 只登记 `reminders` 表；平台调度（Android AlarmManager + 开机广播、Windows 托盘 + Toast）待阶段 0/2。

## 待验证（阶段 0 退出条件）

- 两端通知权限与提醒在应用关闭/重启后的按时触发。
- Android 后台同步限制、Windows 托盘/自启。
- 时区变更与休眠/断电后的恢复逻辑。
- 同步后端选型：首选 WebDAV（单后端）。
