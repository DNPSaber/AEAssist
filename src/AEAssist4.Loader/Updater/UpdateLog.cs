using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;

namespace AEAssist4.Loader.Updater;

// 更新器诊断日志：`{pluginConfigDir}/Updater.log`，超过 2 MB 时裁到最近 1 MB。
// 不写任何凭据；清单地址与路径属于可公开信息。
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Synchronizes concurrent updater log writes and atomic trim from background download tasks.")]
internal sealed class UpdateLog
{
    private const long MaxLogBytes = 2L * 1024 * 1024;
    private const long KeepLogBytes = 1L * 1024 * 1024;

    private readonly object _sync = new();
    private readonly string _path;
    private bool _directoryEnsured;

    public UpdateLog(string configDirectory)
    {
        _path = Path.Combine(configDirectory, "Updater.log");
    }

    public string LogPath => _path;

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message) => Write("ERROR", message);

    private void Write(string level, string message)
    {
        try
        {
            var line = $"{UpdateClock.LocalDateTime:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
            lock (_sync)
            {
                EnsureDirectory();
                try
                {
                    File.AppendAllText(_path, line, Encoding.UTF8);
                }
                catch (DirectoryNotFoundException)
                {
                    _directoryEnsured = false;
                    EnsureDirectory();
                    File.AppendAllText(_path, line, Encoding.UTF8);
                }

                TrimIfNeeded();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 日志失败不能影响更新/加载。
        }
    }

    private void EnsureDirectory()
    {
        if (_directoryEnsured)
            return;

        Directory.CreateDirectory(Path.GetDirectoryName(_path) ?? ".");
        _directoryEnsured = true;
    }

    private void TrimIfNeeded()
    {
        var info = new FileInfo(_path);
        if (!info.Exists || info.Length <= MaxLogBytes)
            return;

        var bytes = File.ReadAllBytes(_path);
        var start = Math.Max(0, bytes.Length - (int)KeepLogBytes);
        if (start > 0)
        {
            // Advance to the next line boundary so we never split a multi-byte UTF-8 sequence.
            var newlineIndex = Array.IndexOf(bytes, (byte)'\n', start);
            if (newlineIndex >= 0 && newlineIndex + 1 < bytes.Length)
                start = newlineIndex + 1;
        }

        var tempPath = _path + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, start, bytes.Length - start);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, _path, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup of temp file.
            }
            throw;
        }
    }
}
