using System.Drawing;
using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulator.Rendering;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using OpenTK.Graphics.OpenGL4;

namespace AEAssist4.Simulator.Automation;

// 模拟器和 UI 自动化共用的 OpenGL 图标提供器：读取内嵌 Logo 和外部 ACR 自定义 PNG，
// 并为游戏内技能与图标 ID 确定性生成高对比度程序化技能图标，使热键面板截图具备真实可读性。
internal sealed class GlIconProvider : IMemApiIcon, IDisposable
{
    private readonly Dictionary<string, GlTextureWrap> _fileTextures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, GlTextureWrap> _actionTextures = [];
    private readonly Dictionary<int, GlTextureWrap> _iconTextures = [];
    private readonly HashSet<string> _missingPaths = new(StringComparer.OrdinalIgnoreCase);
    // 可选真实图标覆盖目录（文件名 = 动作/图标 id.png），仅用于截图预览；未设置时保持程序化图标。
    private readonly string? _iconOverrideDirectory = Environment.GetEnvironmentVariable("AEASSIST_SIM_ICON_DIR");
    private bool _disposed;

    public bool GetActionTexture(uint spellId, out IDalamudTextureWrap? textureWrap)
    {
        if (spellId == 0)
        {
            textureWrap = null;
            return false;
        }

        if (!_actionTextures.TryGetValue(spellId, out var wrap))
        {
            wrap = TryLoadOverrideIcon($"{spellId}.png")
                ?? CreateProceduralIcon(spellId * 2654435761u ^ 0x9E3779B9u, accentSeed: spellId);
            _actionTextures[spellId] = wrap;
        }

        textureWrap = wrap;
        return true;
    }

    public bool GetIconTexture(int iconId, out IDalamudTextureWrap? textureWrap, bool hq = true)
    {
        if (iconId <= 0)
        {
            textureWrap = null;
            return false;
        }

        if (!_iconTextures.TryGetValue(iconId, out var wrap))
        {
            wrap = TryLoadOverrideIcon($"{iconId}.png")
                ?? CreateProceduralIcon((uint)iconId * 1597334677u ^ 0x517CC1B7u, accentSeed: (uint)iconId);
            _iconTextures[iconId] = wrap;
        }

        textureWrap = wrap;
        return true;
    }

    public bool TryGetLogo(out IDalamudTextureWrap? textureWrap)
        => TryLoadPng(ResourcePaths.Logo, true, out textureWrap);

    public bool TryGetTexture(string path, out IDalamudTextureWrap? textureWrap)
        => TryLoadPng(path, false, out textureWrap);

