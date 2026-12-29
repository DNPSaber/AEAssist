using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.Timeline.Validator;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Generation.Job;
using AEAssist4.Timeline.Validator.Studio;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// 本地网页可视化编辑器（<see cref="TimelineStudioServer"/>）端到端 HTTP 回归测试：
/// 覆盖首页 HTML 投递、<c>/api/state</c> 文件发现与只读脚本投影、<c>/api/load</c> 伴随配对与脚本读取、
/// <c>/api/parse-job</c> 内存草稿覆写重解析与磁盘重载、<c>/api/validate</c>（正常通关、畸形 JSON、L3 未知命令、L4 入口校验）
/// 以及 <c>/api/save</c>（原地覆写 + 备份、一键部署 + 备份、路径越界与非法扩展名拦截）。
/// </summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class TimelineStudioServerTests
{
    private const string ValidScriptSource = """
        using AEAssist4.CombatRoutine.Contracts;

        namespace TimelineScripts;

        public sealed class StudioSampleHook : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("*");
                plan.AllowBurstWindow("*", 5_000, 25_000);
            }
        }
        """;

    private const string RichValidScriptSource = """
        using AEAssist4.CombatRoutine.Contracts;

        namespace TimelineScripts;

        public sealed class StudioRichHook : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("p1", "p2");
                plan.AllowBurstWindow("p1", 5_000, 25_000);
                plan.OnMechanic("p1", "p1_rw", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
                    .Note("Opening AoE")
                    .UseCommand("mit.party.troubadour");
            }
        }
        """;

    private const string UnknownCommandScriptSource = """
        using AEAssist4.CombatRoutine.Contracts;

        namespace TimelineScripts;

        public sealed class UnknownCmdHook : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("p1", "p2");
                plan.OnMechanic("p1", "p1_rw", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
                    .UseCommand("mit.party.unknown_cmd_xyz");
            }
        }
        """;

    private const string IoApiScriptSource = """
        using System.IO;
        using AEAssist4.CombatRoutine.Contracts;

        namespace TimelineScripts;

        public sealed class IoStudioHook : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("p1", "p2");
                plan.OnPhaseEnter("p1").Run(OnEnterCheck);
            }

            private static void OnEnterCheck(in CombatFrame frame, ITimelineJobContext ctx)
            {
                _ = File.Exists("secret.txt");
            }
        }
        """;

    private const string BrokenCompileScriptSource = """
        namespace TimelineScripts;

        public sealed class MissingContractHook { }
        """;

    [Fact]
    public async Task StudioServesHtmlDiscoversLoadsAndReparsesScripts()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = CreateTempDir();
        try
        {
            var packsDir = Path.Combine(tempDir, "Packs");
            var workspaceDir = Path.Combine(tempDir, "StudioWorkspace");
            var fixtureEncPath = ResolveScheduleFixture("lindwurm.json");
            var fixtureEncJson = File.ReadAllText(fixtureEncPath);

            var profile = JobProfileLoader.Load("bard");
            var (fixtureJob, _) = JobTimelineGenerator.GenerateScriptFilesFromEncounterJson(
                fixtureEncJson,
                profile,
                new JobGenerationOptions { EncounterId = "lindwurm" },
                fixtureEncPath);

            var encDestDir = Path.Combine(workspaceDir, "duties", "lindwurm", "timeline");
            var jobDestDir = Path.Combine(encDestDir, "jobs", profile.AcrId);
            Directory.CreateDirectory(encDestDir);
            Directory.CreateDirectory(jobDestDir);

            var deployedEncPath = Path.Combine(encDestDir, "encounter.json");
            var deployedJobPath = Path.Combine(jobDestDir, "lindwurm.job.json");
            var deployedScriptPath = Path.Combine(jobDestDir, "StudioSampleHook.cs");
            File.WriteAllText(deployedEncPath, fixtureEncJson);

            var jobWithScript = fixtureJob with { Scripts = ["StudioSampleHook.cs"] };
            var jobJsonText = JobTimelineSerializer.Serialize(jobWithScript);
            File.WriteAllText(deployedJobPath, jobJsonText);
            File.WriteAllText(deployedScriptPath, ValidScriptSource);

            await using var server = new TimelineStudioServer(new TimelineStudioOptions
            {
                PacksDir = packsDir,
                WorkspaceDir = workspaceDir,
                Port = 0,
                OpenBrowser = false,
            });
            server.Start();

            using var http = new HttpClient { BaseAddress = server.BaseUri };
            http.DefaultRequestHeaders.Add("X-Studio-Token", server.AuthToken);

            // 1. GET / 返回引用模块化 /assets/* 的精简 HTML，并验证每个内置资源（含 ETag 304 与 404）。
            var homeResp = await http.GetAsync("/", ct);
            Assert.Equal(HttpStatusCode.OK, homeResp.StatusCode);
            var html = await homeResp.Content.ReadAsStringAsync(ct);
            Assert.Contains("AEAssist4 Timeline Studio", html);
            Assert.Contains("/assets/studio.css", html);
            Assert.Contains("/assets/studio-i18n.js", html);
            Assert.Contains("/assets/studio-gantt.js", html);
            Assert.Contains("/assets/studio-inspector.js", html);
            Assert.Contains("/assets/studio-app.js", html);
            Assert.Contains("data-help", html);
            Assert.Contains("helpTooltip", html);
            Assert.Contains("busyBar", html);
            Assert.Contains("busyPill", html);
            Assert.Contains("workspaceBusyOverlay", html);
            Assert.Contains("pane-table", html);

            var expectedAssets = new (string Path, string MediaType)[]
            {
                ("/assets/studio.css", "text/css"),
                ("/assets/studio-i18n.js", "application/javascript"),
                ("/assets/studio-gantt.js", "application/javascript"),
                ("/assets/studio-inspector.js", "application/javascript"),
                ("/assets/studio-app.js", "application/javascript"),
            };
            var bundleText = new StringBuilder(html);
            foreach (var (assetPath, mediaType) in expectedAssets)
            {
                var assetResp = await http.GetAsync(assetPath, ct);
                Assert.Equal(HttpStatusCode.OK, assetResp.StatusCode);
                Assert.Equal(mediaType, assetResp.Content.Headers.ContentType?.MediaType);
                var etag = assetResp.Headers.ETag?.Tag;
                Assert.False(string.IsNullOrWhiteSpace(etag), $"Expected ETag for {assetPath}");
                bundleText.AppendLine(await assetResp.Content.ReadAsStringAsync(ct));

                using var condReq = new HttpRequestMessage(HttpMethod.Get, assetPath);
                condReq.Headers.TryAddWithoutValidation("If-None-Match", etag);
                var notModified = await http.SendAsync(condReq, ct);
                Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
            }

            var missingResp = await http.GetAsync("/assets/missing.js", ct);
            Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);

            var allAssetText = bundleText.ToString();
            Assert.Contains("zh-CN", allAssetText);
            Assert.Contains("'en'", allAssetText);
            Assert.Contains("'ja'", allAssetText);
            Assert.Contains("color-scheme: dark", allAssetText);
            Assert.Contains("inspectorAdvOpen", allAssetText);
            Assert.Contains("mkSecNum", allAssetText);
            Assert.Contains("SKILL_CATALOG", allAssetText);
            Assert.Contains("局部时机 (s)", allAssetText);
            Assert.Contains("Local Offset (s)", allAssetText);
            Assert.DoesNotContain("'局部时机 (ms)'", allAssetText);
            Assert.DoesNotContain("'Local Offset (ms)'", allAssetText);
            Assert.DoesNotContain("inspAiNote", allAssetText);
            Assert.DoesNotContain("promptPreview", allAssetText);
            Assert.DoesNotContain("impactOffsetMs'", allAssetText);
            Assert.DoesNotContain("splitResizer", allAssetText);
            Assert.Contains("jobMatchesEncounter", allAssetText);
            Assert.Contains("populateJobDropdown", allAssetText);
            Assert.Contains("file.noMatchingJobs", allAssetText);

            // 2. GET /api/state 返回发现的副本轴与职业轴列表。
            var stateJson = await http.GetStringAsync("/api/state", ct);
            using (var stateDoc = JsonDocument.Parse(stateJson))
            {
                var root = stateDoc.RootElement;
                Assert.True(root.GetProperty("ok").GetBoolean());
                Assert.Contains(
                    root.GetProperty("discoveredEncounters").EnumerateArray(),
                    e => string.Equals(e.GetProperty("encounterId").GetString(), "lindwurm", StringComparison.Ordinal));
                Assert.Contains(
                    root.GetProperty("discoveredJobs").EnumerateArray(),
                    j => string.Equals(j.GetProperty("acrId").GetString(), "ai.bard", StringComparison.Ordinal)
                      && string.Equals(j.GetProperty("encounterId").GetString(), "lindwurm", StringComparison.Ordinal));
                Assert.NotEmpty(root.GetProperty("jobProfiles").EnumerateArray());
            }

            // 3. POST /api/load（仅传 jobPath 时自动配对同 encounterId 副本轴并加载 .cs 脚本及只读 Projection）。
            var loadResp = await http.PostAsJsonAsync("/api/load", new { jobPath = deployedJobPath }, ct);
            Assert.Equal(HttpStatusCode.OK, loadResp.StatusCode);
            using var loadDoc = JsonDocument.Parse(await loadResp.Content.ReadAsStringAsync(ct));
            var loadRoot = loadDoc.RootElement;
            Assert.Equal(Path.GetFullPath(deployedEncPath), loadRoot.GetProperty("encounter").GetProperty("path").GetString());
            Assert.Equal(Path.GetFullPath(deployedJobPath), loadRoot.GetProperty("job").GetProperty("path").GetString());
            var scripts = loadRoot.GetProperty("scripts").EnumerateArray().ToArray();
            var loadedScript = Assert.Single(scripts);
            Assert.Equal("StudioSampleHook.cs", loadedScript.GetProperty("relativePath").GetString());
            Assert.Contains("StudioSampleHook", loadedScript.GetProperty("content").GetString());
            Assert.Equal("lindwurm", loadRoot.GetProperty("projection").GetProperty("encounterId").GetString());
            Assert.Single(loadRoot.GetProperty("projection").GetProperty("burstWindows").EnumerateArray());

            // 4. GET /api/state 在加载后也返回 projection；skipParse=1 时跳过重复编译解析。
            var stateAfterLoad = await http.GetStringAsync("/api/state", ct);
            using (var stateAfterDoc = JsonDocument.Parse(stateAfterLoad))
            {
                Assert.Equal("lindwurm", stateAfterDoc.RootElement.GetProperty("projection").GetProperty("encounterId").GetString());
            }

            var stateSkipParse = await http.GetStringAsync("/api/state?skipParse=1", ct);
            using (var stateSkipDoc = JsonDocument.Parse(stateSkipParse))
            {
                Assert.True(stateSkipDoc.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal(JsonValueKind.Object, stateSkipDoc.RootElement.GetProperty("job").ValueKind);
                Assert.False(stateSkipDoc.RootElement.TryGetProperty("projection", out var projEl) && projEl.ValueKind != JsonValueKind.Null);
            }

            // 5. POST /api/parse-job 支持内存草稿脚本覆写重解析与 ReloadFromDisk。
            var draftScript = ValidScriptSource.Replace("25_000", "25_000);\r\n                plan.HoldBurstWindow(\"*\", 60_000, 70_000", StringComparison.Ordinal);
            var parseDraftResp = await http.PostAsJsonAsync("/api/parse-job", new
            {
                encounterJson = fixtureEncJson,
                jobJson = jobJsonText,
                scripts = new[] { new { relativePath = "StudioSampleHook.cs", content = draftScript } },
                reloadFromDisk = false,
            }, ct);
            Assert.Equal(HttpStatusCode.OK, parseDraftResp.StatusCode);
            using (var parseDraftDoc = JsonDocument.Parse(await parseDraftResp.Content.ReadAsStringAsync(ct)))
            {
                Assert.True(parseDraftDoc.RootElement.GetProperty("ok").GetBoolean(), parseDraftDoc.RootElement.GetRawText());
                Assert.Equal(2, parseDraftDoc.RootElement.GetProperty("projection").GetProperty("burstWindows").GetArrayLength());
            }

            var diskUpdatedScript = ValidScriptSource.Replace("5_000, 25_000", "6_000, 26_000", StringComparison.Ordinal);
            File.WriteAllText(deployedScriptPath, diskUpdatedScript);
            var reloadResp = await http.PostAsJsonAsync("/api/parse-job", new
            {
                encounterJson = fixtureEncJson,
                jobPath = deployedJobPath,
                reloadFromDisk = true,
            }, ct);
            Assert.Equal(HttpStatusCode.OK, reloadResp.StatusCode);
            using (var reloadDoc = JsonDocument.Parse(await reloadResp.Content.ReadAsStringAsync(ct)))
            {
                Assert.True(reloadDoc.RootElement.GetProperty("ok").GetBoolean(), reloadDoc.RootElement.GetRawText());
                var bw = Assert.Single(reloadDoc.RootElement.GetProperty("projection").GetProperty("burstWindows").EnumerateArray());
                Assert.Equal(6000, bw.GetProperty("startMs").GetInt64());
                var reloadedScript = Assert.Single(reloadDoc.RootElement.GetProperty("scripts").EnumerateArray());
                Assert.Contains("6_000, 26_000", reloadedScript.GetProperty("content").GetString());
            }
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public async Task ValidateEndpointHandlesValidMalformedL3AndL4Errors()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = CreateTempDir();
        try
        {
            var (encJson, jobDoc, _) = CreateRichEncounterAndJob("bard");
            var validJobJson = JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["StudioRichHook.cs"] });

            await using var server = new TimelineStudioServer(new TimelineStudioOptions
            {
                PacksDir = Path.Combine(tempDir, "Packs"),
                Port = 0,
                OpenBrowser = false,
            });
            server.Start();

            using var http = new HttpClient { BaseAddress = server.BaseUri };
            http.DefaultRequestHeaders.Add("X-Studio-Token", server.AuthToken);

            // 1. 合法草稿（含脚本覆写）通过 L1-L5 全量校验与快速单轨校验。
            var okResp = await http.PostAsJsonAsync("/api/validate", new
            {
                encounterJson = encJson,
                jobJson = validJobJson,
                scripts = new[] { new { relativePath = "StudioRichHook.cs", content = RichValidScriptSource } },
                levels = "L1,L2,L3,L4,L5",
                fast = false,
            }, ct);
            Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
            using (var doc = JsonDocument.Parse(await okResp.Content.ReadAsStringAsync(ct)))
            {
                Assert.True(doc.RootElement.GetProperty("passed").GetBoolean(), doc.RootElement.GetRawText());
                Assert.True(doc.RootElement.GetProperty("metrics").GetProperty("trajectoryCount").GetDouble() > 1);
                Assert.False(doc.RootElement.GetProperty("metrics").TryGetProperty("fastMode", out _));
            }

            var fastResp = await http.PostAsJsonAsync("/api/validate", new
            {
                encounterJson = encJson,
                jobJson = validJobJson,
                scripts = new[] { new { relativePath = "StudioRichHook.cs", content = RichValidScriptSource } },
                levels = "L1,L2,L3,L4,L5",
                fast = true,
            }, ct);
            Assert.Equal(HttpStatusCode.OK, fastResp.StatusCode);
            using (var doc = JsonDocument.Parse(await fastResp.Content.ReadAsStringAsync(ct)))
            {
                Assert.True(doc.RootElement.GetProperty("passed").GetBoolean(), doc.RootElement.GetRawText());
                Assert.Equal(1, doc.RootElement.GetProperty("metrics").GetProperty("trajectoryCount").GetDouble());
                Assert.Equal(1, doc.RootElement.GetProperty("metrics").GetProperty("fastMode").GetDouble());
            }

            // 2. 畸形 JSON 返回结构化失败（passed == false）。
            var badJsonResp = await http.PostAsJsonAsync("/api/validate", new
            {
                encounterJson = encJson,
                jobJson = "{ not valid json",
                levels = "L1",
            }, ct);
            Assert.Equal(HttpStatusCode.OK, badJsonResp.StatusCode);
            using (var doc = JsonDocument.Parse(await badJsonResp.Content.ReadAsStringAsync(ct)))
            {
                Assert.False(doc.RootElement.GetProperty("passed").GetBoolean());
                Assert.Contains(
                    doc.RootElement.GetProperty("findings").EnumerateArray(),
                    f => string.Equals(f.GetProperty("code").GetString(), "L1-JOB-SCHEMA", StringComparison.Ordinal));
            }

            // 3. L3 未知命令报错（通过 ScriptOverrides 中的 UnknownCommandScriptSource 触发）。
            var l3Resp = await http.PostAsJsonAsync("/api/validate", new
            {
                encounterJson = encJson,
                jobJson = validJobJson,
                scripts = new[] { new { relativePath = "StudioRichHook.cs", content = UnknownCommandScriptSource } },
                levels = "L3",
            }, ct);
            Assert.Equal(HttpStatusCode.OK, l3Resp.StatusCode);
            using (var doc = JsonDocument.Parse(await l3Resp.Content.ReadAsStringAsync(ct)))
            {
                Assert.False(doc.RootElement.GetProperty("passed").GetBoolean());
                Assert.Contains(
                    doc.RootElement.GetProperty("findings").EnumerateArray(),
                    f => string.Equals(f.GetProperty("code").GetString(), "L3-UNKNOWN-COMMAND", StringComparison.Ordinal));
            }

            // 4. B6 安全策略（ScriptSafetyPolicy.CreateTimelinePolicy）拦截 System.IO.File；缺少契约入口类触发 L4-SCRIPT-ENTRY。
            var l4IoBlockedResp = await http.PostAsJsonAsync("/api/validate", new
            {
                encounterJson = encJson,
                jobJson = validJobJson,
                scripts = new[] { new { relativePath = "StudioRichHook.cs", content = IoApiScriptSource } },
                levels = "L4",
            }, ct);
            Assert.Equal(HttpStatusCode.OK, l4IoBlockedResp.StatusCode);
            using (var doc = JsonDocument.Parse(await l4IoBlockedResp.Content.ReadAsStringAsync(ct)))
            {
                Assert.False(doc.RootElement.GetProperty("passed").GetBoolean());
                Assert.Contains(
                    doc.RootElement.GetProperty("findings").EnumerateArray(),
                    f => f.GetProperty("message").GetString()?.Contains("System.IO", StringComparison.Ordinal) == true);
            }

            var l4Resp = await http.PostAsJsonAsync("/api/validate", new
            {
                encounterJson = encJson,
                jobJson = validJobJson,
                scripts = new[] { new { relativePath = "StudioRichHook.cs", content = BrokenCompileScriptSource } },
                levels = "L4",
            }, ct);
            Assert.Equal(HttpStatusCode.OK, l4Resp.StatusCode);
            using (var doc = JsonDocument.Parse(await l4Resp.Content.ReadAsStringAsync(ct)))
            {
                Assert.False(doc.RootElement.GetProperty("passed").GetBoolean());
                Assert.Contains(
                    doc.RootElement.GetProperty("findings").EnumerateArray(),
                    f => string.Equals(f.GetProperty("code").GetString(), "L4-SCRIPT-ENTRY", StringComparison.Ordinal));
            }
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public async Task SaveEndpointSupportsInplaceDeployBackupAndRejectsPathTraversal()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = CreateTempDir();
        try
        {
            var workDir = Path.Combine(tempDir, "work");
            var packsDir = Path.Combine(tempDir, "Packs");
            var workspaceDir = Path.Combine(tempDir, "StudioWorkspace");
            Directory.CreateDirectory(workDir);

            var (encJson, jobDoc, _) = CreateRichEncounterAndJob("bard");
            var encPath = Path.Combine(workDir, "studio-test.encounter.json");
            var jobPath = Path.Combine(workDir, "studio-test.job.json");
            var scriptPath = Path.Combine(workDir, "StudioRichHook.cs");

            var validJob = jobDoc with { Scripts = ["StudioRichHook.cs"] };
            var validJobJson = JobTimelineSerializer.Serialize(validJob);
            File.WriteAllText(encPath, encJson);
            File.WriteAllText(jobPath, validJobJson);
            File.WriteAllText(scriptPath, RichValidScriptSource);

            await using var server = new TimelineStudioServer(new TimelineStudioOptions
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                PacksDir = packsDir,
                WorkspaceDir = workspaceDir,
                Port = 0,
                OpenBrowser = false,
            });
            server.Start();

            using var http = new HttpClient { BaseAddress = server.BaseUri };
            http.DefaultRequestHeaders.Add("X-Studio-Token", server.AuthToken);

            // 1. 拒绝 .. 路径穿越与非法扩展名（HTTP 400）。
            var traversalResp = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "inplace",
                jobJson = validJobJson,
                jobPath = Path.Combine(workDir, "..", "escaped.job.json"),
            }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, traversalResp.StatusCode);

            var badExtResp = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "inplace",
                jobJson = validJobJson,
                jobPath = Path.Combine(workDir, "evil.dll"),
            }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, badExtResp.StatusCode);

            // 2. inplace 模式保存修改后的标题 + 脚本，并生成 .bak. 备份。
            var updatedJobJson = JobTimelineSerializer.Serialize(validJob with { Title = "Studio Test Edited" });
            var updatedScript = RichValidScriptSource.Replace("leadMs: 3000", "leadMs: 3500", StringComparison.Ordinal);

            var inplaceResp = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "inplace",
                encounterJson = encJson,
                jobJson = updatedJobJson,
                encounterPath = encPath,
                jobPath,
                scripts = new[] { new { relativePath = "StudioRichHook.cs", content = updatedScript } },
                backup = true,
            }, ct);
            Assert.Equal(HttpStatusCode.OK, inplaceResp.StatusCode);
            using (var doc = JsonDocument.Parse(await inplaceResp.Content.ReadAsStringAsync(ct)))
            {
                Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
                Assert.NotEmpty(doc.RootElement.GetProperty("backupPaths").EnumerateArray());
                // 保存后立即自动重载脚本并刷新投影（leadMs 更新为 3500），无需客户端再单独调 parse-job。
                var proj = doc.RootElement.GetProperty("projection");
                var firstWatch = proj.GetProperty("mechanicWatches")[0];
                Assert.Equal(3500L, firstWatch.GetProperty("leadMs").GetInt64());
                var scriptsArr = doc.RootElement.GetProperty("scripts");
                Assert.Contains("leadMs: 3500", scriptsArr[0].GetProperty("content").GetString());
                Assert.Contains("Studio Test Edited", doc.RootElement.GetProperty("jobJson").GetString());
            }

            var savedJob = JobTimelineSerializer.Deserialize(File.ReadAllText(jobPath));
            Assert.Equal("Studio Test Edited", savedJob.Title);
            Assert.Contains("leadMs: 3500", File.ReadAllText(scriptPath));
            Assert.NotEmpty(Directory.GetFiles(workDir, "studio-test.job.json.bak.*"));

            // 3. deploy 模式拒绝保留名 'local'，显式导出 Pack v2 受管包并支持二次覆盖导出。
            var localBlockedResp = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "deploy",
                encounterJson = encJson,
                jobJson = updatedJobJson,
                scripts = new[] { new { relativePath = "StudioRichHook.cs", content = updatedScript } },
                backup = true,
                packId = "local",
            }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, localBlockedResp.StatusCode);

            var deployResp1 = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "deploy",
                encounterJson = encJson,
                jobJson = updatedJobJson,
                scripts = new[] { new { relativePath = "StudioRichHook.cs", content = updatedScript } },
                backup = true,
                packId = "studio-pack",
            }, ct);
            Assert.Equal(HttpStatusCode.OK, deployResp1.StatusCode);

            var deployedPackDir = Path.Combine(packsDir, "studio-pack");
            var deployedDutiesDir = Path.Combine(deployedPackDir, "duties");
            var deployedEnc = Path.Combine(deployedDutiesDir, "studio-test", "timeline", "encounter.json");
            var deployedJob = Path.Combine(deployedDutiesDir, "studio-test", "timeline", "jobs", "ai.bard", "studio-test.job.json");
            var deployedScript = Path.Combine(deployedDutiesDir, "studio-test", "timeline", "jobs", "ai.bard", "StudioRichHook.cs");
            Assert.True(File.Exists(Path.Combine(deployedPackDir, "pack.json")));
            Assert.True(File.Exists(Path.Combine(deployedPackDir, "index", "duties", "studio-test.index.json")));
            Assert.True(File.Exists(Path.Combine(deployedPackDir, "index", "timeline", "studio-test", "ai.bard.shard.json")));
            Assert.True(File.Exists(deployedEnc));
            Assert.True(File.Exists(deployedJob));
            Assert.True(File.Exists(deployedScript));

            var deployResp2 = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "deploy",
                encounterJson = encJson,
                jobJson = updatedJobJson,
                scripts = new[] { new { relativePath = "StudioRichHook.cs", content = updatedScript } },
                backup = true,
                packId = "studio-pack",
            }, ct);
            Assert.Equal(HttpStatusCode.OK, deployResp2.StatusCode);
            using (var doc2 = JsonDocument.Parse(await deployResp2.Content.ReadAsStringAsync(ct)))
            {
                Assert.True(doc2.RootElement.GetProperty("ok").GetBoolean());
            }
            Assert.True(File.Exists(Path.Combine(deployedPackDir, "pack.json")));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task ComputeHashClearJobAndEncounterOnlySaveWorkEndToEnd()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = CreateTempDir();
        try
        {
            var workDir = Path.Combine(tempDir, "work");
            var packsDir = Path.Combine(tempDir, "Packs");
            var workspaceDir = Path.Combine(tempDir, "StudioWorkspace");
            Directory.CreateDirectory(workDir);

            var (encJson, _, encResult) = CreateRichEncounterAndJob("bard");
            var encPath = Path.Combine(workDir, "studio-test.encounter.json");
            var jobPath = Path.Combine(workDir, "studio-test.job.json");

            File.WriteAllText(encPath, encJson);
            JobTimelineGenerator.GenerateFiles(encJson, JobProfileLoader.Load("bard"), jobPath, new JobGenerationOptions { EncounterId = "studio-test" });

            await using var server = new TimelineStudioServer(new TimelineStudioOptions
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                PacksDir = packsDir,
                WorkspaceDir = workspaceDir,
                Port = 0,
                OpenBrowser = false,
            });
            server.Start();

            using var http = new HttpClient { BaseAddress = server.BaseUri };
            http.DefaultRequestHeaders.Add("X-Studio-Token", server.AuthToken);

            // 1. POST /api/compute-hash 返回精确的 TimelineScheduleHash，畸形 JSON 返回 HTTP 400。
            var expectedHash = TimelineScheduleHash.Of(encResult.Schedule);
            var hashResp = await http.PostAsJsonAsync("/api/compute-hash", new { encounterJson = encJson }, ct);
            Assert.Equal(HttpStatusCode.OK, hashResp.StatusCode);
            using (var doc = JsonDocument.Parse(await hashResp.Content.ReadAsStringAsync(ct)))
            {
                Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal(expectedHash, doc.RootElement.GetProperty("encounterHash").GetString());
            }

            var badHashResp = await http.PostAsJsonAsync("/api/compute-hash", new { encounterJson = "{ bad json" }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, badHashResp.StatusCode);

            // 2. POST /api/load { clearJob: true } 卸载当前职业轴并保留副本轴。
            var clearResp = await http.PostAsJsonAsync("/api/load", new { clearJob = true }, ct);
            Assert.Equal(HttpStatusCode.OK, clearResp.StatusCode);
            using (var doc = JsonDocument.Parse(await clearResp.Content.ReadAsStringAsync(ct)))
            {
                Assert.Equal(Path.GetFullPath(encPath), doc.RootElement.GetProperty("encounter").GetProperty("path").GetString());
                Assert.True(
                    !doc.RootElement.TryGetProperty("job", out var jobProp) || jobProp.ValueKind == JsonValueKind.Null,
                    doc.RootElement.GetRawText());
            }

            // 3. 仅修改副本轴事件并以 encounterJson-only 在 inplace 与 deploy 模式下保存通过 L1 校验。
            var modifiedEncJson = encJson.Replace("Opening AoE", "Opening AoE Edited");
            var inplaceEncResp = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "inplace",
                encounterJson = modifiedEncJson,
                encounterPath = encPath,
                backup = true,
            }, ct);
            Assert.Equal(HttpStatusCode.OK, inplaceEncResp.StatusCode);
            Assert.Contains("Opening AoE Edited", File.ReadAllText(encPath));
            Assert.NotEmpty(Directory.GetFiles(workDir, "studio-test.encounter.json.bak.*"));

            var deployLocalBlocked = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "deploy",
                encounterJson = modifiedEncJson,
                backup = true,
                packId = "local",
            }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, deployLocalBlocked.StatusCode);

            var deployEncResp = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "deploy",
                encounterJson = modifiedEncJson,
                backup = true,
                packId = "enc-only-pack",
            }, ct);
            Assert.Equal(HttpStatusCode.OK, deployEncResp.StatusCode);

            var deployedEnc = Path.Combine(packsDir, "enc-only-pack", "duties", "studio-test", "timeline", "encounter.json");
            Assert.True(File.Exists(deployedEnc));
            Assert.True(File.Exists(Path.Combine(packsDir, "enc-only-pack", "pack.json")));
            Assert.Contains("Opening AoE Edited", File.ReadAllText(deployedEnc));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task SwitchingEncounterViaLoadClearsIncompatibleJobAndPreservesCompatibleJob()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = CreateTempDir();
        try
        {
            var packsDir = Path.Combine(tempDir, "Packs");
            var workspaceDir = Path.Combine(tempDir, "StudioWorkspace");
            var encDirA = Path.Combine(workspaceDir, "duties", "enc-alpha", "timeline");
            var encDirB = Path.Combine(workspaceDir, "duties", "enc-beta", "timeline");
            var jobDirA = Path.Combine(encDirA, "jobs", "ai.bard");
            var jobDirB = Path.Combine(encDirB, "jobs", "ai.bard");
            Directory.CreateDirectory(encDirA);
            Directory.CreateDirectory(encDirB);
            Directory.CreateDirectory(jobDirA);
            Directory.CreateDirectory(jobDirB);

            var (encAJson, _, _) = CreateRichEncounterAndJob("bard", "enc-alpha", "Alpha Test", 1321);
            var (encBJson, _, _) = CreateRichEncounterAndJob("bard", "enc-beta", "Beta Test", 1308);
            var encAPath = Path.Combine(encDirA, "encounter.json");
            var encBPath = Path.Combine(encDirB, "encounter.json");
            var jobAPath = Path.Combine(jobDirA, "enc-alpha.job.json");
            var jobBPath = Path.Combine(jobDirB, "enc-beta.job.json");

            File.WriteAllText(encAPath, encAJson);
            File.WriteAllText(encBPath, encBJson);
            var profile = JobProfileLoader.Load("bard");
            JobTimelineGenerator.GenerateFiles(encAJson, profile, jobAPath, new JobGenerationOptions { EncounterId = "enc-alpha" });
            JobTimelineGenerator.GenerateFiles(encBJson, profile, jobBPath, new JobGenerationOptions { EncounterId = "enc-beta" });

            await using var server = new TimelineStudioServer(new TimelineStudioOptions
            {
                PacksDir = packsDir,
                WorkspaceDir = workspaceDir,
                Port = 0,
                OpenBrowser = false,
            });
            server.Start();

            using var http = new HttpClient { BaseAddress = server.BaseUri };
            http.DefaultRequestHeaders.Add("X-Studio-Token", server.AuthToken);

            // 1. 先加载 encA + jobA，断言发现列表包含两个职业轴。
            var loadAResp = await http.PostAsJsonAsync("/api/load", new { encounterPath = encAPath, jobPath = jobAPath }, ct);
            Assert.Equal(HttpStatusCode.OK, loadAResp.StatusCode);
            using (var doc = JsonDocument.Parse(await loadAResp.Content.ReadAsStringAsync(ct)))
            {
                var root = doc.RootElement;
                Assert.Equal(Path.GetFullPath(encAPath), root.GetProperty("encounter").GetProperty("path").GetString());
                Assert.Equal(Path.GetFullPath(jobAPath), root.GetProperty("job").GetProperty("path").GetString());
                Assert.Equal(2, root.GetProperty("discoveredJobs").GetArrayLength());
            }

            // 2. 切换至 encB（不传 jobPath）时，不兼容的 jobA 必须被清空。
            var switchResp = await http.PostAsJsonAsync("/api/load", new { encounterPath = encBPath }, ct);
            Assert.Equal(HttpStatusCode.OK, switchResp.StatusCode);
            using (var doc = JsonDocument.Parse(await switchResp.Content.ReadAsStringAsync(ct)))
            {
                var root = doc.RootElement;
                Assert.Equal(Path.GetFullPath(encBPath), root.GetProperty("encounter").GetProperty("path").GetString());
                Assert.True(
                    !root.TryGetProperty("job", out var jobProp) || jobProp.ValueKind == JsonValueKind.Null,
                    root.GetRawText());
            }

            // 3. 加载匹配的 encB + jobB 时，两者均保持已加载。
            var loadBResp = await http.PostAsJsonAsync("/api/load", new { encounterPath = encBPath, jobPath = jobBPath }, ct);
            Assert.Equal(HttpStatusCode.OK, loadBResp.StatusCode);
            using (var doc = JsonDocument.Parse(await loadBResp.Content.ReadAsStringAsync(ct)))
            {
                var root = doc.RootElement;
                Assert.Equal(Path.GetFullPath(encBPath), root.GetProperty("encounter").GetProperty("path").GetString());
                Assert.Equal(Path.GetFullPath(jobBPath), root.GetProperty("job").GetProperty("path").GetString());
            }
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    private static (string EncounterJson, JobTimelineDocument JobDoc, EncounterGenerationResult Encounter) CreateRichEncounterAndJob(
        string profileName,
        string encounterId = "studio-test",
        string title = "Studio Test",
        uint territoryId = 1228)
    {
        var p1 = new TimelinePhase(
            "p1",
            "Phase 1",
            null,
            [],
            [
                new TimelineEncounterEvent("p1_rw", 8_000, 1001, "Opening AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
            ],
            [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.HpBelow(75f), Priority: 10)],
            []);
        var p2 = new TimelinePhase(
            "p2",
            "Phase 2",
            null,
            [],
            [
                new TimelineEncounterEvent("p2_rw", 6_000, 1002, "Second AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p2"),
            ],
            [],
            []);

        var schedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [new TimelineTarget("boss", 19287, TimelineTargetRole.Focus, 0, null, [], 54321, "Boss")],
            [],
            [],
            new TimelinePhaseGraph("p1", [p1, p2]));

        var enc = new EncounterGenerationResult(encounterId, title, territoryId, 992, 101, 73, "7.5", schedule, [], []);
        var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
        var profile = JobProfileLoader.Load(profileName);
        var (jobDoc, _) = JobTimelineGenerator.GenerateScriptFilesFromEncounterJson(encJson, profile, new JobGenerationOptions { EncounterId = encounterId });
        return (encJson, jobDoc, enc);
    }

    private static string ResolveScheduleFixture(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "host-fixtures", "Schedules", fileName);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Fixture schedule not found: {path}", path);
        return path;
    }

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "ae-studio-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteTempDir(string path)
    {
        if (!Directory.Exists(path))
            return;
        try { Directory.Delete(path, recursive: true); }
        catch { }
    }

    [Fact]
    public async Task StudioDiscoversBundledReadOnlyAndRejectsInPlaceSaveOnBundledFile()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = CreateTempDir();
        try
        {
            var userPacks = Path.Combine(tempDir, "UserPacks");
            var bundledPacks = Path.Combine(tempDir, "BundledPacks");
            var encDir = Path.Combine(bundledPacks, "_official", "duties", "lindwurm", "timeline");
            Directory.CreateDirectory(userPacks);
            Directory.CreateDirectory(encDir);

            var fixtureEncPath = ResolveScheduleFixture("lindwurm.json");
            var bundledEncPath = Path.Combine(encDir, "encounter.json");
            var encJson = File.ReadAllText(fixtureEncPath);
            File.WriteAllText(bundledEncPath, encJson);
            File.WriteAllText(
                Path.Combine(bundledPacks, "_official", "pack.json"),
                """{"schema":"aeassist4-content-pack-v2","schemaVersion":2,"packId":"_official","origin":"official","sourceId":"_official","version":"1.0.0","priority":0,"static":[],"dutyIndexes":[],"dutyBuckets":[]}""");

            await using var server = new TimelineStudioServer(new TimelineStudioOptions
            {
                PacksDir = userPacks,
                BundledPacksDir = bundledPacks,
                EncounterPath = bundledEncPath,
                OpenBrowser = false,
            });
            server.Start();

            using var http = new HttpClient { BaseAddress = server.BaseUri };
            http.DefaultRequestHeaders.Add("X-Studio-Token", server.AuthToken);
            var stateJson = await http.GetStringAsync("/api/state", ct);
            using var stateDoc = JsonDocument.Parse(stateJson);
            var discovered = stateDoc.RootElement.GetProperty("discoveredEncounters");
            Assert.Equal(1, discovered.GetArrayLength());
            Assert.True(discovered[0].GetProperty("readOnly").GetBoolean());
            Assert.Equal("_official", discovered[0].GetProperty("packId").GetString());

            using var saveReq = new HttpRequestMessage(HttpMethod.Post, "/api/save")
            {
                Content = JsonContent.Create(new
                {
                    mode = "inplace",
                    encounterPath = bundledEncPath,
                    encounterJson = encJson,
                    backup = false,
                }),
            };
            using var saveResp = await http.SendAsync(saveReq, ct);
            Assert.Equal(HttpStatusCode.Forbidden, saveResp.StatusCode);
            var errBody = await saveResp.Content.ReadAsStringAsync(ct);
            Assert.Contains("STUDIO-READONLY-PACK", errBody, StringComparison.Ordinal);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DetectDefaultPacksDirAvoidsInstalledPluginsAndSupportsToolsLayout()
    {
        var tempDir = CreateTempDir();
        try
        {
            // 1. 独立工具包布局 Tools/TimelineSkills/cli -> DataRoot/Packs。
            var toolsCliDir = Path.Combine(tempDir, "MyData", "Tools", "TimelineSkills", "cli");
            Directory.CreateDirectory(toolsCliDir);
            Assert.Equal(
                Path.Combine(tempDir, "MyData", "Packs"),
                TimelineCliConfig.DetectDefaultPacksDir(tempDir, toolsCliDir));

            // 2. 安装目录布局 installedPlugins/AEAssist4/1.4.0.0/TimelineSkills/cli -> pluginConfigs/AEAssist4/Packs。
            var installedRoot = Path.Combine(tempDir, "XIVLauncherCN", "installedPlugins", "AEAssist4", "1.4.0.0");
            var installedCli = Path.Combine(installedRoot, "TimelineSkills", "cli");
            Directory.CreateDirectory(Path.Combine(installedRoot, "Packs"));
            Directory.CreateDirectory(installedCli);
            Assert.Equal(
                Path.Combine(tempDir, "XIVLauncherCN", "pluginConfigs", "AEAssist4", "Packs"),
                TimelineCliConfig.DetectDefaultPacksDir(tempDir, installedCli));

            // 3. Tools/runtime-paths.json 指针解析内置只读 Packs 与 ACR 目录。
            var bundledPacks = Path.Combine(installedRoot, "Packs");
            var bundledAcr = Path.Combine(installedRoot, "ACR");
            Directory.CreateDirectory(bundledAcr);
            var pointerPath = Path.Combine(tempDir, "MyData", "Tools", "runtime-paths.json");
            File.WriteAllText(pointerPath, JsonSerializer.Serialize(new
            {
                schemaVersion = 2,
                installDir = installedRoot,
                dataRootDir = Path.Combine(tempDir, "MyData"),
                packsDir = Path.Combine(tempDir, "MyData", "Packs"),
                bundledPacksDir = bundledPacks,
                bundledAcrDir = bundledAcr,
            }));
            Assert.Equal(bundledPacks, TimelineCliConfig.DetectDefaultBundledPacksDir(toolsCliDir));
            Assert.Equal(bundledAcr, TimelineCliConfig.DetectDefaultBundledAcrDir(toolsCliDir));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task StudioTreatsOfficialPackReadOnlyAndAllowsUserPackInPlaceSave()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = CreateTempDir();
        try
        {
            var userPacks = Path.Combine(tempDir, "Packs");
            var workspaceDir = Path.Combine(tempDir, "StudioWorkspace");
            var officialPackDir = Path.Combine(userPacks, "_official");
            var officialEncDir = Path.Combine(officialPackDir, "duties", "lindwurm", "timeline");
            var workspaceEncDir = Path.Combine(workspaceDir, "duties", "lindwurm", "timeline");
            Directory.CreateDirectory(officialEncDir);
            Directory.CreateDirectory(workspaceEncDir);

            var fixtureEncPath = ResolveScheduleFixture("lindwurm.json");
            var officialEncPath = Path.Combine(officialEncDir, "encounter.json");
            var workspaceEncPath = Path.Combine(workspaceEncDir, "encounter.json");
            var encJson = File.ReadAllText(fixtureEncPath);
            File.WriteAllText(officialEncPath, encJson);
            File.WriteAllText(officialPackDir + Path.DirectorySeparatorChar + "pack.json", """{"schema":"aeassist4-content-pack-v2","schemaVersion":2,"packId":"_official","origin":"official","sourceId":"_official","version":"1.0.0","priority":0,"static":[],"dutyIndexes":[],"dutyBuckets":[]}""");
            File.WriteAllText(workspaceEncPath, encJson);

            await using var server = new TimelineStudioServer(new TimelineStudioOptions
            {
                PacksDir = userPacks,
                WorkspaceDir = workspaceDir,
                EncounterPath = officialEncPath,
                OpenBrowser = false,
            });
            server.Start();

            using var http = new HttpClient { BaseAddress = server.BaseUri };
            http.DefaultRequestHeaders.Add("X-Studio-Token", server.AuthToken);

            // 发现列表区分官方只读包与可写工作区文件。
            var stateJson = await http.GetStringAsync("/api/state", ct);
            using var stateDoc = JsonDocument.Parse(stateJson);
            var discovered = stateDoc.RootElement.GetProperty("discoveredEncounters");
            var officialItem = discovered.EnumerateArray().Single(e =>
                string.Equals(e.GetProperty("path").GetString(), Path.GetFullPath(officialEncPath), StringComparison.OrdinalIgnoreCase));
            Assert.True(officialItem.GetProperty("readOnly").GetBoolean());
            Assert.Equal("_official", officialItem.GetProperty("packId").GetString());
            var workspaceItem = discovered.EnumerateArray().Single(e =>
                string.Equals(e.GetProperty("path").GetString(), Path.GetFullPath(workspaceEncPath), StringComparison.OrdinalIgnoreCase));
            Assert.False(workspaceItem.GetProperty("readOnly").GetBoolean());
            Assert.True(!workspaceItem.TryGetProperty("packId", out var pidProp) || pidProp.ValueKind == JsonValueKind.Null);

            // 官方 _official 包原位保存返回 403 STUDIO-READONLY-PACK。
            using var blockedResp = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "inplace",
                encounterPath = officialEncPath,
                encounterJson = encJson,
                backup = false,
            }, ct);
            Assert.Equal(HttpStatusCode.Forbidden, blockedResp.StatusCode);
            var errBody = await blockedResp.Content.ReadAsStringAsync(ct);
            Assert.Contains("STUDIO-READONLY-PACK", errBody, StringComparison.Ordinal);

            // StudioWorkspace 工作区文件可直接原位保存。
            using var allowedResp = await http.PostAsJsonAsync("/api/save", new
            {
                mode = "inplace",
                encounterPath = workspaceEncPath,
                encounterJson = encJson,
                backup = false,
            }, ct);
            Assert.Equal(HttpStatusCode.OK, allowedResp.StatusCode);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task DiscoveryStillScansUserAcrDirWhenStaticCapabilitiesAlreadyLoaded()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = CreateTempDir();
        try
        {
            var packsDir = Path.Combine(tempDir, "Packs");
            var capsDir = Path.Combine(tempDir, "caps");
            var userAcrDir = Path.Combine(tempDir, "UserACR");
            Directory.CreateDirectory(packsDir);
            Directory.CreateDirectory(capsDir);
            Directory.CreateDirectory(userAcrDir);

            // Seed one static capability manifest.
            File.WriteAllText(Path.Combine(capsDir, "static-job.json"), JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                acrId = "AEAssist.ACR.StaticJob",
                commands = Array.Empty<object>(),
                actions = Array.Empty<object>(),
                mutations = Array.Empty<object>(),
                hotkeys = Array.Empty<object>(),
                facts = Array.Empty<object>(),
            }));

            // Copy a real compiled ACR package (if built) into UserACR and confirm it merges alongside the static manifest.
            var builtAcrDir = TimelineCliConfig.DetectDefaultAcrDir(AppContext.BaseDirectory);
            string? samplePkg = null;
            if (!string.IsNullOrWhiteSpace(builtAcrDir) && Directory.Exists(builtAcrDir))
            {
                var firstDir = Directory.EnumerateDirectories(builtAcrDir)
                    .FirstOrDefault(d => File.Exists(Path.Combine(d, Path.GetFileName(d) + ".dll")));
                if (firstDir is not null)
                {
                    samplePkg = Path.GetFileName(firstDir);
                    var destDir = Path.Combine(userAcrDir, samplePkg);
                    Directory.CreateDirectory(destDir);
                    foreach (var file in Directory.EnumerateFiles(firstDir))
                        File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: true);
                }
            }

            await using var server = new TimelineStudioServer(new TimelineStudioOptions
            {
                PacksDir = packsDir,
                CapabilitiesDir = capsDir,
                AcrDir = userAcrDir,
                OpenBrowser = false,
            });
            server.Start();

            using var http = new HttpClient { BaseAddress = server.BaseUri };
            http.DefaultRequestHeaders.Add("X-Studio-Token", server.AuthToken);
            var stateJson = await http.GetStringAsync("/api/state?skipParse=1", ct);
            using var stateDoc = JsonDocument.Parse(stateJson);
            var caps = stateDoc.RootElement.GetProperty("capabilities");
            var acrIds = caps.EnumerateArray().Select(e => e.GetProperty("acrId").GetString()).ToArray();
            Assert.Contains("AEAssist.ACR.StaticJob", acrIds);
            if (samplePkg is not null)
                Assert.True(acrIds.Length >= 2, $"Expected user ACR '{samplePkg}' capability to merge alongside static manifest.");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }
}
