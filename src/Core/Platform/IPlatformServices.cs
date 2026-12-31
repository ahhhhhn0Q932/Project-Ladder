namespace ProjectLadder.Core.Platform;

/// <summary>
/// 平台提醒调度契约。Core 只登记提醒数据；何时真正触发由平台适配层实现本接口：
/// Android → AlarmManager（必要时精确闹钟权限 + 开机广播重建）；
/// Windows → 托盘常驻 + 系统 Toast / 登录自启。
/// 实现必须能应对重启、休眠、时区变化、权限被回收后的恢复（阶段 0 验证项）。
/// UI/平台层负责实现并注入；禁止在 ViewModel 里直接调用平台通知 API。
/// </summary>
public interface IReminderScheduler
{
    /// <summary>调度（或更新）一次提醒。返回调度句柄；失败时抛出异常而非静默忽略。</summary>
    string Schedule(Reminder reminder, TaskItem task);

    /// <summary>取消已调度的提醒（任务删除、提醒时间变更、状态变化时调用）。</summary>
    void Cancel(string handle);

    /// <summary>应用启动/开机后重建全部待触发提醒（从 reminders 表读取，逐条重调度）。</summary>
    /// <returns>重建成功的数量。</returns>
    int RebuildAll(IReadOnlyList<Reminder> pendingReminders);
}

/// <summary>通知呈现契约：把触发到的提醒呈现给用户（横幅/铃声/振动交由平台习惯）。</summary>
public interface INotifier
{
    /// <summary>发出一条提醒通知。title/text 为界面文案；taskId 用于点击跳转。</summary>
    void Notify(string taskId, string title, string text);

    /// <summary>撤销已展示的通知（任务被完成/删除时调用）。</summary>
    void Dismiss(string taskId);
}

/// <summary>文件选择契约：导入/导出对话框在桌面端为系统对话框，在 Android 端为 SAF。</summary>
public interface IFilePicker
{
    /// <summary>选择保存位置，返回目标路径；用户取消返回 null。</summary>
    string? PickSavePath(string suggestedFileName, string extension);

    /// <summary>选择要打开的文件，返回路径；用户取消返回 null。</summary>
    string? PickOpenPath(params string[] extensions);

    /// <summary>读取用户选取的 JSON。系统文件提供器可能只提供流，取消时返回 null。</summary>
    Task<string?> PickJsonAsync() => Task.FromResult<string?>(null);
}

public sealed class NullFilePicker : IFilePicker
{
    public string? PickSavePath(string suggestedFileName, string extension) => null;
    public string? PickOpenPath(params string[] extensions) => null;
}

/// <summary>
/// 空实现：CLI 与测试环境使用。提醒只登记不调度，避免无平台环境时崩溃。
/// 平台实现存在时经 LadderApp/UI 注入替换。
/// </summary>
public sealed class NullReminderScheduler : IReminderScheduler
{
    public string Schedule(Reminder reminder, TaskItem task) => reminder.Id;
    public void Cancel(string handle) { }
    public int RebuildAll(IReadOnlyList<Reminder> pendingReminders) => 0;
}

public sealed class NullNotifier : INotifier
{
    public void Notify(string taskId, string title, string text) { }
    public void Dismiss(string taskId) { }
}
