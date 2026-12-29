using System.Net;
using System.Text;
using System.Text.Json;
using AEAssist4.Timeline.Validator;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// 时间轴 CLI 零配置体验回归测试：
/// 覆盖 FFLogs 报告 URL 解析与区服推断、<see cref="TimelineCliConfig"/> 读写脱敏与凭据优先级、
/// <see cref="FflogsEncounterSampler"/> 用户配置回退以及 <see cref="TimelineDeployer"/> 目录布局、脚本复制与备份/防越界。
/// </summary>
public sealed class TimelineCliDxTests
{
    [Fact]
    public void ParseReportRefsWithRealmSupportsUrlsFragmentsMixedInputsAndRealmInference()
    {
        var globalRes = FflogsEncounterSampler.ParseReportRefsWithRealm(
            "https://www.fflogs.com/reports/abc123?fight=4&type=damage-done");
        Assert.Equal(FflogsSiteRealm.Global, globalRes.InferredRealm);
        var gRef = Assert.Single(globalRes.Refs);
        Assert.Equal("abc123", gRef.ReportCode);
        Assert.Equal(4, gRef.FightId);

        var cnRes = FflogsEncounterSampler.ParseReportRefsWithRealm(
            "https://cn.fflogs.com/reports/xyz987/#fight=12&type=damage-done");
        Assert.Equal(FflogsSiteRealm.Cn, cnRes.InferredRealm);
        var cRef = Assert.Single(cnRes.Refs);
        Assert.Equal("xyz987", cRef.ReportCode);
        Assert.Equal(12, cRef.FightId);

        var queryAndHashRes = FflogsEncounterSampler.ParseReportRefsWithRealm(
            "https://ja.fflogs.com/reports/jpCode99/?view=events#fight=7&source=1");
        Assert.Equal(FflogsSiteRealm.Global, queryAndHashRes.InferredRealm);
        var jRef = Assert.Single(queryAndHashRes.Refs);
        Assert.Equal("jpCode99", jRef.ReportCode);
        Assert.Equal(7, jRef.FightId);

        var plainRes = FflogsEncounterSampler.ParseReportRefsWithRealm("abc:5");
        Assert.Null(plainRes.InferredRealm);
        var pRef = Assert.Single(plainRes.Refs);
        Assert.Equal("abc", pRef.ReportCode);
        Assert.Equal(5, pRef.FightId);

        // CN URL 与 code:fight 混写仍保留 Cn 推断；CN 与 Global 混写则不强行推断。
        var cnWithPlain = FflogsEncounterSampler.ParseReportRefsWithRealm(
            "https://cn.fflogs.com/reports/cn1?fight=2,plain2:9");
        Assert.Equal(FflogsSiteRealm.Cn, cnWithPlain.InferredRealm);
        Assert.Equal(2, cnWithPlain.Refs.Count);

        var mixedSites = FflogsEncounterSampler.ParseReportRefsWithRealm(
            "https://cn.fflogs.com/reports/cn1?fight=2,https://www.fflogs.com/reports/gl2?fight=3");
        Assert.Null(mixedSites.InferredRealm);
        Assert.Equal(2, mixedSites.Refs.Count);
    }

    [Theory]
    [InlineData("https://www.fflogs.com/reports/abc123?fight=last")]
    [InlineData("https://cn.fflogs.com/reports/abc123")]
    [InlineData("https://www.fflogs.com/zone/rankings/62")]
    [InlineData("abc123:0")]
    public void ParseReportRefsRejectsMissingOrNonNumericFightId(string raw)
    {
        Assert.Throws<FormatException>(() => FflogsEncounterSampler.ParseReportRefsWithRealm(raw));
    }

