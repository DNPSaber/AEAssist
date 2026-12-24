using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// 图片。一对一替换 <c>ImGui.Image</c>，尺寸走逻辑像素（内部乘 <c>GlobalScale</c>）。
/// </summary>
/// <remarks>
/// 只负责按尺寸画与缩放：纹理句柄由调用点提供（图标来自 <c>IMemApiTextures</c> 之类）。
/// 路径加载、缓存与失败兜底不在这层，否则会把 Dalamud 的纹理服务拖进这个库。
/// </remarks>
public static class UiImage
{
    /// <summary>按逻辑像素的边长画一张正方形图片。</summary>
    public static void Scaled(ImTextureID handle, float logicalSize)
    {
        if (!(logicalSize > 0f) || !float.IsFinite(logicalSize))
            return;
        var size = logicalSize * ImGuiHelpers.GlobalScale;
        ImGui.Image(handle, new Vector2(size, size));
    }
}
