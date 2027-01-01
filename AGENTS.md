# 工程约定（所有在本仓库工作的 AI Agent 必读）

## 视觉设计（最高优先级）
- **动手任何 UI 改动前，必须先完整阅读根目录的 `DESIGN.md`**，严格遵循其中的玻璃质感双主题、语义色键、组件样式、动画工具与第 7 节硬规则。
- `DESIGN.md` 是视觉单一真相来源；若与现有代码不一致（例如 `ThemeColors.Card` 仍是历史半透明值），以 `DESIGN.md` 为准并在改动到对应组件时同步修正代码。
- 三条不可违背的 UI 铁律：
  1. 所有弹层/抽屉/卡片/面板**不透明实色背景**，禁止半透明叠加；
  2. 所有弹窗/确认框/详情卡**挂整页浮层**（统一用 `PresentPageOverlay`），不嵌局部容器；
  3. 所有新增界面**做动画适配**（`UiKit.FadeSlideIn` / `SlideUp` / `Fade` + `UiKit.Pulse` 点击缩放反馈）。

## 开发流水线（手机端为主）
- 代码在手机原生 Ubuntu（dsh-go）里编写，Core/Data 单元测试用 `DOTNET_ROOT=/usr/lib/dotnet bash scripts/test-proot.sh`（产物在 /tmp，避开 `/sdcard` FUSE 无法加载 `e_sqlite3.so` 的限制）。
- MAUI 的 Android APK / Windows 包由 GitHub Actions（`.github/workflows/build.yml`）云端编译；Android 本地编译检查可用 `/tmp/maui-compile-check` 的 real.csproj。
- 进度与决策留档在 `docs/阶段1-进度.md`、`docs/阶段2-进度.md`、`docs/decisions/`，每完成一步追加留档。
- `docs/待办软件制作计划报告.md` 是只读基线，不要修改。

## Git 与素材
- Agent 可直接 `git commit` 与 `git push`（用户已授权）；强推/删远端分支需确认。
- 新增图片/视频素材时同步放 `.nomedia` 防进手机相册（仓库根已有 `.nomedia`）。

## UI 整改遗留（与 DESIGN.md 对齐）
- 点日历日期跳回任务页：已在 `5bfc40b` 改为局部刷新修复；
- 弹窗浮层宿主：已在 `829950c` 统一用 `PresentPageOverlay` 覆盖当前顶层可见页面；
- **仍待清理**：`ThemeColors.Card` / `CardStrong` 等仍为半透明填充（如 `0.68` / `0.055`），需按 `DESIGN.md` 第 2/7 节替换为不透明实色面板；新增代码禁止再用半透明填充。
