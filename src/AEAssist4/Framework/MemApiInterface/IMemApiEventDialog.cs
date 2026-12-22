namespace AEAssist4.Framework.MemApi;

/// <summary>识别并回答由场景交互弹出的确认框（SelectYesno）；与交互无关的确认框一律不碰。</summary>
public interface IMemApiEventDialog
{
    /// <summary>记下当前已经打开的确认框；它们与接下来的交互无关，之后不再识别。每次交互前调用。</summary>
    void IgnoreOpenDialogs();

    /// <summary>角色正被场景事件占用，且有一个由此弹出的确认框等待回答。</summary>
    bool IsOpen();

    /// <summary>回答该确认框；点击已提交时返回 true，框是否关闭须另行用 <see cref="IsOpen"/> 确认。</summary>
    bool TryAnswer(bool accept);
}
