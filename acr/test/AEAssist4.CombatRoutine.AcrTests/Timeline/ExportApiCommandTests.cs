using System.Diagnostics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// <c>export-api</c> 与参数化时间轴脚本 L4 校验回归测试：
/// 1. 验证 CLI <c>export-api</c> 对 <c>BardAI</c> 生成确定性的 <c>timeline-api.md</c> 与 <c>timeline-api.json</c>；
/// 2. 验证参数化 <c>context.InvokeCommand(...)</c> C# 脚本通过 L4 沙箱编译与运行门禁。
/// </summary>
public sealed class ExportApiCommandTests
{
    [Fact]
    public void BaseClassApiExportRequiresAnExplicitOutputDirectory()
    {
        var acrDir = CapabilitiesCommand.TryResolveAcrDirectory(null);
        Assert.NotNull(acrDir);
        var validatorDll = Path.Combine(
            AEAssist4.CombatRoutine.Tests.RepositoryRoots.OutputRoot(),
            "Output", "Tools", "Timeline.Validator", "AEAssist4.Timeline.Validator.dll");
        var command = $"export-api --acr-dir \"{acrDir}\" --acr BaseClassAI";
        Assert.Equal(1, RunCli(validatorDll, command));

        var output = Directory.CreateTempSubdirectory("ae-base-class-api-");
        try
        {
            Assert.Equal(0, RunCli(validatorDll, $"{command} --out-dir \"{output.FullName}\""));
            Assert.True(File.Exists(Path.Combine(output.FullName, "timeline-api.md")));
            Assert.True(File.Exists(Path.Combine(output.FullName, "timeline-api.json")));
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }

    [Fact]
    public void ExportApiCliProducesDeterministicMarkdownAndJsonForBardAi()
    {
        var acrDir = CapabilitiesCommand.TryResolveAcrDirectory(null);
        Assert.NotNull(acrDir);

        var validatorDll = Path.GetFullPath(Path.Combine(
            AEAssist4.CombatRoutine.Tests.RepositoryRoots.OutputRoot(),
            "Output",
            "Tools",
            "Timeline.Validator",
            "AEAssist4.Timeline.Validator.dll"));
        Assert.True(File.Exists(validatorDll), $"Validator DLL not found at {validatorDll}");

        var outDir = Path.Combine(Path.GetTempPath(), "ae-export-api-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var exit1 = RunCli(validatorDll, $"export-api --acr-dir \"{acrDir}\" --acr BardAI --out-dir \"{outDir}\"");
            Assert.Equal(0, exit1);

            var mdPath = Path.Combine(outDir, "timeline-api.md");
            var jsonPath = Path.Combine(outDir, "timeline-api.json");
            Assert.True(File.Exists(mdPath));
            Assert.True(File.Exists(jsonPath));

            var mdFirst = File.ReadAllText(mdPath);
            var jsonFirst = File.ReadAllText(jsonPath);

            Assert.Contains("AI Bard", mdFirst);
            Assert.Contains("`ai.bard`", mdFirst);
            Assert.Contains("## Minimal `ITimelineJobScript` Template", mdFirst);
            Assert.Contains("mit.party.troubadour", mdFirst);
            Assert.Contains("ActiveSong", mdFirst);

            using (var doc = JsonDocument.Parse(jsonFirst))
            {
                Assert.Equal("AEAssist.ACR.BardAI", doc.RootElement.GetProperty("packageId").GetString());
                Assert.Equal("ai.bard", doc.RootElement.GetProperty("rotationId").GetString());
                Assert.True(doc.RootElement.GetProperty("commands").GetArrayLength() > 0);
                Assert.True(doc.RootElement.GetProperty("jobGaugeFields").GetArrayLength() > 0);
            }

            // 二次导出完全一致（确定性，无时间戳变动）。
            var exit2 = RunCli(validatorDll, $"export-api --acr-dir \"{acrDir}\" --acr BardAI --out-dir \"{outDir}\"");
            Assert.Equal(0, exit2);
            Assert.Equal(mdFirst, File.ReadAllText(mdPath));
            Assert.Equal(jsonFirst, File.ReadAllText(jsonPath));
        }
        finally
        {
            if (Directory.Exists(outDir))
                Directory.Delete(outDir, recursive: true);
        }
    }

    [Fact]
    public void L4ValidatorAcceptsParameterizedInvokeCommandScript()
    {
        var acrDir = CapabilitiesCommand.TryResolveAcrDirectory(null);
        Assert.NotNull(acrDir);
        var manifest = CapabilitiesCommand.ExportFromAcrDirectory(acrDir!, "BardAI").Single().Manifest;

        var tempDir = Path.Combine(Path.GetTempPath(), "ae-l4-param-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var scriptPath = Path.Combine(tempDir, "ParamHook.cs");
            File.WriteAllText(scriptPath, """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TestL4Scripts;

                public sealed class ParamHook : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnPhaseEnter("p1").Run(OnEnterP1);
                        plan.AtPhaseTime("p1", 500, windowMs: 1_000).Run(OnFiveHundredMs);
                    }

                    private static void OnEnterP1(in CombatFrame frame, ITimelineJobContext context)
                    {
                        context.InvokeCommand("mit.party.troubadour", "reason", TimelineValue.FromUtf8String("opener"));
                    }

                    private static void OnFiveHundredMs(in CombatFrame frame, ITimelineJobContext context)
                    {
                        context.InvokeCommand(
                            "SuppressBurst",
                            ("seconds", TimelineValue.FromInt64(3)));
                    }
                }
                """);

            var encPath = Path.Combine(tempDir, "m1s.encounter.json");
            var encJson = """
                {
                  "schemaVersion": 4,
                  "kind": "encounter",
                  "id": "m1s",
                  "title": "M1S",
                  "schedule": {
                    "lengthMs": 60000,
                    "segments": [],
                    "targets": [],
                    "dotBlacklist": [],
                    "events": [],
                    "phaseGraph": { "initialPhaseId": "p1", "phases": [ { "id": "p1" } ] }
                  }
                }
                """;
            File.WriteAllText(encPath, encJson);
            using var encDoc = JsonDocument.Parse(encJson);
            var encHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

            var jobPath = Path.Combine(tempDir, "m1s.job.json");
            var jobJson = $$"""
                {
                  "schemaVersion": 4,
                  "kind": "job",
                  "acrId": "ai.bard",
                  "id": "m1s-bard",
                  "encounterId": "m1s",
                  "encounterHash": "{{encHash}}",
                  "scripts": [ "ParamHook.cs" ]
                }
                """;
            File.WriteAllText(jobPath, jobJson);

            var (l1Findings, ctx) = TimelineL1Validator.Validate(encJson, encPath, jobJson, jobPath);
            Assert.DoesNotContain(l1Findings, static f => f.Severity == ValidationSeverity.Error);
            var (findings, metrics) = TimelineL4Validator.Validate(ctx, publication: null, manifest, jobPath);

            Assert.DoesNotContain(findings, static f => f.Severity == ValidationSeverity.Error);
            Assert.Equal(1.0, metrics["l4ScriptCount"]);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    private static int RunCli(string dllPath, string arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"exec \"{dllPath}\" {arguments}",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            }
        };
        process.Start();
        _ = process.StandardOutput.ReadToEnd();
        _ = process.StandardError.ReadToEnd();
        process.WaitForExit(30_000);
        return process.ExitCode;
    }
}