    [Fact]
    public void TimelineCliConfigRoundTripsMasksSecretsAndDetectsDefaultPacksDir()
    {
        var tempDir = CreateTempDir();
        try
        {
            var cfgPath = Path.Combine(tempDir, "nested", "timeline-cli.json");
            var original = new TimelineCliConfig
            {
                FflogsClientId = "my-client-id",
                FflogsClientSecret = "super-secret-9876",
                FflogsRealm = "cn",
                PacksDir = Path.Combine(tempDir, "Packs"),
                CliDllPath = Path.Combine(tempDir, "cli", "AEAssist4.Timeline.Validator.dll"),
                JobProfilesDir = Path.Combine(tempDir, "job-profiles"),
                CapabilitiesDir = Path.Combine(tempDir, "capabilities"),
            };

            TimelineCliConfig.Save(original, cfgPath);
            Assert.True(File.Exists(cfgPath));

            var rawJson = File.ReadAllText(cfgPath);
            using (var doc = JsonDocument.Parse(rawJson))
            {
                Assert.Equal("my-client-id", doc.RootElement.GetProperty("fflogsClientId").GetString());
                Assert.Equal("super-secret-9876", doc.RootElement.GetProperty("fflogsClientSecret").GetString());
                Assert.Equal("cn", doc.RootElement.GetProperty("fflogsRealm").GetString());
                Assert.Equal(Path.Combine(tempDir, "Packs"), doc.RootElement.GetProperty("packsDir").GetString());
            }

            var loaded = TimelineCliConfig.Load(cfgPath);
            Assert.Equal(original, loaded);

            Assert.Equal("(unset)", TimelineCliConfig.MaskSecret(null));
            Assert.Equal("(unset)", TimelineCliConfig.MaskSecret("   "));
            Assert.Equal("***", TimelineCliConfig.MaskSecret("abcd"));
            Assert.Equal("***9876", TimelineCliConfig.MaskSecret("super-secret-9876"));

            // XIVLauncherCN 优先于 XIVLauncher；仅存在后者时返回后者；均不存在时回退 CN 默认路径。
            var appData = Path.Combine(tempDir, "AppData");
            var cnPacks = Path.Combine(appData, "XIVLauncherCN", "pluginConfigs", "AEAssist4", "Packs");
            var globalPacks = Path.Combine(appData, "XIVLauncher", "pluginConfigs", "AEAssist4", "Packs");

            Assert.Equal(cnPacks, TimelineCliConfig.DetectDefaultPacksDir(appData));

            Directory.CreateDirectory(globalPacks);
            Assert.Equal(globalPacks, TimelineCliConfig.DetectDefaultPacksDir(appData));

            Directory.CreateDirectory(cnPacks);
            Assert.Equal(cnPacks, TimelineCliConfig.DetectDefaultPacksDir(appData));

            // 当工具位于 <RuntimeRoot>/TimelineSkills/cli/ 时，默认优先打开同级 <RuntimeRoot>/Packs 与 ACR（支持平铺 AEAssist4.dll）。
            var runtimeRoot = Path.Combine(tempDir, "RuntimePlugin");
            var cliBaseDir = Path.Combine(runtimeRoot, "TimelineSkills", "cli");
            Directory.CreateDirectory(cliBaseDir);
            File.WriteAllBytes(Path.Combine(runtimeRoot, "AEAssist4.dll"), []);
            Directory.CreateDirectory(Path.Combine(runtimeRoot, "ACR"));

            Assert.Equal(Path.Combine(runtimeRoot, "Packs"), TimelineCliConfig.DetectDefaultPacksDir(appData, cliBaseDir));
            Assert.Equal(Path.Combine(runtimeRoot, "ACR"), TimelineCliConfig.DetectDefaultAcrDir(cliBaseDir));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ResolveCredentialsEnforcesExplicitEnvFileConfigPrecedence()
    {
        var tempDir = CreateTempDir();
        var prevId = Environment.GetEnvironmentVariable("FFLOGS_CLIENT_ID");
        var prevSecret = Environment.GetEnvironmentVariable("FFLOGS_CLIENT_SECRET");

        try
        {
            var cfgPath = Path.Combine(tempDir, "timeline-cli.json");
            TimelineCliConfig.Save(new TimelineCliConfig
            {
                FflogsClientId = "cfg-id",
                FflogsClientSecret = "cfg-secret",
            }, cfgPath);

            var credFilePath = Path.Combine(tempDir, "creds.json");
            File.WriteAllText(credFilePath, """{ "clientId": "file-id", "clientSecret": "file-secret" }""");

            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_ID", null);
            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_SECRET", null);

            // 4. 仅配置
            Assert.Equal(("cfg-id", "cfg-secret"), TimelineCliConfig.ResolveCredentials(null, null, null, cfgPath));

            // 3. --credentials 文件覆盖配置
            Assert.Equal(("file-id", "file-secret"), TimelineCliConfig.ResolveCredentials(null, null, credFilePath, cfgPath));

            // 2. 环境变量覆盖 --credentials 与配置
            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_ID", "env-id");
            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_SECRET", "env-secret");
            Assert.Equal(("env-id", "env-secret"), TimelineCliConfig.ResolveCredentials(null, null, credFilePath, cfgPath));

            // 1. 显式参数最高优先级
            Assert.Equal(("cli-id", "cli-secret"), TimelineCliConfig.ResolveCredentials("cli-id", "cli-secret", credFilePath, cfgPath));
        }
        finally
        {
            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_ID", prevId);
            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_SECRET", prevSecret);
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task FflogsEncounterSamplerFallsBackToTimelineCliConfigCredentials()
    {
        var tempDir = CreateTempDir();
        var prevId = Environment.GetEnvironmentVariable("FFLOGS_CLIENT_ID");
        var prevSecret = Environment.GetEnvironmentVariable("FFLOGS_CLIENT_SECRET");

        try
        {
            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_ID", null);
            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_SECRET", null);

            var cfgPath = Path.Combine(tempDir, "timeline-cli.json");
            TimelineCliConfig.Save(new TimelineCliConfig
            {
                FflogsClientId = "saved-id",
                FflogsClientSecret = "saved-secret",
                FflogsRealm = "cn",
            }, cfgPath);

            string? capturedBasicAuth = null;
            string? capturedGraphQlEndpoint = null;
            using var handler = new StubHttpHandler(req =>
            {
                if (req.RequestUri!.AbsolutePath.EndsWith("/oauth/token", StringComparison.Ordinal))
                {
                    capturedBasicAuth = req.Headers.Authorization?.Parameter;
                    return JsonResponse("""{ "access_token": "tok-123", "expires_in": 3600 }""");
                }

                capturedGraphQlEndpoint = req.RequestUri.ToString();
                var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                if (body.Contains("ReportMeta", StringComparison.Ordinal))
                {
                    return JsonResponse("""
                        {
                          "data": {
                            "reportData": {
                              "report": {
                                "zone": { "id": 62 },
                                "fights": [
                                  { "id": 4, "encounterID": 93, "name": "Synthetic Boss", "startTime": 1000, "endTime": 11000, "kill": true }
                                ],
                                "masterData": {
                                  "actors": [
                                    { "id": 99, "gameID": 12345, "name": "Boss", "type": "NPC", "subType": "Boss" }
                                  ]
                                }
                              }
                            }
                          }
                        }
                        """);
                }

                return JsonResponse("""
                    {
                      "data": {
                        "reportData": {
                          "report": {
                            "events": { "data": [], "nextPageTimestamp": null }
                          }
                        }
                      }
                    }
                    """);
            });

            var sampler = new FflogsEncounterSampler(handler);
            var bundles = await sampler.SampleAsync(
                new FflogsEncounterSampleRequest
                {
                    ExplicitReports = FflogsEncounterSampler.ParseReportRefs("https://cn.fflogs.com/reports/abc123?fight=4"),
                    Realm = FflogsSiteRealm.Cn,
                    CliConfigPath = cfgPath,
                },
                TestContext.Current.CancellationToken);

            Assert.Single(bundles);
            var expectedBasic = Convert.ToBase64String(Encoding.UTF8.GetBytes("saved-id:saved-secret"));
            Assert.Equal(expectedBasic, capturedBasicAuth);
            Assert.Equal("https://cn.fflogs.com/api/v2/client", capturedGraphQlEndpoint);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_ID", prevId);
            Environment.SetEnvironmentVariable("FFLOGS_CLIENT_SECRET", prevSecret);
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TimelineDeployerPlacesTerritoryAndDefaultLayoutsCopiesScriptsAndCreatesBackups()
    {
        var tempDir = CreateTempDir();
        try
        {
            var srcDir = Path.Combine(tempDir, "src");
            Directory.CreateDirectory(Path.Combine(srcDir, "scripts"));

            var encWithTerritoryJson = BuildEncounterJson("m7s-savage", territoryId: 1261);
            var encWithTerritoryPath = Path.Combine(srcDir, "m7s.encounter.json");
            File.WriteAllText(encWithTerritoryPath, encWithTerritoryJson);

            var encNoTerritoryPath = Path.Combine(srcDir, "generic.encounter.json");
            File.WriteAllText(encNoTerritoryPath, BuildEncounterJson("generic-boss", territoryId: null));

            var scriptRelPath = "scripts/custom_helper.cs";
            File.WriteAllText(
                Path.Combine(srcDir, "scripts", "custom_helper.cs"),
                """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class CustomHelper : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("*");
                    }
                }
                """);

            var jobPath = Path.Combine(srcDir, "m7s.job.json");
            File.WriteAllText(jobPath, BuildJobJson("ai.bard", "m7s-savage", [scriptRelPath], ComputeEncounterHash(encWithTerritoryJson)));

            var packsDir = Path.Combine(tempDir, "Packs");
            var authorDutiesDir = Path.Combine(packsDir, "author-pack", "duties");

            // 1. 携带 territoryId 的副本轴 + 职业轴 + 脚本部署（Pack v2 拍平至 duties/<dutyKey>/timeline/...）
            var res1 = TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encWithTerritoryPath,
                JobPath = jobPath,
                PacksDir = packsDir,
                PackId = "author-pack",
            });

            var expectedEnc1 = Path.Combine(authorDutiesDir, "m7s-savage", "timeline", "encounter.json");
            var expectedJob1 = Path.Combine(authorDutiesDir, "m7s-savage", "timeline", "jobs", "ai.bard", "m7s-savage.job.json");
            var expectedScript1 = Path.Combine(authorDutiesDir, "m7s-savage", "timeline", "jobs", "ai.bard", "custom_helper.cs");

            Assert.Equal(expectedEnc1, res1.EncounterTargetPath);
            Assert.Equal(expectedJob1, res1.JobTargetPath);
            Assert.Equal([expectedScript1], res1.ScriptTargetPaths);
            Assert.Empty(res1.BackupFiles);
            Assert.True(File.Exists(expectedEnc1));
            Assert.True(File.Exists(expectedJob1));
            Assert.True(File.Exists(expectedScript1));
            var deployedJobText = File.ReadAllText(expectedJob1);
            Assert.Contains("\"custom_helper.cs\"", deployedJobText, StringComparison.Ordinal);
            Assert.DoesNotContain("scripts/custom_helper.cs", deployedJobText, StringComparison.Ordinal);

            // Pack v2 布局不再生成/依赖旧 timeline/ 根与旧仓库清单 timeline-repo.json。
            Assert.False(Directory.Exists(Path.Combine(packsDir, "author-pack", "timeline")));
            Assert.False(File.Exists(Path.Combine(packsDir, "author-pack", "timeline-repo.json")));

            // 2. 再次部署同一目标应生成 .bak.<timestamp> 备份；第三次同秒部署生成唯一后缀备份。
            var res2 = TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encWithTerritoryPath,
                JobPath = jobPath,
                PacksDir = packsDir,
                PackId = "author-pack",
                Backup = true,
            });
            Assert.Equal(3, res2.BackupFiles.Count);
            foreach (var bak in res2.BackupFiles)
            {
                Assert.Contains(".bak.", bak, StringComparison.Ordinal);
                Assert.True(File.Exists(bak));
            }

            var res3 = TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encWithTerritoryPath,
                PacksDir = packsDir,
                PackId = "author-pack",
                Backup = true,
            });
            var secondEncBackup = Assert.Single(res3.BackupFiles);
            Assert.True(File.Exists(secondEncBackup));
            Assert.DoesNotContain(secondEncBackup, res2.BackupFiles);

            // 3. 缺省 territoryId 时同样按 canonical dutyKey 落入 duties/<dutyKey>/timeline/encounter.json。
            var resDefault = TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encNoTerritoryPath,
                PacksDir = packsDir,
                PackId = "author-pack",
            });
            var expectedDefaultEnc = Path.Combine(authorDutiesDir, "generic-boss", "timeline", "encounter.json");
            Assert.Equal(expectedDefaultEnc, resDefault.EncounterTargetPath);
            Assert.True(File.Exists(expectedDefaultEnc));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TimelineDeployerWritesRequestedUserPackAndRejectsReadOnlyOfficialPack()
    {
        var tempDir = CreateTempDir();
        try
        {
            var encPath = Path.Combine(tempDir, "fight.encounter.json");
            File.WriteAllText(encPath, BuildEncounterJson("fight-a", territoryId: 1261));
            var packsDir = Path.Combine(tempDir, "Packs");

            var result = TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encPath,
                PacksDir = packsDir,
                PackId = "my-pack",
            });