    private bool TryLoadPng(string path, bool embedded, out IDalamudTextureWrap? textureWrap)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            textureWrap = null;
            return false;
        }

        if (_fileTextures.TryGetValue(path, out var cached))
        {
            textureWrap = cached;
            return true;
        }

        if (_missingPaths.Contains(path) || (!embedded && !File.Exists(path)))
        {
            _missingPaths.Add(path);
            textureWrap = null;
            return false;
        }

        try
        {
            using var stream = embedded
                ? typeof(ResourcePaths).Assembly.GetManifestResourceStream(path) ?? throw new FileNotFoundException(path)
                : File.OpenRead(path);
            using var bmp = new Bitmap(stream);
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var tex = UploadBgraTexture(bmp.Width, bmp.Height, data.Scan0);
                var wrap = new GlTextureWrap(tex, bmp.Width, bmp.Height);
                _fileTextures[path] = wrap;
                textureWrap = wrap;
                return true;
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }
        catch
        {
            _missingPaths.Add(path);
            textureWrap = null;
            return false;
        }
    }

    public uint GetJobIconIdByJob(byte jobId) => (uint)jobId + 62000;

    public int GetPotionIconId(uint itemId) => 0;

    private GlTextureWrap? TryLoadOverrideIcon(string fileName)
    {
        if (string.IsNullOrWhiteSpace(_iconOverrideDirectory))
            return null;
        var path = Path.Combine(_iconOverrideDirectory, fileName);
        if (!File.Exists(path) || !TryLoadPng(path, false, out var textureWrap) || textureWrap is not GlTextureWrap glWrap)
            return null;
        // Return a non-owning shared wrapper so _fileTextures remains the sole owner of the GL texture handle.
        return (GlTextureWrap)glWrap.CreateWrapSharingLowLevelResource();
    }

    private static unsafe GlTextureWrap CreateProceduralIcon(uint hash, uint accentSeed)
    {
        const int size = 64;
        var pixels = new byte[size * size * 4];

        // 从散列派生渐变主色（偏向宝石调，保证与深灰/黑色背景区分明显）。
        var hueAngle = (hash % 360u) * (MathF.PI / 180f);
        var baseR = (byte)Math.Clamp((int)(110 + 95 * MathF.Cos(hueAngle)), 36, 235);
        var baseG = (byte)Math.Clamp((int)(115 + 90 * MathF.Cos(hueAngle - 2.094f)), 36, 235);
        var baseB = (byte)Math.Clamp((int)(125 + 95 * MathF.Cos(hueAngle + 2.094f)), 48, 240);
        var symbolVariant = (int)(accentSeed % 3u);

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var nx = (x + 0.5f) / size - 0.5f;
                var ny = (y + 0.5f) / size - 0.5f;
                var idx = (y * size + x) * 4;

                // 渐变背景 + 左上高光 + 内边框微斜角。
                var shade = 1.15f - (x + y) / (size * 2.2f);
                var border = x <= 2 || x >= size - 3 || y <= 2 || y >= size - 3;
                var emblem = symbolVariant switch
                {
                    0 => MathF.Abs(nx) + MathF.Abs(ny) < 0.24f,
                    1 => nx * nx + ny * ny < 0.055f,
                    _ => MathF.Abs(nx - ny) < 0.07f && MathF.Abs(nx) < 0.26f,
                };

                byte r, g, b;
                if (border)
                {
                    r = (byte)Math.Min(255, baseR / 2 + 24);
                    g = (byte)Math.Min(255, baseG / 2 + 24);
                    b = (byte)Math.Min(255, baseB / 2 + 24);
                }
                else if (emblem)
                {
                    r = 248;
                    g = 245;
                    b = 228;
                }
                else
                {
                    r = (byte)Math.Clamp((int)(baseR * shade), 0, 255);
                    g = (byte)Math.Clamp((int)(baseG * shade), 0, 255);
                    b = (byte)Math.Clamp((int)(baseB * shade), 0, 255);
                }

                // BGRA
                pixels[idx] = b;
                pixels[idx + 1] = g;
                pixels[idx + 2] = r;
                pixels[idx + 3] = 255;
            }
        }

        fixed (byte* ptr = pixels)
        {
            var tex = UploadBgraTexture(size, size, (IntPtr)ptr);
            return new GlTextureWrap(tex, size, size);
        }
    }

    private static int UploadBgraTexture(int width, int height, IntPtr scan0)
    {
        var tex = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, tex);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, width, height, 0,
            PixelFormat.Bgra, PixelType.UnsignedByte, scan0);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        return tex;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        foreach (var wrap in _fileTextures.Values)
            wrap.ReleaseTexture();
        foreach (var wrap in _actionTextures.Values)
            if (wrap.OwnsTexture) wrap.ReleaseTexture();
        foreach (var wrap in _iconTextures.Values)
            if (wrap.OwnsTexture) wrap.ReleaseTexture();

        _fileTextures.Clear();
        _actionTextures.Clear();
        _iconTextures.Clear();
    }

    private sealed class GlTextureWrap(int textureId, int width, int height, bool ownsTexture = true) : IDalamudTextureWrap
    {
        private int _textureId = textureId;

        public bool OwnsTexture { get; } = ownsTexture;
        public ImTextureID Handle => _textureId != 0 ? ImGuiRenderer.WrapTexture(_textureId) : default;
        public int Width { get; } = width;
        public int Height { get; } = height;
        public Vector2 Size => new(Width, Height);

        public IDalamudTextureWrap CreateWrapSharingLowLevelResource() => new GlTextureWrap(_textureId, Width, Height, ownsTexture: false);

        public void ReleaseTexture()
        {
            if (_textureId != 0)
            {
                GL.DeleteTexture(_textureId);
                _textureId = 0;
            }
        }

        public void Dispose()
        {
            // 缓存的纹理包装由 GlIconProvider.Dispose 统一释放。
        }
    }
}
