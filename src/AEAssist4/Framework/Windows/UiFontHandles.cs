using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;

namespace AEAssist4.Framework.Windows;

// 界面用的三套辅助字体：正文字体缩放会发虚，按 18 号（主标题）、13 号（说明/小字）、11 号（英文键位角标）分别烘焙。
// 字体图集由 Dalamud 在后台烘焙，烘焙好之前界面库自动退回缩放绘制；离线模拟器没有字体图集，直接不注册。
internal sealed class UiFontHandles : IDisposable
{
    // 基本拉丁字符：空格到波浪号；以 0 结尾。
    [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "Immutable Dalamud FontAtlas glyph range table; never mutated.")]
    private static readonly ushort[] LatinRange = [0x20, 0x7E, 0];

    private readonly IFontHandle _small;
    private readonly IFontHandle _tiny;
    private readonly IFontHandle _title;

    private UiFontHandles(IFontHandle small, IFontHandle tiny, IFontHandle title)
    {
        _small = small;
        _tiny = tiny;
        _title = title;
        UiFont.UseHandles(small, tiny, title);
    }

    public static UiFontHandles? TryCreate(IUiBuilder uiBuilder)
    {
        var atlas = uiBuilder.FontAtlas;
        if (atlas is null)
            return null;

        var small = atlas.NewDelegateFontHandle(static toolkit =>
            toolkit.OnPreBuild(static build => build.AddDalamudDefaultFont(UiFont.SmallLogicalSize)));
        IFontHandle? tiny = null;
        IFontHandle? title = null;
        try
        {
            tiny = atlas.NewDelegateFontHandle(static toolkit =>
                toolkit.OnPreBuild(static build => build.AddDalamudDefaultFont(UiFont.TinyLogicalSize, LatinRange)));
            title = atlas.NewDelegateFontHandle(static toolkit =>
                toolkit.OnPreBuild(static build => build.AddDalamudDefaultFont(UiFont.TitleLogicalSize)));
            return new UiFontHandles(small, tiny, title);
        }
        catch
        {
            title?.Dispose();
            tiny?.Dispose();
            small.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        UiFont.UseHandles(null, null, null);
        _small.Dispose();
        _tiny.Dispose();
        _title.Dispose();
    }
}
