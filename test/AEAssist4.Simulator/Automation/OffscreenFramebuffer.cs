using OpenTK.Graphics.OpenGL4;

namespace AEAssist4.Simulator.Automation;

// OpenGL 3.3 离屏 RGBA8 帧缓冲对象（FBO）：与桌面 DPI/窗口遮挡完全解耦，保证像素截图与回读一致性。
internal sealed class OffscreenFramebuffer : IDisposable
{
    private readonly int _fbo;
    private readonly int _colorTexture;
    private bool _disposed;

    public int Width { get; }
    public int Height { get; }

    public OffscreenFramebuffer(int width, int height)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);

        _colorTexture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, _colorTexture);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, Width, Height, 0,
            PixelFormat.Bgra, PixelType.UnsignedByte, IntPtr.Zero);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.BindTexture(TextureTarget.Texture2D, 0);

        _fbo = GL.GenFramebuffer();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
            TextureTarget.Texture2D, _colorTexture, 0);

        var status = GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        if (status != FramebufferErrorCode.FramebufferComplete)
        {
            GL.DeleteFramebuffer(_fbo);
            GL.DeleteTexture(_colorTexture);
            throw new InvalidOperationException($"OffscreenFramebuffer incomplete: {status}");
        }
    }

    /// <summary>绑定为当前读写目标帧缓冲。</summary>
    public void Bind() => GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);

    /// <summary>恢复默认窗口帧缓冲。</summary>
    public void Unbind() => GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);

    /// <summary>将离屏画面复制到默认显示帧缓冲（用于 --headed 可视预览）。</summary>
    public void BlitToDefaultFramebuffer(int targetWidth, int targetHeight)
    {
        GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _fbo);
        GL.BindFramebuffer(FramebufferTarget.DrawFramebuffer, 0);
        GL.BlitFramebuffer(0, 0, Width, Height, 0, 0, targetWidth, targetHeight,
            ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Linear);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_fbo != 0)
            GL.DeleteFramebuffer(_fbo);
        if (_colorTexture != 0)
            GL.DeleteTexture(_colorTexture);
    }
}
