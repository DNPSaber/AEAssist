using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace AEAssist4.Simulator.Automation;

// 截图质量与视觉回归校验器：检查图像非空、非全纯色渲染失败，并支持可选基准图逐像素比对与差异图生成。
public static class ScreenshotVerifier
{
    // 截图基础质量校验结果（尺寸、非背景像素占比、色彩桶数与失败原因）。
    public readonly record struct SanityResult(
        bool Passed,
        int Width,
        int Height,
        double NonBackgroundRatio,
        int DistinctColorBuckets,
        string? FailureReason);

    // 视觉基准对比结果（是否匹配、是否已刷新基准、差异像素比例与差异图路径）。
    public readonly record struct BaselineCompareResult(
        bool Matched,
        bool BaselineUpdated,
        double DiffRatio,
        string? DiffImagePath,
        string? FailureReason);

    /// <summary>检查截图文件尺寸有效且包含真实渲染内容（非空白/纯色死图）。</summary>
    public static SanityResult VerifySanity(string pngPath, int minWidth = 40, int minHeight = 20)
    {
        if (!File.Exists(pngPath))
            return new SanityResult(false, 0, 0, 0, 0, $"Screenshot file missing: {pngPath}");

        using var bmp = new Bitmap(pngPath);
        if (bmp.Width < minWidth || bmp.Height < minHeight)
            return new SanityResult(false, bmp.Width, bmp.Height, 0, 0, $"Screenshot too small: {bmp.Width}x{bmp.Height} < {minWidth}x{minHeight}");

        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[Math.Abs(data.Stride) * bmp.Height];
            for (var y = 0; y < bmp.Height; y++)
            {
                var rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                Marshal.Copy(rowPtr, bytes, y * bmp.Width * 4, bmp.Width * 4);
            }

            var bgB = bytes[0];
            var bgG = bytes[1];
            var bgR = bytes[2];
            var totalPixels = bmp.Width * bmp.Height;
            var nonBg = 0;
            var buckets = new HashSet<int>();

            for (var i = 0; i < bytes.Length; i += 4)
            {
                var b = bytes[i];
                var g = bytes[i + 1];
                var r = bytes[i + 2];
                if (Math.Abs(b - bgB) + Math.Abs(g - bgG) + Math.Abs(r - bgR) > 12)
                    nonBg++;

                var bucket = (r >> 4) | ((g >> 4) << 4) | ((b >> 4) << 8);
                buckets.Add(bucket);
            }

            var nonBgRatio = (double)nonBg / Math.Max(1, totalPixels);
            if (nonBgRatio < 0.02 || buckets.Count < 8)
            {
                return new SanityResult(
                    false,
                    bmp.Width,
                    bmp.Height,
                    nonBgRatio,
                    buckets.Count,
                    $"Screenshot looks blank or monochrome (nonBg={nonBgRatio:P2}, buckets={buckets.Count}).");
            }

            return new SanityResult(true, bmp.Width, bmp.Height, nonBgRatio, buckets.Count, null);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    /// <summary>与基准 PNG 逐像素对比（或在 updateBaselines 时更新基准）；超出阈值时生成红/洋红差异高亮图。</summary>
    public static BaselineCompareResult CompareOrUpdateBaseline(
        string actualPath,
        string baselinePath,
        string diffPath,
        bool updateBaselines,
        double maxDiffRatio = 0.005)
    {
        if (updateBaselines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(baselinePath)!);
            File.Copy(actualPath, baselinePath, overwrite: true);
            return new BaselineCompareResult(true, true, 0, null, null);
        }

        if (!File.Exists(baselinePath))
            return new BaselineCompareResult(false, false, 1, null, $"Baseline image not found: {baselinePath}");

        using var actual = new Bitmap(actualPath);
        using var expected = new Bitmap(baselinePath);
        if (actual.Width != expected.Width || actual.Height != expected.Height)
        {
            return new BaselineCompareResult(
                false,
                false,
                1,
                null,
                $"Dimension mismatch: actual {actual.Width}x{actual.Height} vs baseline {expected.Width}x{expected.Height}.");
        }

        var w = actual.Width;
        var h = actual.Height;
        var rect = new Rectangle(0, 0, w, h);
        var actualData = actual.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var expectedData = expected.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);

        var actualBytes = new byte[w * h * 4];
        var expectedBytes = new byte[w * h * 4];
        try
        {
            for (var y = 0; y < h; y++)
            {
                Marshal.Copy(IntPtr.Add(actualData.Scan0, y * actualData.Stride), actualBytes, y * w * 4, w * 4);
                Marshal.Copy(IntPtr.Add(expectedData.Scan0, y * expectedData.Stride), expectedBytes, y * w * 4, w * 4);
            }
        }
        finally
        {
            actual.UnlockBits(actualData);
            expected.UnlockBits(expectedData);
        }

        var diffCount = 0;
        for (var i = 0; i < actualBytes.Length; i += 4)
        {
            var delta = Math.Abs(actualBytes[i] - expectedBytes[i])
                + Math.Abs(actualBytes[i + 1] - expectedBytes[i + 1])
                + Math.Abs(actualBytes[i + 2] - expectedBytes[i + 2]);
            if (delta > 15)
                diffCount++;
        }

        var diffRatio = (double)diffCount / Math.Max(1, w * h);
        if (diffRatio <= maxDiffRatio)
            return new BaselineCompareResult(true, false, diffRatio, null, null);

        var diffBytes = new byte[w * h * 4];
        for (var i = 0; i < actualBytes.Length; i += 4)
        {
            var delta = Math.Abs(actualBytes[i] - expectedBytes[i])
                + Math.Abs(actualBytes[i + 1] - expectedBytes[i + 1])
                + Math.Abs(actualBytes[i + 2] - expectedBytes[i + 2]);
            if (delta > 15)
            {
                diffBytes[i] = 255;     // B
                diffBytes[i + 1] = 40;  // G
                diffBytes[i + 2] = 255; // R
                diffBytes[i + 3] = 255; // A
            }
            else
            {
                diffBytes[i] = (byte)(actualBytes[i] / 3);
                diffBytes[i + 1] = (byte)(actualBytes[i + 1] / 3);
                diffBytes[i + 2] = (byte)(actualBytes[i + 2] / 3);
                diffBytes[i + 3] = 255;
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(diffPath)!);
        using var diffBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var diffData = diffBmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < h; y++)
                Marshal.Copy(diffBytes, y * w * 4, IntPtr.Add(diffData.Scan0, y * diffData.Stride), w * 4);
        }
        finally
        {
            diffBmp.UnlockBits(diffData);
        }
        diffBmp.Save(diffPath, ImageFormat.Png);

        return new BaselineCompareResult(
            false,
            false,
            diffRatio,
            diffPath,
            $"Visual diff {diffRatio:P2} exceeded threshold {maxDiffRatio:P2}; diff saved to {diffPath}");
    }
}
