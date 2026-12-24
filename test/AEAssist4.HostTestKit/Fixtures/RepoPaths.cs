namespace AEAssist4.CombatRoutine.Tests;

// 测试仓路径辅助：从测试运行目录或指定起点向上定位包含 `AEAssist4.sln` 的仓库根目录。
public static class RepoPaths
{
    public static string FindRepoRoot(string? startDirectory = null)
    {
        var dir = new DirectoryInfo(startDirectory ?? AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }
}
