using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 模拟共享纹理逐帧加载、替换与失效，验证 UI 不复用上一帧借出的句柄；不调用原生 ImGui。
public sealed class HotkeyTextureLifetimeTests
{
    [Theory]
    [InlineData("file")]
    [InlineData("icon")]
    [InlineData("action")]
    public async Task HotkeySettingsReacquireTexturesWithoutChangingTheSession(string source)
    {
        using var directory = new TemporaryDirectory();
        var hotkey = Hotkey(source);
        await using var session = new RotationUiService().CreateSession(
            new(new("package"), new("rotation")), PackageSessionKey.Create("texture-lifetime"),
            directory.Path, new([], [], [hotkey]), new HashSet<string> { "fire" });
        var icons = new FrameIcons();
        var panel = new RotationPanel(null!, null!, null!, new Configuration(), null!, new HotkeyCapture(), icons);

        AssertFrameLifetime(icons, () => panel.ResolveHotkeyIcon(session, hotkey));
        AssertRequest(source, icons.LastRequest);
    }

    [Theory]
    [InlineData("file")]
    [InlineData("icon")]
    [InlineData("action")]
    public void OverlayReacquiresTexturesWithoutRebuildingItsItems(string source)
    {
        var hotkey = Hotkey(source);
        var item = new RotationOverlayRenderer.OverlayItem(
            hotkey.Key, OverlayItemRenderKind.Action, hotkey.LabelKey, hotkey.Binding, isHotkey: true)
        {
            IconFile = hotkey.IconFile,
            IconId = hotkey.IconId,
            IconActionId = hotkey.IconActionId,
            ActionId = hotkey.IconActionId,
        };
        var icons = new FrameIcons();
        var overlay = new RotationOverlayRenderer(null!, null!, null!, icons, null!, null!);

        AssertFrameLifetime(icons, () => overlay.ResolveIcon(item));
        AssertRequest(source, icons.LastRequest);
    }

