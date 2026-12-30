using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.ContentPacks;
using CsCheck;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Formal;

/// <summary>
/// 内容包路径边界策略（<see cref="ContentPackPathPolicy"/>）对抗性属性测试与
/// 内容包生命周期服务（<see cref="ContentPackLifecycleService"/>）故障注入回滚及角色授权有状态模型测试（<c>CsCheck</c>）。
/// </summary>
[Collection(ContentPackLocatorCollection.Name)]
public sealed class ContentPackSecurityAndLifecyclePropertyTests
{
    private static readonly string[] SafeSegments =
        ["duties", "global", "m10s", "m11s", "fru", "strategies", "waymarks", "timeline", "flow", "v1_alpha", "phase-2"];

    private static readonly string[] ReservedDosDevices =
    [
        "CON", "con", "Prn", "AUX", "nul",
        "COM1", "com2", "COM9",
        "LPT1", "lpt4", "LPT9",
        "CON.json", "nul.txt", "com1.shard.json", "lpt2 .json",
    ];

    private static readonly string[] NonStaticNonOverworldRoles =
    [
        ContentPackRoles.Flow,
        ContentPackRoles.FlowScript,
        ContentPackRoles.Strategy,
        ContentPackRoles.Waymark,
        ContentPackRoles.EncounterScript,
        ContentPackRoles.EncounterAxis,
        ContentPackRoles.Forecast,
        ContentPackRoles.JobAxis,
    ];

