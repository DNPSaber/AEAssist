using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证后台保存尚未结束时的临时目录清理。
public sealed class TemporaryDirectoryTests
{
    [Theory]
    [InlineData(100)]
    [InlineData(3000)]
    public void DisposeRemovesTheDirectoryWhenAnExclusiveWriterFinishes(int holdMs)
    {
        using var directory = new TemporaryDirectory();
        using var file = File.Open(Path.Combine(directory.Path, "settings.tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var release = new System.Threading.Timer(_ => file.Dispose(), null, holdMs, Timeout.Infinite);

        directory.Dispose();

        Assert.False(Directory.Exists(directory.Path));
    }
}