    [Fact]
    public void CoreContainsTheDockLogoAsPng()
    {
        using var logo = typeof(ResourcePaths).Assembly.GetManifestResourceStream(ResourcePaths.Logo);
        Assert.NotNull(logo);
        Span<byte> signature = stackalloc byte[8];
        logo.ReadExactly(signature);
        Assert.True(signature.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
    }

    [Theory]
    [InlineData("Spells/LB.png", 103, false)]
    [InlineData(@"Spells\Sprint.png", 104, false)]
    [InlineData("spells/potion.png", 20709, true)]
    public void LegacyFileNamesUseGameIconsWithoutLocalFiles(string path, int id, bool hq)
    {
        var icons = new FrameIcons();
        AssertFrameLifetime(icons, () => HotkeyIconResolver.Resolve(icons, path, 0, 0));
        Assert.Equal($"icon:{id}", icons.LastRequest);
        Assert.Equal(hq, icons.LastHq);
    }

    [Theory]
    [InlineData(true, false, 4, 4, 88, 88)]
    [InlineData(false, false, 100, 4, 88, 88)]
    [InlineData(true, true, 488, 8, 128, 128)]
    [InlineData(false, true, 488, 8, 128, 128)]
    public void FramesRecoverAfterLoadingOrEviction(bool enabled, bool active, int x, int y, int width, int height)
    {
        var icons = new FrameIcons();
        var skin = new HotkeyIconSkin(icons);
        AssertFrameLifetime(icons, () => skin.Frame(enabled, active)?.Handle);
        Assert.Equal("ui/uld/IconA_Frame_hr1.tex", icons.LastRequest);
        var frame = Assert.IsType<HotkeyIconSkin.Sprite>(skin.Frame(enabled, active));
        Assert.Equal(new Vector2(x / 852f, y / 288f), frame.Uv0);
        Assert.Equal(new Vector2((x + width) / 852f, (y + height) / 288f), frame.Uv1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FrameRectMapsTheOpaqueAtlasBodyOntoTheCell(bool active)
    {
        var drawMin = new Vector2(100f, 200f);
        var drawMax = new Vector2(164f, 264f);
        var rect = HotkeyIconSkin.FrameRectFor(drawMin, drawMax, active);

        var imageSide = active ? 128f : 88f;
        var bodyMin = active ? new Vector2(18f, 18f) : new Vector2(2f, 0f);
        var bodyMax = active ? new Vector2(110f, 106f) : new Vector2(86f, 84f);
        Vector2 MapToScreen(Vector2 pixel) => rect.Min + (rect.Max - rect.Min) * (pixel / imageSide);

        var mappedMin = MapToScreen(bodyMin);
        var mappedMax = MapToScreen(bodyMax);
        Assert.Equal(drawMin.X, mappedMin.X, 4);
        Assert.Equal(drawMin.Y, mappedMin.Y, 4);
        Assert.Equal(drawMax.X, mappedMax.X, 4);
        Assert.Equal(drawMax.Y, mappedMax.Y, 4);
        // 整张子图含外发光/投影，绘制矩形必须向格子外溢出。
        Assert.True(rect.Min.X < drawMin.X);
        Assert.True(rect.Max.X > drawMax.X);
        Assert.True(rect.Max.Y > drawMax.Y);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void DisabledOrClickBlockedTilesDoNotAcceptClicks(bool enabled, bool clickBlocked, bool interactive)
    {
        Assert.Equal(interactive, HotkeyIconSkin.IsInteractive(enabled, clickBlocked));
        Assert.False(HotkeyIconSkin.IsClickAccepted(pressed: false, enabled, clickBlocked));
        Assert.Equal(interactive, HotkeyIconSkin.IsClickAccepted(pressed: true, enabled, clickBlocked));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ChargePipsRecoverAfterLoadingOrEviction(int charges)
    {
        var icons = new FrameIcons();
        var skin = new HotkeyIconSkin(icons);
        AssertFrameLifetime(icons, () => skin.ChargePip(charges)?.Handle);
        Assert.Equal("ui/uld/IconA_ChargeIcon_hr1.tex", icons.LastRequest);
        var pip = Assert.IsType<HotkeyIconSkin.Sprite>(skin.ChargePip(charges));
        Assert.InRange(pip.Uv0.X, charges / 5f, (charges + 1) / 5f);
        Assert.InRange(pip.Uv1.X, pip.Uv0.X, (charges + 1) / 5f);
        Assert.InRange(pip.Uv1.Y, pip.Uv0.Y, 0.5f);
    }

    [Fact]
    public void UnsupportedChargeCountsDoNotRequestTextures()
    {
        var icons = new FrameIcons();
        var skin = new HotkeyIconSkin(icons);

        Assert.Null(skin.ChargePip(-1));
        Assert.Null(skin.ChargePip(4));
        Assert.Null(icons.LastRequest);
    }

    private static RotationHotkey Hotkey(string source)
        => new("fire", "demo.fire", new(VirtualKeys.VK_J), new(BindingKind.Command, "fire"))
        {
            IconFile = source == "file" ? "test.png" : null,
            IconId = source == "icon" ? 123u : 0u,
            IconActionId = source == "action" ? 3559u : 0u,
        };

    private static void AssertRequest(string source, string? request)
    {
        if (source == "file")
            Assert.Equal("test.png", Path.GetFileName(request));
        else
            Assert.Equal(source == "icon" ? "icon:123" : "action:3559", request);
    }

    private static void AssertFrameLifetime(FrameIcons icons, Func<ImTextureID?> resolve)
    {
        // 首次加载为空，之后两帧的底层资源不同；模拟切页后纹理被回收，再次打开时重新加载。
        foreach (int? handle in new int?[] { null, 101, 102, null, 103 })
        {
            icons.NextFrame(handle);
            Assert.Equal(handle is { } value ? new ImTextureID((nint)value) : (ImTextureID?)null, resolve());
        }
    }

    // 每个绘制帧重新借出 wrap，旧 wrap 在下一帧即失效；调用方没有纹理所有权。
    private sealed class FrameIcons : IMemApiIcon
    {
        public int Frame { get; private set; }
        public bool LastHq { get; private set; }
        public string? LastRequest { get; private set; }
        private IDalamudTextureWrap? _texture;

        public void NextFrame(int? handle)
        {
            Frame++;
            _texture = handle is { } value ? new FrameWrap(this, Frame, value) : null;
        }

        public bool GetActionTexture(uint spellId, out IDalamudTextureWrap? textureWrap)
            => Get($"action:{spellId}", out textureWrap);

        public bool GetIconTexture(int iconId, out IDalamudTextureWrap? textureWrap, bool hq = true)
        {
            LastHq = hq;
            return Get($"icon:{iconId}", out textureWrap);
        }

        public bool TryGetGameTexture(string path, out IDalamudTextureWrap? textureWrap)
            => Get(path, out textureWrap);

        public bool TryGetTexture(string path, out IDalamudTextureWrap? textureWrap)
            => Get(path, out textureWrap);

        public uint GetJobIconIdByJob(byte jobId) => 0;
        public int GetPotionIconId(uint itemId) => 0;

        private bool Get(string request, out IDalamudTextureWrap? textureWrap)
        {
            LastRequest = request;
            textureWrap = _texture;
            return textureWrap is not null;
        }
    }

    // 假句柄仅供比较，不提交给渲染器；读过期 wrap 或释放共享纹理都会使测试失败。
    private sealed class FrameWrap(FrameIcons owner, int frame, int handle) : IDalamudTextureWrap
    {
        public ImTextureID Handle => owner.Frame == frame
            ? new ImTextureID((nint)handle)
            : throw new InvalidOperationException("Texture belongs to an earlier draw frame.");
        public int Width => 40;
        public int Height => 40;
        public Vector2 Size => new(Width, Height);
        public IDalamudTextureWrap CreateWrapSharingLowLevelResource()
            => throw new InvalidOperationException("Frame textures must be reacquired before drawing.");
        public void Dispose() => throw new InvalidOperationException("Borrowed textures are not owned by the renderer.");
    }
}
