using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using OpenTK.Graphics.OpenGL4;
using PixelFormat = OpenTK.Graphics.OpenGL4.PixelFormat;
using SysPixelFormat = System.Drawing.Imaging.PixelFormat;

namespace AEAssist4.Simulator.Automation;

// 离屏帧缓冲像素截图采集器：使用 GL.ReadPixels (PackAlignment=1) 针对性捕获整屏、单窗体紧致裁剪或组合工作区，
// 并支持生成带控件边界框的标注副本用于排查定位与重叠问题。
internal sealed class FrameCapture(OffscreenFramebuffer framebuffer)
{
    private readonly OffscreenFramebuffer _framebuffer = framebuffer;

    /// <summary>捕获整个离线视口为 PNG。</summary>
    public ScreenshotCaptureResult CaptureFullViewport(string outputPath)
        => CaptureRegion(0, 0, _framebuffer.Width, _framebuffer.Height, outputPath);

    /// <summary>按单窗口几何（含外边距）精准裁剪并保存为 PNG。</summary>
    public ScreenshotCaptureResult CaptureWindow(ImGuiWindowSnapshot window, string outputPath, int paddingPx = 8)
    {
        var x = (int)MathF.Floor(window.Pos.X) - paddingPx;
        var y = (int)MathF.Floor(window.Pos.Y) - paddingPx;
        var w = (int)MathF.Ceiling(window.Size.X) + paddingPx * 2;
        var h = (int)MathF.Ceiling(window.Size.Y) + paddingPx * 2;
        return CaptureRegion(x, y, w, h, outputPath);
    }

    /// <summary>将指定屏幕坐标矩形从离屏 FBO 回读并保存为 PNG（自动上下翻转）。</summary>
    public ScreenshotCaptureResult CaptureRegion(int screenX, int screenY, int width, int height, string outputPath)
    {
        var left = Math.Clamp(screenX, 0, _framebuffer.Width - 1);
        var top = Math.Clamp(screenY, 0, _framebuffer.Height - 1);
        var right = Math.Clamp(screenX + width, left + 1, _framebuffer.Width);
        var bottom = Math.Clamp(screenY + height, top + 1, _framebuffer.Height);
        var cropW = right - left;
        var cropH = bottom - top;

        // OpenGL 帧缓冲原点在左下角；屏幕坐标 (left, bottom) 对应 GL 原点起点。
        var glY = _framebuffer.Height - bottom;
        var byteCount = cropW * cropH * 4;
        var raw = new byte[byteCount];

        _framebuffer.Bind();
        GL.PixelStore(PixelStoreParameter.PackAlignment, 1);
        GL.ReadPixels(left, glY, cropW, cropH, PixelFormat.Bgra, PixelType.UnsignedByte, raw);
        _framebuffer.Unbind();

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        using var bmp = new Bitmap(cropW, cropH, SysPixelFormat.Format32bppArgb);
        var bmpRect = new Rectangle(0, 0, cropW, cropH);
        var data = bmp.LockBits(bmpRect, ImageLockMode.WriteOnly, SysPixelFormat.Format32bppArgb);
        try
        {
            var srcRowBytes = cropW * 4;
            for (var dstRow = 0; dstRow < cropH; dstRow++)
            {
                var srcRow = cropH - 1 - dstRow;
                var srcOffset = srcRow * srcRowBytes;
                var dstPtr = IntPtr.Add(data.Scan0, dstRow * data.Stride);
                System.Runtime.InteropServices.Marshal.Copy(raw, srcOffset, dstPtr, srcRowBytes);
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }

        bmp.Save(outputPath, ImageFormat.Png);
        return new ScreenshotCaptureResult(outputPath, left, top, cropW, cropH);
    }

    /// <summary>在截图副本上叠加控件语义包围盒与角色标签，方便调试布局问题。</summary>
    public static void SaveAnnotatedCopy(
        string sourcePngPath,
        string annotatedPath,
        Vector2 cropOrigin,
        IReadOnlyList<UiWidgetNode> nodes)
    {
        if (!File.Exists(sourcePngPath))
            return;

        Directory.CreateDirectory(Path.GetDirectoryName(annotatedPath)!);
        using var src = new Bitmap(sourcePngPath);
        using var copy = new Bitmap(src.Width, src.Height, SysPixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(copy))
        {
            g.DrawImage(src, 0, 0, src.Width, src.Height);
            using var font = new Font("Consolas", 8f, FontStyle.Regular);
            using var bgBrush = new SolidBrush(Color.FromArgb(190, 18, 22, 28));
            using var textBrush = new SolidBrush(Color.White);

            for (var i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                if (!node.Visible || node.Role is UiWidgetRole.Text or UiWidgetRole.Card)
                    continue;

                var rx = node.Min.X - cropOrigin.X;
                var ry = node.Min.Y - cropOrigin.Y;
                var rw = node.Width;
                var rh = node.Height;
                if (rw < 2f || rh < 2f || rx + rw < 0 || ry + rh < 0 || rx > src.Width || ry > src.Height)
                    continue;

                var penColor = node.Role switch
                {
                    UiWidgetRole.PillToggle or UiWidgetRole.StateSegment => Color.FromArgb(220, 0, 220, 255),
                    UiWidgetRole.HotkeyTile => Color.FromArgb(220, 255, 190, 40),
                    UiWidgetRole.Tab or UiWidgetRole.NavItem => Color.FromArgb(220, 120, 255, 120),
                    _ => Color.FromArgb(200, 255, 95, 150),
                };

                using var pen = new Pen(penColor, 1f);
                g.DrawRectangle(pen, rx, ry, rw, rh);

                if (rh >= 16f && rw >= 24f)
                {
                    var tag = string.IsNullOrEmpty(node.Label)
                        ? node.Role.ToString()
                        : $"{node.Role}:{node.Label}";
                    if (tag.Length > 24)
                        tag = tag[..24];
                    var tagSize = g.MeasureString(tag, font);
                    var labelX = Math.Clamp(rx, 0f, Math.Max(0f, src.Width - tagSize.Width));
                    var labelY = ry >= tagSize.Height ? ry - tagSize.Height : ry;
                    g.FillRectangle(bgBrush, labelX, labelY, tagSize.Width, tagSize.Height);
                    g.DrawString(tag, font, textBrush, labelX, labelY);
                }
            }
        }

        copy.Save(annotatedPath, ImageFormat.Png);
    }
}

/// <summary>单次截图输出坐标与尺寸信息。</summary>
public readonly record struct ScreenshotCaptureResult(string FilePath, int OriginX, int OriginY, int Width, int Height);
