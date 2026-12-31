using Microsoft.Maui.Controls;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>阶段 2：重复任务完成时询问“仅本次 / 整个系列”。</summary>
public partial class HomePage
{
    /// <summary>按范围完成一个任务；返回是否成功（用户取消或前置未完成返回 false）。</summary>
    private async Task<bool> CompleteWithRepeatPromptAsync(string taskId)
    {
        var task = _app.Tasks.Get(taskId);
        if (task is null) return false;

        if (task.RepeatRule is null)
        {
            try
            {
                _app.Tasks.Complete(taskId);
                try { _app.ReminderSync.OnTaskCompleted(taskId); } catch { }
                return true;
            }
            catch (PredecessorNotDoneException)
            {
                await DisplayAlert("等待前置", "前置任务尚未完成。", "知道了");
                return false;
            }
        }

        var choice = await DisplayActionSheet("这是重复任务，要完成哪一次？", "取消", null, "仅本次", "整个系列");
        if (choice is null or "取消") return false;

        try
        {
            if (choice == "仅本次")
            {
                _app.Tasks.CompleteThisOccurrenceOnly(taskId);
                try { _app.ReminderSync.SyncForTask(taskId); } catch { }
            }
            else
            {
                _app.Tasks.CompleteWholeSeries(taskId);
                try { _app.ReminderSync.OnTaskCompleted(taskId); } catch { }
            }
            return true;
        }
        catch (PredecessorNotDoneException)
        {
            await DisplayAlert("等待前置", "前置任务尚未完成。", "知道了");
            return false;
        }
    }

    /// <summary>任务行是否展示“重复”标记。</summary>
    private static string RepeatBadgeText(TaskItem task)
        => task.RepeatRule is null ? string.Empty : "↻";
}
