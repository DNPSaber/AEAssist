namespace AEAssist4.Framework.MemApi;

/// <summary>使用“返回”并确认其弹窗的 MemApi 接口。</summary>
public interface IMemApiReturn
{
    /// <summary>
    /// 推进一步：使用返回，或确认返回自己的弹窗。每次至多做一步，须节流后重复调用；
    /// 仅在确认已提交时返回 true，读条是否完成须另行观察位置或区域。
    /// </summary>
    bool TryAdvance();
}