            var packDir = Path.Combine(packsDir, "my-pack");
            Assert.False(Directory.Exists(Path.Combine(packDir, "timeline")));
            Assert.False(File.Exists(Path.Combine(packDir, "timeline-repo.json")));
            Assert.Equal(Path.Combine(packDir, "duties", "fight-a", "timeline", "encounter.json"), result.EncounterTargetPath);
            Assert.True(File.Exists(result.EncounterTargetPath));

            // 官方 _official 只读：不能作为用户部署目标。
            var officialRejection = Assert.Throws<ArgumentException>(() => TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encPath,
                PacksDir = packsDir,
                PackId = "_official",
            }));
            Assert.Contains("_official", officialRejection.Message, StringComparison.Ordinal);

            // 保留名 local 及省略 PackId 均拒绝（M3 隔离工作区契约）。
            Assert.Throws<ArgumentException>(() => TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encPath,
                PacksDir = packsDir,
                PackId = "local",
            }));
            Assert.Throws<ArgumentException>(() => TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encPath,
                PacksDir = packsDir,
            }));

            // 非法包 id（路径穿越）同样拒绝。
            Assert.Throws<ArgumentException>(() => TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encPath,
                PacksDir = packsDir,
                PackId = "../escape",
            }));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TimelineDeployerRejectsPhaseBoundJobWhenCompanionEncounterHasNoPhaseGraph()
    {
        var tempDir = CreateTempDir();
        try
        {
            var srcDir = Path.Combine(tempDir, "src");
            var scriptsDir = Path.Combine(srcDir, "scripts");
            Directory.CreateDirectory(scriptsDir);
            File.WriteAllText(
                Path.Combine(scriptsDir, "PhaseBound.cs"),
                """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class PhaseBoundScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnPhaseEnter("p1").HoldBurst(maxDurationMs: 4000, phaseBound: true);
                    }
                }
                """);
            var encWithoutGraphJson = BuildEncounterJson("phase-bound", territoryId: 1261);
            var encPath = Path.Combine(srcDir, "phase-bound.encounter.json");
            File.WriteAllText(encPath, encWithoutGraphJson);
            var jobPath = Path.Combine(srcDir, "phase-bound.job.json");
            File.WriteAllText(jobPath, BuildPhaseBoundJobJson("phase-bound", ComputeEncounterHash(encWithoutGraphJson)));
            var packsDir = Path.Combine(tempDir, "Packs");

            var rejection = Assert.Throws<FormatException>(() => TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                PacksDir = packsDir,
                PackId = "author-pack",
            }));
            Assert.Contains("TLPL004", rejection.Message, StringComparison.Ordinal);

            // 同一对文件把配套副本轴换成带 phaseGraph 的版本即可部署。
            var encWithGraphJson = BuildEncounterJson("phase-bound", territoryId: 1261, phaseGraph: true);
            File.WriteAllText(encPath, encWithGraphJson);
            File.WriteAllText(jobPath, BuildPhaseBoundJobJson("phase-bound", ComputeEncounterHash(encWithGraphJson)));
            var deployed = TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                PacksDir = packsDir,
                PackId = "author-pack",
            });
            Assert.NotNull(deployed.JobTargetPath);
            Assert.True(File.Exists(deployed.JobTargetPath));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void ValidatorCliSupportsGenerateJobParseJobInspectAndValidate()
    {
        var tempDir = CreateTempDir();
        try
        {
            var cliDll = ResolveValidatorCliDll();
            var encPath = Path.Combine(tempDir, "cli-test.encounter.json");
            File.WriteAllText(encPath, BuildEncounterJson("cli-test", territoryId: 1261, phaseGraph: true));

            var jobPath = Path.Combine(tempDir, "cli-test.job.json");
            var (genCode, genOut, genErr) = RunCli(cliDll, $"generate-job --encounter-file \"{encPath}\" --profile bard --out \"{jobPath}\"");
            Assert.True(genCode == 0, $"generate-job failed ({genCode}): {genOut}\n{genErr}");
            Assert.True(File.Exists(jobPath));

            var projPath = Path.Combine(tempDir, "projection.json");
            var (parseCode, parseOut, parseErr) = RunCli(cliDll, $"parse-job --encounter \"{encPath}\" --job \"{jobPath}\" --out \"{projPath}\"");
            Assert.True(parseCode == 0, $"parse-job failed ({parseCode}): {parseOut}\n{parseErr}");
            using (var projDoc = JsonDocument.Parse(File.ReadAllText(projPath)))
            {
                Assert.True(projDoc.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal("cli-test", projDoc.RootElement.GetProperty("projection").GetProperty("encounterId").GetString());
            }

            var inspectPath = Path.Combine(tempDir, "inspect.md");
            var (inspCode, inspOut, inspErr) = RunCli(cliDll, $"inspect --encounter-file \"{encPath}\" --job-file \"{jobPath}\" --profile bard --out \"{inspectPath}\"");
            Assert.True(inspCode == 0, $"inspect failed ({inspCode}): {inspOut}\n{inspErr}");
            Assert.Contains("Scripts & Owned Phases", File.ReadAllText(inspectPath), StringComparison.Ordinal);

            var (valCode, valOut, valErr) = RunCli(cliDll, $"validate --level=L1,L2,L3,L4 --encounter \"{encPath}\" --job \"{jobPath}\"");
            Assert.True(valCode == 0, $"validate failed ({valCode}): {valOut}\n{valErr}");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TimelineDeployerRejectsScriptPathTraversal()
    {
        var tempDir = CreateTempDir();
        try
        {
            var srcDir = Path.Combine(tempDir, "src");
            Directory.CreateDirectory(srcDir);
            var jobPath = Path.Combine(srcDir, "bad.job.json");
            File.WriteAllText(jobPath, BuildJobJson("ai.bard", "bad-enc", ["../escape.cs"]));

            var packsDir = Path.Combine(tempDir, "Packs");
            Assert.Throws<FormatException>(() => TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                JobPath = jobPath,
                PacksDir = packsDir,
                PackId = "author-pack",
            }));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    private static string BuildEncounterJson(string id, uint? territoryId, bool phaseGraph = false)
    {
        var tidLine = territoryId is { } tid ? $"  \"territoryId\": {tid},\n" : string.Empty;
        var graphLine = phaseGraph
            ? ", \"phaseGraph\": { \"initialPhaseId\": \"p1\", \"phases\": [ { \"id\": \"p1\" } ] }"
            : string.Empty;
        return $$"""
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "{{id}}",
              "title": "Test Encounter",
            {{tidLine}}  "schedule": {
                "lengthMs": 60000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "events": []{{graphLine}}
              }
            }
            """;
    }

    private static string ComputeEncounterHash(string encounterJson)
    {
        using var doc = JsonDocument.Parse(encounterJson);
        var schedule = AEAssist4.CombatRoutine.Contracts.TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), "test.encounter.json");
        return AEAssist4.CombatRoutine.Contracts.TimelineScheduleHash.Of(schedule);
    }

    private static string BuildPhaseBoundJobJson(string encounterId, string? encounterHash = null)
    {
        var hashLine = encounterHash is { Length: > 0 } ? $"  \"encounterHash\": \"{encounterHash}\",\n" : string.Empty;
        return $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "ai.bard",
              "id": "{{encounterId}}-bard",
              "title": "Phase Bound Test",
              "encounterId": "{{encounterId}}",
            {{hashLine}}  "scripts": [ "scripts/PhaseBound.cs" ]
            }
            """;
    }

    private static string BuildJobJson(string acrId, string encounterId, IReadOnlyList<string> scripts, string? encounterHash = null)
    {
        var scriptsJson = JsonSerializer.Serialize(scripts);
        var hashLine = encounterHash is { Length: > 0 } ? $"  \"encounterHash\": \"{encounterHash}\",\n" : string.Empty;
        return $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "{{acrId}}",
              "id": "{{encounterId}}-bard",
              "title": "Test Job",
              "encounterId": "{{encounterId}}",
            {{hashLine}}  "scripts": {{scriptsJson}}
            }
            """;
    }

    private static string ResolveValidatorCliDll()
    {
        var cursor = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && !string.IsNullOrEmpty(cursor); i++)
        {
            var candidate = Path.Combine(cursor, "Output", "Tools", "Timeline.Validator", "AEAssist4.Timeline.Validator.dll");
            if (File.Exists(candidate))
                return candidate;
            cursor = Path.GetDirectoryName(cursor);
        }

        throw new FileNotFoundException("AEAssist4.Timeline.Validator.dll not found under Output/Tools/Timeline.Validator.");
    }

    private static (int ExitCode, string StdOut, string StdErr) RunCli(string dllPath, string arguments)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("dotnet", $"\"{dllPath}\" {arguments}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var proc = System.Diagnostics.Process.Start(psi)!;
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        return (proc.ExitCode, stdout, stderr);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "ae-cli-dx-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteTempDir(string path)
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