    /// <summary>
    /// 对抗性 Windows 路径生成器验证 <see cref="ContentPackPathPolicy"/>：
    /// 任意包含 <c>..</c>、根/盘符前缀、反斜杠、NTFS ADS（<c>:stream</c>）、DOS 保留设备名、尾随点或空格、
    /// 空段/单点段或控制字符的路径必须一律拒绝且绝不产出越界路径；合法相对路径词法解析后严格受限于配置根目录内。
    /// </summary>
    [Fact]
    public void ContentPackPathPolicy_AdversarialWindowsPathsAndLexicalConfinementInvariants()
    {
        var validSegmentGen = Gen.OneOf(
            Gen.Int[0, SafeSegments.Length - 1].Select(i => SafeSegments[i]),
            Gen.Select(
                Gen.Char['a', 'z'],
                Gen.Char.AlphaNumeric.Array[1, 12].Select(chars => new string(chars)),
                (first, rest) => $"{first}{rest}")
            .Where(s => !ContentPackPathPolicy.IsDeviceName(s)));

        var validRelativePathGen = validSegmentGen.Array[1, 5].Select(segs => string.Join("/", segs));

        // 1. 合法路径正向与词法根内约束：解析结果必定严格位于 rootFull\ 之下，不滑向同前缀兄弟目录。
        Gen.Select(
            Gen.OneOf(Gen.Const(@"C:\ae4\packs\alpha"), Gen.Const(@"C:\ae4\packs\alpha\"), Gen.Const(@"D:\Temp\pack-root")),
            validRelativePathGen)
        .Sample(pair =>
        {
            var (root, relPath) = pair;
            Assert.True(ContentPackPathPolicy.TryValidateRelativePath(relPath, out var valCode, out _));
            Assert.Equal(string.Empty, valCode);

            Assert.True(ContentPackPathPolicy.TryResolveWithinRootLexical(root, relPath, out var fullPath, out var lexCode, out _));
            Assert.Equal(string.Empty, lexCode);

            var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            var normalizedCandidate = Path.GetFullPath(fullPath);
            Assert.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, normalizedCandidate, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual(normalizedRoot, normalizedCandidate, StringComparer.OrdinalIgnoreCase);
        }, iter: 250, threads: 1);

        // 2. 对抗性 Windows 变异路径：每一种攻击向量均须被 TryValidateRelativePath 与 TryResolveWithinRootLexical 双重拒绝。
        var adversarialPathGen = Gen.OneOf(
            // (a) .. 穿越段
            Gen.Select(validRelativePathGen, Gen.Int[0, 3], (basePath, mode) => mode switch
            {
                0 => "../" + basePath,
                1 => basePath + "/..",
                2 => "duties/m10s/../../../pack.json",
                _ => basePath.Contains('/', StringComparison.Ordinal)
                    ? basePath.Replace("/", "/../", StringComparison.Ordinal)
                    : basePath + "/../escape.json",
            }),
            // (b) 盘符、根前缀与 UNC 路径
            Gen.Select(Gen.Char['A', 'Z'], validRelativePathGen, Gen.Int[0, 3], (drive, rel, mode) => mode switch
            {
                0 => $"{drive}:/{rel}",
                1 => $"{char.ToLowerInvariant(drive)}:{rel}",
                2 => "/" + rel,
                _ => @"\\server\share\" + rel,
            }),
            // (c) 反斜杠分隔符混入
            validSegmentGen.Array[2, 4].Select(segs => string.Join(@"\", segs)),
            // (d) NTFS Alternate Data Streams (:stream / :$DATA)
            Gen.Select(validRelativePathGen, Gen.OneOf(Gen.Const(":$DATA"), Gen.Const(":zone.identifier"), Gen.Const(":evil")),
                (rel, stream) => rel + stream),
            // (e) Windows DOS 保留设备名（含大小写与扩展名变体）
            Gen.Select(
                validSegmentGen,
                Gen.Int[0, ReservedDosDevices.Length - 1].Select(i => ReservedDosDevices[i]),
                validSegmentGen,
                Gen.Int[0, 2],
                (pre, dev, post, pos) => pos switch
                {
                    0 => $"{dev}/{post}",
                    1 => $"{pre}/{dev}/{post}",
                    _ => $"{pre}/{dev}",
                }),
            // (f) 段尾点或段尾空格（Windows Win32 规范化截断绕过向量）
            Gen.Select(validSegmentGen, validSegmentGen, Gen.OneOf(Gen.Const("."), Gen.Const(" "), Gen.Const(".. "), Gen.Const(" .")),
                (a, b, suffix) => $"{a}{suffix}/{b}"),
            // (g) 控制字符（含 NUL \0、换行、DEL 与 C1 控制字符）
            Gen.Select(
                validRelativePathGen,
                Gen.OneOf(Gen.Int[0, 31], Gen.Const(127), Gen.Int[128, 159]).Select(c => (char)c),
                (rel, ctrl) => $"{rel}{ctrl}.json"),
            // (h) 空串、纯空白、单点段与连续斜杠
            Gen.OneOf(
                Gen.Const(string.Empty),
                Gen.Const("   "),
                Gen.Const("."),
                Gen.Const("duties/./m10s/strategies.json"),
                Gen.Const("duties//m10s/strategies.json"),
                Gen.Const("duties/m10s/strategies.json/")));

        adversarialPathGen.Sample(maliciousPath =>
        {
            var valid = ContentPackPathPolicy.TryValidateRelativePath(maliciousPath, out var code, out _);
            Assert.False(valid);
            Assert.False(string.IsNullOrEmpty(code));

            var lexical = ContentPackPathPolicy.TryResolveWithinRootLexical(@"C:\ae4\packs\alpha", maliciousPath, out var resolvedLexical, out var lexCode, out _);
            Assert.False(lexical);
            Assert.Equal(string.Empty, resolvedLexical);
            Assert.False(string.IsNullOrEmpty(lexCode));

            var full = ContentPackPathPolicy.TryResolveWithinRoot(@"C:\ae4\packs\alpha", maliciousPath, out var resolvedFull, out var fullCode, out _);
            Assert.False(full);
            Assert.Equal(string.Empty, resolvedFull);
            Assert.False(string.IsNullOrEmpty(fullCode));
        }, iter: 350, threads: 1);
    }

    /// <summary>
    /// 随机角色/副本键/前缀组合验证 <see cref="ContentPackPathPolicy.TryValidateContentEntryPath"/> 与 <see cref="ContentPackPathPolicy.IsValidPackId"/>：
    /// 非官方包一律拒绝 <c>overworld</c> 路径与 <c>overworldScript</c> 角色；<c>pack.json</c>/<c>index/</c>/<c>shards/</c>/<c>timeline/</c> 恒禁止；
    /// 保留包名（除唯一特例 <c>_official</c> 外）一律拒绝。
    /// </summary>
    [Fact]
    public void ContentPackPathPolicy_RolePrefixOverworldAndPackIdInvariants()
    {
        var roleGen = Gen.OneOf(
            Gen.Const(ContentPackRoles.Static),
            Gen.Const(ContentPackRoles.OverworldScript),
            Gen.Int[0, NonStaticNonOverworldRoles.Length - 1].Select(i => NonStaticNonOverworldRoles[i]));

        var dutyGen = Gen.OneOf(Gen.Const("@global"), Gen.Const("m10s"), Gen.Const("m11s"), Gen.Const("ow_tural"));
        var variantGen = Gen.OneOf(Gen.Const("default"), Gen.Const("overworld/registry"), Gen.Const("duties/manifest"));

        var pathGen = Gen.OneOf(
            Gen.Const("global/duties/manifest.json"),
            Gen.Const("global/overworld/overworld.json"),
            Gen.Const("global/overworld/scripts/ow_tural"),
            Gen.Const("global/overworld/scripts/m10s"),
            Gen.Const("duties/overworld/legacy.json"),
            Gen.Const("duties/m10s/strategies.json"),
            Gen.Const("duties/m11s/waymarks.json"),
            Gen.Const("pack.json"),
            Gen.Const("index/duties/m10s.index.json"),
            Gen.Const("shards/m10s.json"),
            Gen.Const("timeline/m10s.json"));

        Gen.Select(roleGen, dutyGen, variantGen, pathGen, Gen.Bool).Sample(t =>
        {
            var (role, dutyKey, variant, path, isOfficial) = t;
            var ok = ContentPackPathPolicy.TryValidateContentEntryPath(
                role,
                dutyKey,
                path,
                out var code,
                out _,
                allowOfficialOverworld: isOfficial,
                variant: variant);

            // 系统/遗留根前缀在任何包、任何角色下均绝不允许作为内容条目路径。
            if (path is "pack.json"
                || path.StartsWith("index/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("shards/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("timeline/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("duties/overworld/", StringComparison.OrdinalIgnoreCase))
            {
                Assert.False(ok);
                return;
            }

            // 非官方包严禁任何 overworld 路径或 overworldScript 角色。
            if (!isOfficial
                && (role == ContentPackRoles.OverworldScript || ContentPackPathPolicy.IsOverworldPath(path)))
            {
                Assert.False(ok);
                Assert.Equal("OVERWORLD_NOT_INDEXABLE", code);
                return;
            }

            // 官方包 overworld 也仅允许唯一静态注册表与规范脚本目录两种精确形态。
            if (isOfficial && (role == ContentPackRoles.OverworldScript || ContentPackPathPolicy.IsOverworldPath(path)))
            {
                var expectedOfficialOverworld =
                    (role == ContentPackRoles.Static
                        && dutyKey == "@global"
                        && variant == "overworld/registry"
                        && path == "global/overworld/overworld.json")
                    || (role == ContentPackRoles.OverworldScript
                        && dutyKey != "@global"
                        && path == $"global/overworld/scripts/{dutyKey}");
                Assert.Equal(expectedOfficialOverworld, ok);
                return;
            }

            if (role == ContentPackRoles.Static)
            {
                Assert.Equal(path.StartsWith("global/", StringComparison.Ordinal), ok);
            }
            else
            {
                var expectedDutyScoped = path.StartsWith($"duties/{dutyKey}/", StringComparison.OrdinalIgnoreCase);
                Assert.Equal(expectedDutyScoped, ok);
            }
        }, iter: 300, threads: 1);

        // PackId 保留名与下划线起始不变量：仅精确小写 "_official" 允许下划线起始，其余保留名全大小写拒绝。
        var badPackIdGen = Gen.OneOf(
            Gen.Const(string.Empty),
            Gen.Const("_OFFICIAL"),
            Gen.Const("_custom"),
            Gen.Const(".hidden"),
            Gen.Const("-leading-dash"),
            Gen.Const("_baseline"),
            Gen.Const("LOCAL"),
            Gen.Const("Encounters"),
            Gen.Const("jobs"),
            Gen.Const("DEFAULT"),
            Gen.Const("Tools"),
            Gen.Const(new string('a', 65)),
            Gen.Const("bad/pack"),
            Gen.Const("bad:pack"));

        badPackIdGen.Sample(badId =>
        {
            Assert.False(ContentPackPathPolicy.IsValidPackId(badId, out var reason));
            Assert.False(string.IsNullOrEmpty(reason));
        }, iter: 100, threads: 1);
    }

    private enum LifecycleOpKind : byte
    {
        InstallOrUpdate = 0,
        InstallFaultIo = 1,
        InstallFaultInvalidOp = 2,
        InstallCorruptSource = 3,
        SpoofOfficialAttempt = 4,
        UninstallPack = 5,
        AuthorizePack = 6,
        RevokeRole = 7,
        RevokePack = 8,
        SaveDraft = 9,
        AuthorizeDraft = 10,
        RebaseDraft = 11,
        DeleteDraft = 12,
        RestartService = 13,
    }

    private readonly record struct LifecycleOp(
        LifecycleOpKind Kind,
        byte PackIdx,
        byte VersionIdx,
        byte CharIdx,
        byte RoleMask,
        byte VariantIdx);

    private readonly record struct PackSourceFixture(
        string PackId,
        string Version,
        string SourceDir,
        string ManifestSha256,
        string StrategyTag);

    private sealed record InstalledPackModel(string Version, string ContentHash, string StrategyTag);

    private sealed record DraftModel(
        string DraftId,
        string BasePackId,
        string BaseVersion,
        string BaseHash,
        string FileSha256,
        string ContentTag)
    {
        public string ComputeDraftHash()
        {
            var payload = $"{BasePackId}|{BaseVersion}|{BaseHash}\nbundle\0duties/m10s/strategies.json\0{FileSha256}\n";
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        }
    }

    private sealed record AuthModel(string Version, string ContentHash, HashSet<string> Roles);

    /// <summary>
    /// 有状态故障注入属性测试：对临时 <c>packsRoot</c> 施加随机安装/升级、<c>beforeCommit</c> 异常注入（<see cref="IOException"/> /
    /// <see cref="InvalidOperationException"/>）、损坏源包、伪造 <c>_official</c>、卸载、多 <c>ContentId</c> 角色授权/撤权、
    /// 本地稿保存/<see cref="ContentPackLifecycleService.RebaseLocalDraft"/> 与服务重启，逐拍对账内存参考模型。
    /// </summary>
    [Fact]
    public void ContentPackLifecycleService_StatefulFaultInjectionAndMultiCharacterAuthorizationModel()
    {
        const string strategyRelPath = "m10s/strategies.json";
        const string strategyBundlePath = "duties/" + strategyRelPath;
        const string waymarkRelPath = "m10s/waymarks.json";
        const string waymarkBundlePath = "duties/" + waymarkRelPath;

        ulong[] characters = [0UL, 0x1111_2222_3333_4444UL, 0x5555_6666_7777_8888UL, 0x9999_AAAA_BBBB_CCCCUL];
        string[] packIds = ["alpha", "beta"];

        using var outerTemp = new ContentPackTestFixtures.TempDirectory("formal-lifecycle");

        // 预构建只读源包夹具，使每轮随机状态机在真实磁盘事务上快速执行。
        var fixtures = new PackSourceFixture[packIds.Length, 3];
        string[] versions = ["1.0.0", "2.0.0", "3.0.0"];
        for (var p = 0; p < packIds.Length; p++)
        {
            for (var v = 0; v < versions.Length; v++)
            {
                var tag = $"{packIds[p]}-v{v + 1}";
                var dir = BuildValidManagedSource(
                    outerTemp.Path,
                    $"src-{packIds[p]}-v{v + 1}",
                    packIds[p],
                    "managed",
                    versions[v],
                    strategyRelPath,
                    strategyBundlePath,
                    waymarkRelPath,
                    waymarkBundlePath,
                    tag);
                var sha = ContentPackPathPolicy.Sha256File(Path.Combine(dir, "pack.json"));
                fixtures[p, v] = new PackSourceFixture(packIds[p], versions[v], dir, sha, tag);
            }
        }

        // 损坏源包（文件篡改导致 SHA-256 失配）与三种伪造官方包向量。
        var corruptDir = BuildValidManagedSource(
            outerTemp.Path, "src-alpha-corrupt", "alpha", "managed", "9.9.9",
            strategyRelPath, strategyBundlePath, waymarkRelPath, waymarkBundlePath, "corrupt");
        File.WriteAllText(Path.Combine(corruptDir, "duties", "m10s", "strategies.json"), "{\"tampered\":true}");

        var spoofPackIdDir = BuildValidManagedSource(
            outerTemp.Path, "src-spoof-id", "_official", "managed", "1.0.0",
            strategyRelPath, strategyBundlePath, waymarkRelPath, waymarkBundlePath, "spoof-id");
        var spoofBothDir = BuildValidManagedSource(
            outerTemp.Path, "src-spoof-both", "_official", "official", "1.0.0",
            strategyRelPath, strategyBundlePath, waymarkRelPath, waymarkBundlePath, "spoof-both");
        var spoofOriginOnAlphaDir = BuildValidManagedSource(
            outerTemp.Path, "src-spoof-origin", "alpha", "official", "9.0.0",
            strategyRelPath, strategyBundlePath, waymarkRelPath, waymarkBundlePath, "spoof-origin");

        var opGen = Gen.Select(
            Gen.Byte[0, 13].Select(b => (LifecycleOpKind)b),
            Gen.Byte[0, 1],
            Gen.Byte[0, 2],
            Gen.Byte[0, 3],
            Gen.Byte[1, 3],
            Gen.Byte[0, 2],
            (kind, pIdx, vIdx, cIdx, roleMask, varIdx) =>
                new LifecycleOp(kind, pIdx, vIdx, cIdx, roleMask, varIdx));

        var runCounter = 0;
        opGen.Array[10, 18].Sample(ops =>
        {
            var runId = ++runCounter;
            var runRoot = Path.Combine(outerTemp.Path, $"run-{runId}");
            var packsRoot = Path.Combine(runRoot, "user-packs");

            // 在用户可写 packsRoot 内预置未受信任的伪造 _official 目录，验证信任锚始终拒绝且绝不将其列为受管包。
            var untrustedInPacksOfficial = Path.Combine(packsRoot, "_official");
            _ = BuildValidManagedSource(
                packsRoot, "_official", "_official", "official", "1.0.0",
                strategyRelPath, strategyBundlePath, waymarkRelPath, waymarkBundlePath, "untrusted-in-user-packs");
            var untrustedManifestSha = ContentPackPathPolicy.Sha256File(Path.Combine(untrustedInPacksOfficial, "pack.json"));

            var service = new ContentPackLifecycleService(packsRoot, untrustedInPacksOfficial);
            try
            {
                var installedModel = new Dictionary<string, InstalledPackModel>(StringComparer.OrdinalIgnoreCase);
                var draftsModel = new Dictionary<string, DraftModel>(StringComparer.OrdinalIgnoreCase);
                var authModel = new Dictionary<(ulong Cid, string TargetId), AuthModel>();

                foreach (var op in ops)
                {
                    var packId = packIds[op.PackIdx];
                    var draftId = $"draft-{packId}";
                    var fx = fixtures[op.PackIdx, op.VersionIdx];
                    var cid = characters[op.CharIdx];
                    var roles = DecodeRoles(op.RoleMask);

                    switch (op.Kind)
                    {
                        case LifecycleOpKind.InstallOrUpdate:
                        {
                            var hadPrev = installedModel.ContainsKey(packId);
                            var res = service.InstallPack(fx.SourceDir);
                            Assert.True(res.Succeeded, res.Error);
                            Assert.Equal(hadPrev, res.WasUpdate);
                            Assert.Equal(fx.Version, res.Version);
                            Assert.Equal(fx.ManifestSha256, res.ContentHash);
                            installedModel[packId] = new InstalledPackModel(fx.Version, fx.ManifestSha256, fx.StrategyTag);
                            break;
                        }

                        case LifecycleOpKind.InstallFaultIo:
                        case LifecycleOpKind.InstallFaultInvalidOp:
                        {
                            var prevSnapshot = installedModel.TryGetValue(packId, out var prev) ? prev : null;
                            var res = service.InstallPack(
                                fx.SourceDir,
                                beforeCommit: _ => throw (op.Kind == LifecycleOpKind.InstallFaultIo
                                    ? new IOException("injected io fault")
                                    : new InvalidOperationException("injected state fault")));

                            Assert.False(res.Succeeded);
                            Assert.Equal(prevSnapshot is not null, res.WasUpdate);

                            // 原子回滚不变量：失败安装/升级不得留下半成品，旧版本与哈希必须原封不动。
                            if (prevSnapshot is null)
                            {
                                Assert.False(Directory.Exists(service.ManagedPackDirectory(packId)));
                                Assert.False(service.TryGetInstalledPackInfo(packId, out _, out _, out _));
                            }
                            else
                            {
                                Assert.True(service.TryGetInstalledPackInfo(packId, out var verAfter, out var hashAfter, out var errAfter), errAfter);
                                Assert.Equal(prevSnapshot.Version, verAfter);
                                Assert.Equal(prevSnapshot.ContentHash, hashAfter);
                                var diskContent = File.ReadAllText(Path.Combine(service.ManagedPackDirectory(packId), "duties", "m10s", "strategies.json"));
                                Assert.Contains($"\"{prevSnapshot.StrategyTag}\"", diskContent, StringComparison.Ordinal);
                            }
                            break;
                        }

                        case LifecycleOpKind.InstallCorruptSource:
                        {
                            var prevAlpha = installedModel.TryGetValue("alpha", out var prev) ? prev : null;
                            var res = service.InstallPack(corruptDir);
                            Assert.False(res.Succeeded);
                            if (prevAlpha is null)
                            {
                                Assert.False(service.TryGetInstalledPackInfo("alpha", out _, out _, out _));
                            }
                            else
                            {
                                Assert.True(service.TryGetInstalledPackInfo("alpha", out var verAfter, out var hashAfter, out _));
                                Assert.Equal(prevAlpha.Version, verAfter);
                                Assert.Equal(prevAlpha.ContentHash, hashAfter);
                            }
                            break;
                        }

                        case LifecycleOpKind.SpoofOfficialAttempt:
                        {
                            var spoofSource = op.VariantIdx switch
                            {
                                0 => spoofPackIdDir,
                                1 => spoofBothDir,
                                _ => spoofOriginOnAlphaDir,
                            };
                            var prevAlpha = installedModel.TryGetValue("alpha", out var prev) ? prev : null;
                            var spoofRes = service.InstallPack(spoofSource);
                            Assert.False(spoofRes.Succeeded);
                            Assert.False(service.UninstallPack("_official"));
                            Assert.Null(service.SaveLocalDraft("_official", "draft-official", "bundle", strategyBundlePath, "{}"));

                            // 若伪造包借用了已安装受管包 id（如 alpha + origin="official"），已安装的真实 alpha 也绝不可被覆盖。
                            if (prevAlpha is not null)
                            {
                                Assert.True(service.TryGetInstalledPackInfo("alpha", out var verAfter, out var hashAfter, out _));
                                Assert.Equal(prevAlpha.Version, verAfter);
                                Assert.Equal(prevAlpha.ContentHash, hashAfter);
                            }
                            break;
                        }

                        case LifecycleOpKind.UninstallPack:
                        {
                            var existed = installedModel.Remove(packId);
                            var uninstalled = service.UninstallPack(packId);
                            Assert.Equal(existed, uninstalled);
                            if (existed)
                            {
                                foreach (var key in authModel.Keys.Where(k => string.Equals(k.TargetId, packId, StringComparison.OrdinalIgnoreCase)).ToArray())
                                    authModel.Remove(key);
                            }
                            break;
                        }

                        case LifecycleOpKind.AuthorizePack:
                        {
                            var rec = service.AuthorizePack(packId, roles, cid);
                            if (cid == 0UL || !installedModel.TryGetValue(packId, out var inst))
                            {
                                Assert.Null(rec);
                            }
                            else
                            {
                                Assert.NotNull(rec);
                                Assert.Equal(inst.Version, rec!.Version);
                                Assert.Equal(inst.ContentHash, rec.ContentHash);
                                Assert.Equal(cid, rec.CharacterContentId);
                                authModel[(cid, packId)] = new AuthModel(inst.Version, inst.ContentHash, new HashSet<string>(roles, StringComparer.Ordinal));
                            }
                            break;
                        }

                        case LifecycleOpKind.RevokeRole:
                        {
                            var roleToRevoke = roles[0];
                            var revoked = service.RevokeRole(packId, roleToRevoke, cid);
                            if (cid != 0UL && authModel.TryGetValue((cid, packId), out var existingAuth) && existingAuth.Roles.Remove(roleToRevoke))
                            {
                                Assert.True(revoked);
                                if (existingAuth.Roles.Count == 0)
                                    authModel.Remove((cid, packId));
                            }
                            else
                            {
                                Assert.False(revoked);
                            }
                            break;
                        }

                        case LifecycleOpKind.RevokePack:
                        {
                            var revoked = service.RevokePack(packId, cid);
                            var expectedRevoked = cid != 0UL && authModel.Remove((cid, packId));
                            Assert.Equal(expectedRevoked, revoked);
                            break;
                        }

                        case LifecycleOpKind.SaveDraft:
                        {
                            var draftTag = $"draft-{packId}-edit-{op.VariantIdx}";
                            var draftContent = $"{{\"strategies\":[{{\"strategyId\":\"default\",\"tag\":\"{draftTag}\"}}]}}";
                            var draftState = service.SaveLocalDraft(packId, draftId, "bundle", strategyBundlePath, draftContent);

                            var canSave = installedModel.TryGetValue(packId, out var baseInst)
                                && (!draftsModel.TryGetValue(draftId, out var prevDraft)
                                    || (string.Equals(prevDraft.BasePackId, packId, StringComparison.OrdinalIgnoreCase)
                                        && string.Equals(prevDraft.BaseHash, baseInst.ContentHash, StringComparison.Ordinal)));

                            if (!canSave)
                            {
                                Assert.Null(draftState);
                            }
                            else
                            {
                                Assert.NotNull(draftState);
                                Assert.Equal(ContentPackDraftStatus.Active, draftState!.Status);
                                var fileSha = ContentPackPathPolicy.Sha256Utf8(draftContent);
                                draftsModel[draftId] = new DraftModel(draftId, packId, baseInst!.Version, baseInst.ContentHash, fileSha, draftTag);
                            }
                            break;
                        }

                        case LifecycleOpKind.AuthorizeDraft:
                        {
                            var rec = service.AuthorizeDraft(draftId, roles, cid);
                            if (cid == 0UL || !draftsModel.TryGetValue(draftId, out var dm))
                            {
                                Assert.Null(rec);
                            }
                            else
                            {
                                Assert.NotNull(rec);
                                var dHash = dm.ComputeDraftHash();
                                Assert.Equal(dHash, rec!.ContentHash);
                                authModel[(cid, draftId)] = new AuthModel("draft", dHash, new HashSet<string>(roles, StringComparer.Ordinal));
                            }
                            break;
                        }

                        case LifecycleOpKind.RebaseDraft:
                        {
                            var rebased = service.RebaseLocalDraft(draftId, cid);
                            if (!draftsModel.TryGetValue(draftId, out var dm) || !installedModel.TryGetValue(dm.BasePackId, out var curBase))
                            {
                                Assert.Null(rebased);
                            }
                            else
                            {
                                Assert.NotNull(rebased);
                                Assert.Equal(ContentPackDraftStatus.Active, rebased!.Status);
                                Assert.Equal(curBase.Version, rebased.BaseVersion);
                                Assert.Equal(curBase.ContentHash, rebased.BaseHash);
                                draftsModel[draftId] = dm with { BaseVersion = curBase.Version, BaseHash = curBase.ContentHash };

                                // Rebase 必须清空所有角色上的旧草稿授权，防止未重审自动延续权限。
                                foreach (var key in authModel.Keys.Where(k => string.Equals(k.TargetId, draftId, StringComparison.OrdinalIgnoreCase)).ToArray())
                                    authModel.Remove(key);
                            }
                            break;
                        }

                        case LifecycleOpKind.DeleteDraft:
                        {
                            var existed = draftsModel.Remove(draftId);
                            var deleted = service.DeleteLocalDraft(draftId);
                            Assert.Equal(existed, deleted);
                            if (existed)
                            {
                                foreach (var key in authModel.Keys.Where(k => string.Equals(k.TargetId, draftId, StringComparison.OrdinalIgnoreCase)).ToArray())
                                    authModel.Remove(key);
                            }
                            break;
                        }

                        case LifecycleOpKind.RestartService:
                        {
                            service.Dispose();
                            service = new ContentPackLifecycleService(packsRoot, untrustedInPacksOfficial);
                            break;
                        }
                    }

                    // ── 每步全面状态与安全不变量对账 ──
                    // A. _official 永不信任用户目录伪造副本、永不出现在受管包列表、磁盘文件哈希不变。
                    Assert.Null(service.TrustedOfficialPackDirectory);
                    Assert.DoesNotContain("_official", service.ListInstalledPacks());
                    Assert.Equal(untrustedManifestSha, ContentPackPathPolicy.Sha256File(Path.Combine(untrustedInPacksOfficial, "pack.json")));

                    // B. 已安装受管包集合、版本与哈希完全匹配参考模型。
                    var expectedInstalledIds = installedModel.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray();
                    Assert.Equal(expectedInstalledIds, service.ListInstalledPacks());

                    foreach (var pid in packIds)
                    {
                        var hasInfo = service.TryGetInstalledPackInfo(pid, out var actualVer, out var actualHash, out _);
                        if (installedModel.TryGetValue(pid, out var expInst))
                        {
                            Assert.True(hasInfo);
                            Assert.Equal(expInst.Version, actualVer);
                            Assert.Equal(expInst.ContentHash, actualHash);
                        }
                        else
                        {
                            Assert.False(hasInfo);
                        }

                        // C. 按 ContentId 角色隔离 + 版本/哈希绑定的受管包授权不变量。
                        foreach (var checkCid in characters)
                        {
                            Assert.False(service.IsRoleAuthorized("_official", ContentPackRoles.Strategy, checkCid));

                            foreach (var checkRole in new[] { ContentPackRoles.Strategy, ContentPackRoles.Waymark })
                            {
                                var expectedAuthorized = checkCid != 0UL
                                    && installedModel.TryGetValue(pid, out var cur)
                                    && authModel.TryGetValue((checkCid, pid), out var auth)
                                    && auth.Roles.Contains(checkRole)
                                    && auth.Version == cur.Version
                                    && auth.ContentHash == cur.ContentHash;

                                Assert.Equal(expectedAuthorized, service.IsRoleAuthorized(pid, checkRole, checkCid));
                            }
                        }

                        // D. 本地稿 Active/Disabled 状态与草稿授权失效不变量。
                        var did = $"draft-{pid}";
                        var actualDraft = service.GetDraftState(did);
                        if (!draftsModel.TryGetValue(did, out var expDraft))
                        {
                            Assert.Null(actualDraft);
                        }
                        else
                        {
                            Assert.NotNull(actualDraft);
                            var expectedActive = installedModel.TryGetValue(expDraft.BasePackId, out var curBase)
                                && curBase.Version == expDraft.BaseVersion
                                && curBase.ContentHash == expDraft.BaseHash;
                            Assert.Equal(
                                expectedActive ? ContentPackDraftStatus.Active : ContentPackDraftStatus.Disabled,
                                actualDraft!.Status);

                            var expectedDraftHash = expDraft.ComputeDraftHash();
                            foreach (var checkCid in characters)
                            {
                                var expectedDraftAuth = checkCid != 0UL
                                    && expectedActive
                                    && authModel.TryGetValue((checkCid, did), out var dAuth)
                                    && dAuth.Roles.Contains(ContentPackRoles.Strategy)
                                    && dAuth.ContentHash == expectedDraftHash;

                                Assert.Equal(expectedDraftAuth, service.IsDraftRoleAuthorized(did, ContentPackRoles.Strategy, checkCid));
                                var resolvedDraft = service.TryResolveDraftFile(
                                    did, ContentPackRoles.Strategy, "bundle", strategyBundlePath, checkCid, out var draftFilePath, out _);
                                Assert.Equal(expectedDraftAuth, resolvedDraft);
                                if (resolvedDraft)
                                    Assert.Contains($"\"{expDraft.ContentTag}\"", File.ReadAllText(draftFilePath!), StringComparison.Ordinal);
                            }
                        }
                    }
                }
            }
            finally
            {
                service.Dispose();
            }
        }, iter: 16, threads: 1);
    }

    private static string[] DecodeRoles(byte mask) => (mask & 0x3) switch
    {
        1 => [ContentPackRoles.Strategy],
        2 => [ContentPackRoles.Waymark],
        _ => [ContentPackRoles.Strategy, ContentPackRoles.Waymark],
    };

    private static string BuildValidManagedSource(
        string parentDir,
        string folderName,
        string packId,
        string origin,
        string version,
        string strategyRelPath,
        string strategyBundlePath,
        string waymarkRelPath,
        string waymarkBundlePath,
        string tag)
    {
        var sourceDir = Path.Combine(parentDir, folderName);
        var dutiesDir = Path.Combine(sourceDir, "duties");
        Directory.CreateDirectory(dutiesDir);

        var stratSha = ContentPackTestFixtures.WriteFile(
            dutiesDir,
            strategyRelPath,
            $"{{\"strategies\":[{{\"strategyId\":\"default\",\"tag\":\"{tag}\"}}]}}");
        var waymarkSha = ContentPackTestFixtures.WriteFile(
            dutiesDir,
            waymarkRelPath,
            $"{{\"mapId\":1071,\"presets\":[{{\"strategyId\":\"default\",\"tag\":\"{tag}\"}}]}}");

        JsonObject[] entries =
        [
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", strategyBundlePath, stratSha, e => e["strategyId"] = "default"),
            ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Waymark, "default", "bundle", waymarkBundlePath, waymarkSha, e =>
            {
                e["strategyId"] = "default";
                e["mapId"] = 1071;
            }),
        ];

        ContentPackTestFixtures.WritePackV2(sourceDir, packId, origin, packId, entries, version);
        return sourceDir;
    }
}
