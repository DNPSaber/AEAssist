using AEAssist4.Framework.Log;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Framework;

// 日志打印期脱敏回归测试：验证角色名、队友名、系统用户路径与令牌脱敏，以及 CoreLogger 与 CombatLog JSONL 端到端落盘脱敏。
[Collection("CoreLogger Dalamud sink")]
public sealed class LogSanitizerTests
{
    [Fact]
    public void Sanitize_ReturnsSameReferenceWhenNothingSensitiveMatches()
    {
        try
        {
            LogSanitizer.UpdateRuntimeNames("Cloud Strife", ["Tifa Lockhart", "Barret Wallace"]);
            const string clean = "Scheduler submitted action HeavyShot (id=97, ok=true, ms=12).";
            var output = LogSanitizer.Sanitize(clean);
            Assert.Same(clean, output);
        }
        finally
        {
            LogSanitizer.ClearRuntimeNames();
        }
    }

    [Fact]
    public void Sanitize_RedactsPlayerAndPartyNamesLongestFirstAndIgnoresShortAscii()
    {
        try
        {
            LogSanitizer.UpdateRuntimeNames("夜月", ["ok", "id", "123", "Alpha", "Alpha Prime", "cloud strife"]);

            var input = "夜月 met Alpha Prime and alpha (id=5, ok=true, 123), plus CLOUD STRIFE.";
            var output = LogSanitizer.Sanitize(input);

            Assert.Equal("[PLAYER] met [PARTY_2] and [PARTY_1] (id=5, ok=true, 123), plus [PARTY_3].", output);
            Assert.DoesNotContain("夜月", output, StringComparison.Ordinal);
            Assert.DoesNotContain("Alpha", output, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("cloud strife", output, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            LogSanitizer.ClearRuntimeNames();
        }
    }

    [Fact]
    public void Sanitize_RedactsOsUserPathsAndTokensWithoutReRedactingPlaceholders()
    {
        try
        {
            LogSanitizer.ClearRuntimeNames();

            var input = @"win=C:\Users\Alice\AppData\Roaming\AEAssist4 mac=/Users/bob/Library linux=/home/carol/.config "
                + "auth=Bearer eyJhbGciOiJIUzI1NiJ9.secret X-AEAssist-Token: deadbeef12345678 "
                + "gh=ghp_0123456789abcdefghij pat=github_pat_0123456789_abcdefghijklmnop";
            var output = LogSanitizer.Sanitize(input);

            Assert.Contains(@"C:\Users\[USER]\AppData\Roaming\AEAssist4", output, StringComparison.Ordinal);
            Assert.Contains("/Users/[USER]/Library", output, StringComparison.Ordinal);
            Assert.Contains("/home/[USER]/.config", output, StringComparison.Ordinal);
            Assert.Contains("Bearer [REDACTED_TOKEN]", output, StringComparison.Ordinal);
            Assert.Contains("X-AEAssist-Token: [REDACTED_TOKEN]", output, StringComparison.Ordinal);
            Assert.DoesNotContain("Alice", output, StringComparison.Ordinal);
            Assert.DoesNotContain("bob", output, StringComparison.Ordinal);
            Assert.DoesNotContain("carol", output, StringComparison.Ordinal);
            Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", output, StringComparison.Ordinal);
            Assert.DoesNotContain("deadbeef12345678", output, StringComparison.Ordinal);
            Assert.DoesNotContain("ghp_0123456789abcdefghij", output, StringComparison.Ordinal);
            Assert.DoesNotContain("github_pat_0123456789_abcdefghijklmnop", output, StringComparison.Ordinal);

            // 幂等性：再次脱敏保持完全一致。
            Assert.Equal(output, LogSanitizer.Sanitize(output));
        }
        finally
        {
            LogSanitizer.ClearRuntimeNames();
        }
    }

    [Fact]
    public void CoreLogger_RedactsBothFileSinksAndDalamudSink()
    {
        using var dir = new TemporaryDirectory();
        var recordingLog = new RecordingPluginLog();
        try
        {
            LogSanitizer.UpdateRuntimeNames("Hero Player", ["Teammate One"]);
            CoreLogger.Initialize(dir.Path);
            CoreLogger.SetDalamudLog(recordingLog.Log);

            var marker = $"san-{Guid.NewGuid():N}";
            CoreLogger.Info($"{marker} Hero Player grouped with Teammate One at C:\\Users\\SecretWin\\AppData\\Log Bearer abcdefgh123456");
            CoreLogger.Error($"{marker} err Hero Player token=ghp_0123456789abcdefghij");
            CoreLogger.Shutdown();

            var infoLogFiles = Directory.GetFiles(dir.Path, "Log-*.log");
            Assert.NotEmpty(infoLogFiles);
            var infoContent = string.Concat(infoLogFiles.Select(File.ReadAllText));
            Assert.Contains(marker, infoContent, StringComparison.Ordinal);
            Assert.Contains("[PLAYER]", infoContent, StringComparison.Ordinal);
            Assert.Contains("[PARTY_1]", infoContent, StringComparison.Ordinal);
            Assert.Contains("[USER]", infoContent, StringComparison.Ordinal);
            Assert.Contains("[REDACTED_TOKEN]", infoContent, StringComparison.Ordinal);
            Assert.DoesNotContain("Hero Player", infoContent, StringComparison.Ordinal);
            Assert.DoesNotContain("Teammate One", infoContent, StringComparison.Ordinal);
            Assert.DoesNotContain("SecretWin", infoContent, StringComparison.Ordinal);
            Assert.DoesNotContain("abcdefgh123456", infoContent, StringComparison.Ordinal);

            var errLogFiles = Directory.GetFiles(dir.Path, "Error-*.log");
            Assert.NotEmpty(errLogFiles);
            var errContent = string.Concat(errLogFiles.Select(File.ReadAllText));
            Assert.DoesNotContain("Hero Player", errContent, StringComparison.Ordinal);
            Assert.DoesNotContain("ghp_0123456789abcdefghij", errContent, StringComparison.Ordinal);

            var recordedErrors = recordingLog.ErrorsMatching(marker);
            var errLine = Assert.Single(recordedErrors);
            Assert.Contains("[PLAYER]", errLine, StringComparison.Ordinal);
            Assert.Contains("[REDACTED_TOKEN]", errLine, StringComparison.Ordinal);
            Assert.DoesNotContain("Hero Player", errLine, StringComparison.Ordinal);
        }
        finally
        {
            CoreLogger.Shutdown();
            LogSanitizer.ClearRuntimeNames();
        }
    }

    [Fact]
    public void CombatLogWriter_RedactsSrcMsgAndNestedStringFields()
    {
        using var dir = new TemporaryDirectory();
        var logPath = Path.Combine(dir.Path, "combats", "sanitize-test.jsonl");
        try
        {
            LogSanitizer.UpdateRuntimeNames("MyCharacter", ["FriendMate"]);
            using (var writer = new CombatLogWriter(logPath))
            {
                writer.WriteEventRecord(
                    seq: 1,
                    t: 100,
                    m: 1000,
                    f: 1,
                    level: CombatLogLevel.Info,
                    category: CombatLogCategory.Acr,
                    ev: "acr.log",
                    phase: null,
                    pt: 0,
                    src: "MyCharacter/Script",
                    msg: "Hello FriendMate at /home/alice/log Bearer secret987654321",
                    fields:
                    [
                        CombatLogField.Str("note", "MyCharacter saw FriendMate"),
                        CombatLogField.Obj("nested", CombatLogField.Str("path", @"C:\Users\Bob\config.json")),
                        CombatLogField.Arr("items", CombatLogField.Str("v", "ghp_0123456789abcdefghij")),
                    ]);
                writer.CloseAndFlush(TimeSpan.FromSeconds(2));
            }

            var content = File.ReadAllText(logPath);
            Assert.Contains("[PLAYER]/Script", content, StringComparison.Ordinal);
            Assert.Contains("[PARTY_1]", content, StringComparison.Ordinal);
            Assert.Contains("/home/[USER]/log", content, StringComparison.Ordinal);
            Assert.Contains("Bearer [REDACTED_TOKEN]", content, StringComparison.Ordinal);
            Assert.Contains(@"[USER]\\config.json", content, StringComparison.Ordinal);
            Assert.DoesNotContain("MyCharacter", content, StringComparison.Ordinal);
            Assert.DoesNotContain("FriendMate", content, StringComparison.Ordinal);
            Assert.DoesNotContain("alice", content, StringComparison.Ordinal);
            Assert.DoesNotContain("Bob", content, StringComparison.Ordinal);
            Assert.DoesNotContain("secret987654321", content, StringComparison.Ordinal);
            Assert.DoesNotContain("ghp_0123456789abcdefghij", content, StringComparison.Ordinal);
        }
        finally
        {
            LogSanitizer.ClearRuntimeNames();
        }
    }
}
