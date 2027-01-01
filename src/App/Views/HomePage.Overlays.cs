using Microsoft.Maui.Controls;
using ProjectLadder.Core;

namespace ProjectLadder.App.Views;

/// <summary>
/// 统一页面级浮层管理：任何弹窗都覆盖在“当前最顶层的 ContentPage”上（而不是固定主页或局部容器）。
/// 原理：临时把当前可见 Page 的 Content 包装进一个 Grid { 原内容, 浮层 }，关闭时还原原 Content。
/// 这样：① 从编辑页/子页打开的弹窗不会被上层页面盖住；② 任何情况下都是整页浮层、绝不嵌入卡片内部。
/// </summary>
public partial class HomePage
{
    private Page? _overlayOwnerPage;
    private View? _overlayOriginalContent;
    private Layout? _overlayTempContainer;

    /// <summary>获取当前最顶层的可见 ContentPage。</summary>
    private Page CurrentTopPage()
    {
        if (Navigation?.NavigationStack is { Count: > 0 } stack)
            return stack[^1];
        return this;
    }

    /// <summary>把弹窗覆盖层（含半透明遮罩）显示在当前最顶层页面之上。</summary>
    private void PresentPageOverlay(VisualElement popupOverlay, bool fadeIn = true)
    {
        // 若已有临时浮层容器（例如弹窗叠弹窗），直接作为兄弟节点叠放即可
        var page = CurrentTopPage();
        if (page is ContentPage cp)
        {
            if (ReferenceEquals(_overlayOwnerPage, cp) && _overlayTempContainer is not null)
            {
                _overlayTempContainer.Children.Add(popupOverlay);
                if (fadeIn) UiKit.Fade(popupOverlay, 1, 160);
                return;
            }

            // 先把原内容从 Page.Content 摘出来，放进临时 Grid
            var original = cp.Content;
            var wrapper = new Grid();
            cp.Content = wrapper; // 先解绑原内容，再重挂载
            if (original is not null) wrapper.Children.Add(original);
            wrapper.Children.Add(popupOverlay);

            _overlayOwnerPage = cp;
            _overlayOriginalContent = original;
            _overlayTempContainer = wrapper;

            if (fadeIn) UiKit.Fade(popupOverlay, 1, 160);
        }
        else
        {
            // 兜底
            _page.Children.Add(popupOverlay);
            if (fadeIn) UiKit.Fade(popupOverlay, 1, 160);
        }
    }

    /// <summary>移除一个浮层控件；当所有临时浮层都关闭后，把原 Page.Content 还原。</summary>
    private void DismissPageOverlay(VisualElement popupOverlay)
    {
        if (popupOverlay.Parent is Layout parent)
            parent.Children.Remove(popupOverlay);

        if (_overlayOwnerPage is ContentPage cp && _overlayTempContainer is not null
            && _overlayTempContainer.Children.Count == 0)
        {
            cp.Content = _overlayOriginalContent;
            _overlayTempContainer = null;
            _overlayOriginalContent = null;
            _overlayOwnerPage = null;
        }
    }

    /// <summary>在异步按钮处理器中安全执行 UI 构建：异常不再被静默吞掉，而是弹窗提示用户。</summary>
    private async Task SafeUiAsync(Func<Task> work, string context)
    {
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            try
            {
                await CurrentTopPage().DisplayAlert($"{context}：遇到问题", $"{ex.GetType().Name}: {ex.Message}", "知道了");
            }
            catch
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
    }

    private void SafeUi(Action work, string context)
    {
        try { work(); }
        catch (Exception ex)
        {
            try { CurrentTopPage().DisplayAlert($"{context}：遇到问题", $"{ex.GetType().Name}: {ex.Message}", "知道了"); }
            catch { }
        }
    }
}
