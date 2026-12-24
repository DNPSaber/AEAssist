using System.Text.Json.Nodes;
using AEAssist4.Framework.Log;

namespace AEAssist4.Framework.Diagnostics;

// `{logDir}/debug-rpc.json`：让外部的调试客户端找到端口与令牌，不必去翻配置文件。
//
// **写不进去绝不能挡住服务。** 目录只读、磁盘满、路径不存在，都只意味着"发现文件不存在"，
// 端点照常回答——一个为了"方便"而存在的文件不该有能力把一个能用的调试通道关掉。所以这里
// 全部吞异常、只留一条 Warning。
public static class DebugRpcDiscoveryFile
{
    private const string FileName = "debug-rpc.json";

    public static void Write(string logDirectory, DebugRpcStatus status, string token, long startedAtMs)
    {
        if (string.IsNullOrEmpty(logDirectory))
            return;

        var path = Path.Combine(logDirectory, FileName);
        var tempPath = Path.Combine(logDirectory, $".{FileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(logDirectory);
            var payload = new JsonObject
            {
                ["url"] = status.Url,
                ["token"] = token,
                // pid 让"这个文件属于哪个进程"成为可核对的事实——换号重启后残留的文件不会冒充当前实例。
                ["pid"] = Environment.ProcessId,
                ["startedAtMs"] = startedAtMs
            };
            File.WriteAllText(tempPath, payload.ToJsonString());
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception exception)
        {
            CoreLogger.Warning($"Could not write the debug RPC discovery file at {path}: {exception.Message}");
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception)
            {
            }
        }
    }

    public static void Delete(string logDirectory)
    {
        if (string.IsNullOrEmpty(logDirectory))
            return;

        var path = Path.Combine(logDirectory, FileName);
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception)
        {
            CoreLogger.Warning($"Could not delete the debug RPC discovery file at {path}: {exception.Message}");
        }
    }
}
