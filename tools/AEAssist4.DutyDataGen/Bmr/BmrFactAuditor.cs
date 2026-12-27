using System.Globalization;
using System.Numerics;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// 对 BMR 规范化事实（<see cref="BmrBossFact"/>）与 AE4 阶段事实（<see cref="Ae4StageFact"/>）
/// 执行分级语义 diff，输出 P0/P1/P2 审计发现列表。
/// </summary>
internal static class BmrFactAuditor
{
    /// <summary>对比单个副本下全部 BMR Boss 模块与 AE4 阶段事实，并累加到 <paramref name="report"/>。</summary>
    public static void AuditDuty(
        string dutyKey,
        uint territoryId,
        uint cfcId,
        IReadOnlyList<BmrBossFact> bmrBosses,
        IReadOnlyList<Ae4StageFact> ae4Stages,
        AuditReport report)
    {
        report.DutiesAudited++;
        var usedStages = new HashSet<Ae4StageFact>();

        foreach (var bmr in bmrBosses)
        {
            report.TotalBmrBossModules++;
            var stage = MatchStage(bmr, ae4Stages, usedStages);
            if (stage is null)
            {
                report.UnmatchedBossModules++;
                report.UnmatchedBosses.Add(new UnmatchedBossEntry(
                    dutyKey, territoryId, cfcId, bmr.BossClassName, bmr.PrimaryActorOid, bmr.RelativePath));
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P0,
                    "P0_MISSING_BOSS_MODULE",
                    dutyKey, territoryId, bmr.BossClassName, string.Empty,
                    $"BMR boss module '{bmr.BossClassName}' (OID=0x{bmr.PrimaryActorOid:X}) has no matching AE4 stage module.",
                    bmr.BossClassName, "<missing>", bmr.RelativePath));
                continue;
            }

            usedStages.Add(stage);
            report.MatchedBossModules++;
            AuditStagePair(bmr, stage, report);
        }

        // Direct DonutSector swap check on any AE4 stage not matched to a BMR boss as well.
        foreach (var stage in ae4Stages)
        {
            if (usedStages.Contains(stage))
                continue;
            AuditDirectDonutSectors(stage, string.Empty, report);
        }
    }

    private static Ae4StageFact? MatchStage(
        BmrBossFact bmr,
        IReadOnlyList<Ae4StageFact> stages,
        HashSet<Ae4StageFact> usedStages)
    {
        // Single-boss fast path (also allows multiple BMR phase modules sharing one single-arena CFC,
        // e.g. dsw2 DSW1+DSW2, to audit against the unified AE4 stage without spurious P0_MISSING_BOSS_MODULE).
        if (stages.Count == 1 && stages[0].IsSingleBoss)
            return stages[0];

        // 1. PrimaryActorOid match.
        if (bmr.PrimaryActorOid != 0u)
        {
            foreach (var s in stages)
            {
                if (!usedStages.Contains(s) && s.RegisteredOids.Contains(bmr.PrimaryActorOid))
                    return s;
            }
        }

        // 2. Normalized module class name match.
        var bmrNorm = NormalizeName(bmr.BossClassName);
        foreach (var s in stages)
        {
            if (usedStages.Contains(s))
                continue;
            var sNorm = NormalizeName(s.StageName);
            if (string.Equals(bmrNorm, sNorm, StringComparison.OrdinalIgnoreCase)
                || sNorm.StartsWith(bmrNorm, StringComparison.OrdinalIgnoreCase)
                || bmrNorm.StartsWith(sNorm, StringComparison.OrdinalIgnoreCase))
            {
                return s;
            }
        }

        return null;
    }

    private static string NormalizeName(string raw)
    {
        var s = raw;
        if (s.EndsWith("Module", StringComparison.Ordinal))
            s = s[..^"Module".Length];
        if (s.EndsWith("EncounterScript", StringComparison.Ordinal))
            s = s[..^"EncounterScript".Length];
        return new string(s.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }

    private static void AuditStagePair(BmrBossFact bmr, Ae4StageFact ae4, AuditReport report)
    {
        AuditArena(bmr, ae4, report);
        AuditDirectDonutSectors(ae4, bmr.BossClassName, report);
        AuditAoeFacts(bmr, ae4, report);
        AuditKinematicsStatus(bmr, ae4, report);
        AuditMissingIds(bmr, ae4, report);
        AuditSecondaryBossOids(bmr, ae4, report);
        AuditKnockbacks(bmr, ae4, report);
        AuditSpreadStackTowers(bmr, ae4, report);
        AuditInertAndEmptyStage(bmr, ae4, report);
    }

    private static void AuditInertAndEmptyStage(BmrBossFact bmr, Ae4StageFact ae4, AuditReport report)
    {
        foreach (var inert in ae4.InertDeclarations)
        {
            report.Findings.Add(new AuditFinding(
                AuditSeverity.P1,
                "P1_INERT_BLUEPRINT_DECLARATION",
                bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                $"Blueprint declaration '{inert}' has no b.On consumer or IDutyRuleTransformer.",
                "active consumer", inert, ae4.ScriptPath));
        }

        var bmrHasActive = bmr.ActionIds.Count > 0 || bmr.AoeFacts.Count > 0 || bmr.SpreadStackFacts.Count > 0 || bmr.KnockbackFacts.Count > 0;
        var ae4HasAny = ae4.AoeFacts.Count > 0
                        || ae4.SpreadStackFacts.Count > 0
                        || ae4.KnockbackFacts.Count > 0
                        || ae4.GazeFacts.Count > 0
                        || ae4.TowerFacts.Count > 0
                        || ae4.KinematicsStatusFacts.Count > 0
                        || ae4.VoidzoneFacts.Count > 0
                        || ae4.CombatHintFacts.Count > 0
                        || ae4.CustomHandledActionIds.Count > 0
                        || ae4.HasAnyRuleConsumer
                        || ae4.HasTransformer;
        if (bmrHasActive && !ae4HasAny)
        {
            report.Findings.Add(new AuditFinding(
                AuditSeverity.P0,
                "P0_EMPTY_STAGE_MECHANICS",
                bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                "AE4 stage defines 0 mechanics while BMR defines active components.",
                $"{bmr.ActionIds.Count} AIDs / {bmr.AoeFacts.Count} AoEs", "0 mechanics", ae4.ScriptPath));
        }
    }

    private static void AuditArena(BmrBossFact bmr, Ae4StageFact ae4, AuditReport report)
    {
        var ba = bmr.Arena;
        var aa = ae4.Arena;

        if (!ba.ArenaResolved && !ba.IsSimpleBossModule)
        {
            report.Findings.Add(new AuditFinding(
                AuditSeverity.P2,
                "P2_ARENA_UNRESOLVED_IN_BMR",
                bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                "BMR arena bounds use dynamic/complex definitions not statically comparable.",
                FormatArena(ba), FormatArena(aa), bmr.RelativePath));
            return;
        }

        if (!aa.ArenaResolved)
            return;

        var ae4IsDefaultCircle20 = aa.Kind == BmrArenaKind.Circle
                                   && aa.CenterXZ.Length() < 0.1f
                                   && MathF.Abs(aa.HalfWidthOrRadius - 20f) < 0.1f;

        // P0_ARENA_FALLBACK_ZERO: SimpleBossModule vs Circle((0,0), 20) OR resolved non-(0,0)/non-20 BMR vs Circle((0,0), 20).
        if (ae4IsDefaultCircle20)
        {
            if (ba.IsSimpleBossModule)
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P0,
                    "P0_ARENA_FALLBACK_ZERO",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    "BMR inherits SimpleBossModule (dynamic open-world arena -> Unbounded), but AE4 fell back to Circle((0,0), 20).",
                    "Unbounded (SimpleBossModule)", FormatArena(aa), ae4.ScriptPath));
                return;
            }

            var bmrIsNonDefault = (ba.CenterResolved && ba.CenterXZ.Length() > 2.5f)
                                  || (ba.Kind == BmrArenaKind.Circle && MathF.Abs(ba.HalfWidthOrRadius - 20f) > 3.0f)
                                  || (ba.Kind is BmrArenaKind.Square or BmrArenaKind.Rect && (MathF.Abs(ba.HalfWidthOrRadius - 20f) > 3.0f || ba.Kind == BmrArenaKind.Rect));
            if (bmrIsNonDefault)
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P0,
                    "P0_ARENA_FALLBACK_ZERO",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    "AE4 arena fell back to default Circle((0,0), 20) while BMR defines a different static arena.",
                    FormatArena(ba), FormatArena(aa), ae4.ScriptPath));
                return;
            }
        }

        // Skip center/size checks when AE4 is intentionally Unbounded for a SimpleBossModule.
        if (ba.IsSimpleBossModule && aa.Kind == BmrArenaKind.Unbounded)
            return;

        if (ba.CenterResolved && aa.CenterResolved && ba.Kind != BmrArenaKind.Unbounded && aa.Kind != BmrArenaKind.Unbounded)
        {
            var dist = Vector2.Distance(ba.CenterXZ, aa.CenterXZ);
            if (dist > 2.5f)
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P0,
                    "P0_ARENA_CENTER_MISMATCH",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"Arena center mismatch: distance={F(dist)}y (>2.5y).",
                    FormatArena(ba), FormatArena(aa), ae4.ScriptPath));
            }
        }

        if (!ba.IsDynamic && !aa.HasSetArenaBounds
            && ba.Kind != BmrArenaKind.Custom && aa.Kind != BmrArenaKind.Custom)
        {
            var bmrRectLike = ba.Kind is BmrArenaKind.Square or BmrArenaKind.Rect;
            var ae4RectLike = aa.Kind is BmrArenaKind.Square or BmrArenaKind.Rect;
            var shapeMismatch = (ba.Kind == BmrArenaKind.Circle && ae4RectLike)
                                || (bmrRectLike && aa.Kind == BmrArenaKind.Circle)
                                || (ba.Kind == BmrArenaKind.Unbounded && aa.Kind != BmrArenaKind.Unbounded)
                                || (ba.Kind != BmrArenaKind.Unbounded && aa.Kind == BmrArenaKind.Unbounded);
            var sizeMismatch = ba.Kind != BmrArenaKind.Unbounded && aa.Kind != BmrArenaKind.Unbounded
                               && MathF.Abs(ba.HalfWidthOrRadius - aa.HalfWidthOrRadius) > 3.0f;

            if (shapeMismatch || sizeMismatch)
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P0,
                    "P0_ARENA_SHAPE_SIZE_MISMATCH",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    shapeMismatch ? "Arena shape kind mismatch." : $"Arena size mismatch (delta={F(MathF.Abs(ba.HalfWidthOrRadius - aa.HalfWidthOrRadius))}y > 3.0y).",
                    FormatArena(ba), FormatArena(aa), ae4.ScriptPath));
            }
        }
    }

    private static void AuditDirectDonutSectors(Ae4StageFact ae4, string bossName, AuditReport report)
    {
        foreach (var ds in ae4.DirectDonutSectors)
        {
            if (ds.Param3 > MathF.PI + 0.05f)
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P0,
                    "P0_DONUT_SECTOR_PARAM_SWAP",
                    ae4.DutyKey, ae4.TerritoryId, string.IsNullOrEmpty(bossName) ? ae4.StageName : bossName, ae4.StageName,
                    $"DonutSector at {ds.Location} has Param3={F(ds.Param3)} > PI+0.05 (swapped innerRadius/halfAngle!).",
                    "Param3 <= PI (halfAngleRad)", $"({F(ds.Param1)}, {F(ds.Param2)}, {F(ds.Param3)})", ae4.ScriptPath));
            }
        }

        foreach (var aoe in ae4.AoeFacts)
        {
            if (aoe.Shape == "DonutSector" && aoe.Param3 > MathF.PI + 0.05f)
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P0,
                    "P0_DONUT_SECTOR_PARAM_SWAP",
                    ae4.DutyKey, ae4.TerritoryId, string.IsNullOrEmpty(bossName) ? ae4.StageName : bossName, ae4.StageName,
                    $"SimpleAoeComponent DonutSector AID={aoe.ActionId} has Param3={F(aoe.Param3)} > PI+0.05 (swapped innerRadius/halfAngle!).",
                    "Param3 <= PI (halfAngleRad)", $"({F(aoe.Param1)}, {F(aoe.Param2)}, {F(aoe.Param3)})", ae4.ScriptPath));
            }
        }
    }

    private static void AuditAoeFacts(BmrBossFact bmr, Ae4StageFact ae4, AuditReport report)
    {
        var ae4ByAid = ae4.AoeFacts
            .GroupBy(a => a.ActionId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var bAoe in bmr.AoeFacts)
        {
            if (!ae4ByAid.TryGetValue(bAoe.ActionId, out var aList))
                continue;

            var matchedAnyShape = aList.FirstOrDefault(x => string.Equals(x.Shape, bAoe.Shape, StringComparison.Ordinal));
            if (matchedAnyShape is null)
            {
                // Skip if a custom component also handles this ActionId.
                if (ae4.CustomHandledActionIds.Contains(bAoe.ActionId))
                    continue;
                var first = aList[0];
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P0,
                    "P0_AOE_SHAPE_MISMATCH",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"AID={bAoe.ActionId} shape mismatch: BMR={bAoe.Shape} vs AE4={first.Shape}.",
                    FormatAoe(bAoe), FormatAoe(first), ae4.ScriptPath));
                continue;
            }

            // P1_AOE_ORIGIN_SOURCE_MISMATCH
            if (bAoe.ExpectCastLocation && matchedAnyShape.SourceComponent == "SimpleAoeComponent"
                && !matchedAnyShape.IsCharge
                && string.Equals(matchedAnyShape.OriginSource, "SourceActor", StringComparison.Ordinal))
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P1,
                    "P1_AOE_ORIGIN_SOURCE_MISMATCH",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"AID={bAoe.ActionId} ({bAoe.BmrBaseType}) should use CastLocation, but AE4 SimpleAoeComponent uses SourceActor.",
                    "AoeOriginSource.CastLocation", $"AoeOriginSource.{matchedAnyShape.OriginSource}", ae4.ScriptPath));
            }

            // P0_AOE_PARAM_MISMATCH (skip when AE4 has a custom component handling the same AID).
            if (ae4.CustomHandledActionIds.Contains(bAoe.ActionId))
                continue;

            if (HasAoeParamMismatch(bAoe, matchedAnyShape))
            {
                // Allow duplicate BMR components sharing (ActionId, Shape) when AE4 matches at least one valid geometry.
                var matchesAnyBmrSibling = aList.Any(a =>
                    string.Equals(a.Shape, bAoe.Shape, StringComparison.Ordinal)
                    && bmr.AoeFacts.Any(other =>
                        other.ActionId == bAoe.ActionId
                        && string.Equals(other.Shape, bAoe.Shape, StringComparison.Ordinal)
                        && !HasAoeParamMismatch(other, a)));
                if (matchesAnyBmrSibling)
                    continue;

                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P0,
                    "P0_AOE_PARAM_MISMATCH",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"AID={bAoe.ActionId} ({bAoe.Shape}) geometry parameter mismatch.",
                    FormatAoe(bAoe), FormatAoe(matchedAnyShape), ae4.ScriptPath));
            }
        }
    }

    private static bool HasAoeParamMismatch(FactAoe b, FactAoe a)
    {
        if (b.Shape == "Cone")
            return DiffersDist(b.Param1, a.Param1) || DiffersAngle(b.Param2, a.Param2);
        if (b.Shape == "DonutSector")
            return DiffersDist(b.Param1, a.Param1) || DiffersDist(b.Param2, a.Param2) || DiffersAngle(b.Param3, a.Param3);
        if (b.Shape == "Rect" && b.IsCharge)
            return DiffersDist(b.Param2, a.Param2); // charge length depends on dash target distance
        if (b.Shape == "Rect")
            return DiffersDist(b.Param1, a.Param1) || DiffersDist(b.Param2, a.Param2) || DiffersDist(b.Param3, a.Param3);
        return DiffersDist(b.Param1, a.Param1) || DiffersDist(b.Param2, a.Param2) || DiffersDist(b.Param3, a.Param3);
    }

    private static bool DiffersDist(float x, float y) =>
        MathF.Abs(x - y) > MathF.Max(0.6f, 0.12f * MathF.Max(MathF.Abs(x), MathF.Abs(y)));

    private static bool DiffersAngle(float x, float y) =>
        MathF.Abs(x - y) > 0.12f;

    private static void AuditKinematicsStatus(BmrBossFact bmr, Ae4StageFact ae4, AuditReport report)
    {
        foreach (var bk in bmr.KinematicsStatusFacts)
        {
            if (bk.Kind == "ForcedMarch")
            {
                var ak = ae4.KinematicsStatusFacts.FirstOrDefault(x => x.Kind == "ForcedMarch");
                if (ak is null)
                {
                    // Only flag if none of the directional SIDs are referenced by any custom handler.
                    var missingAny = bk.StatusIds.Any(s => s != 0u && !ae4.AllReferencedUIntIds.Contains(s));
                    if (missingAny)
                    {
                        report.Findings.Add(new AuditFinding(
                            AuditSeverity.P0,
                            "P0_KINEMATICS_STATUS_MISMATCH",
                            bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                            "ForcedMarch status IDs missing from AE4 stage.",
                            FormatIds(bk.StatusIds), "<missing>", ae4.ScriptPath));
                    }
                    continue;
                }

                if (!bk.StatusIds.SequenceEqual(ak.StatusIds))
                {
                    report.Findings.Add(new AuditFinding(
                        AuditSeverity.P0,
                        "P0_KINEMATICS_STATUS_MISMATCH",
                        bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                        "ForcedMarch directional status IDs (fwd/bwd/left/right) do not match BMR.",
                        FormatIds(bk.StatusIds), FormatIds(ak.StatusIds), ae4.ScriptPath));
                }
            }
            else if (bk.Kind == "StayMove")
            {
                var ae4Roles = new Dictionary<uint, StayMoveRole>();
                foreach (var ak in ae4.KinematicsStatusFacts.Where(x => x.Kind == "StayMove"))
                {
                    for (var i = 0; i < ak.StatusIds.Length && i < ak.Roles.Length; i++)
                        ae4Roles[ak.StatusIds[i]] = ak.Roles[i];
                }

                if (ae4Roles.Count == 0)
                    continue;

                for (var i = 0; i < bk.StatusIds.Length; i++)
                {
                    var sid = bk.StatusIds[i];
                    var bRole = i < bk.Roles.Length ? bk.Roles[i] : StayMoveRole.Unknown;
                    if (bRole == StayMoveRole.Unknown)
                        continue;
                    if (ae4Roles.TryGetValue(sid, out var aRole) && aRole != bRole)
                    {
                        report.Findings.Add(new AuditFinding(
                            AuditSeverity.P0,
                            "P0_KINEMATICS_STATUS_MISMATCH",
                            bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                            $"StayMove SID={sid} assigned to wrong slot: BMR={bRole} vs AE4={aRole}.",
                            $"{sid}:{bRole}", $"{sid}:{aRole}", ae4.ScriptPath));
                    }
                }
            }
            else if (bk.Kind == "Misdirection")
            {
                var akList = ae4.KinematicsStatusFacts.Where(x => x.Kind == "Misdirection").ToList();
                if (akList.Count == 0)
                    continue;
                var ae4Sids = akList.SelectMany(x => x.StatusIds).ToHashSet();
                if (!bk.StatusIds.Any(s => s != 0u && ae4Sids.Contains(s)))
                {
                    report.Findings.Add(new AuditFinding(
                        AuditSeverity.P0,
                        "P0_KINEMATICS_STATUS_MISMATCH",
                        bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                        "MisdirectionComponent status IDs do not match any BMR misdirection SID.",
                        FormatIds(bk.StatusIds), FormatIds(ae4Sids.ToArray()), ae4.ScriptPath));
                }
            }
        }
    }

    private static void AuditMissingIds(BmrBossFact bmr, Ae4StageFact ae4, AuditReport report)
    {
        foreach (var aid in bmr.ActionIds.OrderBy(x => x))
        {
            if (!ae4.AllReferencedUIntIds.Contains(aid))
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P1,
                    "P1_MISSING_ACTION_ID",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"Active BMR AID={aid} (0x{aid:X}) is not referenced anywhere in AE4 stage.",
                    aid.ToString(CultureInfo.InvariantCulture), "<missing>", ae4.ScriptPath));
            }
        }

        foreach (var sid in bmr.StatusIds.OrderBy(x => x))
        {
            if (!ae4.AllReferencedUIntIds.Contains(sid))
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P1,
                    "P1_MISSING_STATUS_ID",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"Active BMR SID={sid} (0x{sid:X}) is not referenced anywhere in AE4 stage.",
                    sid.ToString(CultureInfo.InvariantCulture), "<missing>", ae4.ScriptPath));
            }
        }

        foreach (var icon in bmr.IconIds.OrderBy(x => x))
        {
            if (!ae4.AllReferencedUIntIds.Contains(icon))
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P1,
                    "P1_MISSING_ICON_ID",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"Active BMR IconID={icon} (0x{icon:X}) is not referenced anywhere in AE4 stage.",
                    icon.ToString(CultureInfo.InvariantCulture), "<missing>", ae4.ScriptPath));
            }
        }

        foreach (var tether in bmr.TetherIds.OrderBy(x => x))
        {
            if (!ae4.AllReferencedUIntIds.Contains(tether))
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P1,
                    "P1_MISSING_TETHER_ID",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"Active BMR TetherID={tether} (0x{tether:X}) is not referenced anywhere in AE4 stage.",
                    tether.ToString(CultureInfo.InvariantCulture), "<missing>", ae4.ScriptPath));
            }
        }
    }

    private static void AuditSecondaryBossOids(BmrBossFact bmr, Ae4StageFact ae4, AuditReport report)
    {
        if (ae4.IsSingleBoss)
            return;

        foreach (var oid in bmr.SecondaryBossOids.OrderBy(x => x))
        {
            if (!ae4.RegisteredOids.Contains(oid))
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P1,
                    "P1_MISSING_SECONDARY_BOSS_OID",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"BMR secondary boss OID=0x{oid:X} is missing from AE4 RegisterBoss(...).",
                    $"0x{oid:X}", FormatHexIds(ae4.RegisteredOids), ae4.ScriptPath));
            }
        }
    }

    private static void AuditKnockbacks(BmrBossFact bmr, Ae4StageFact ae4, AuditReport report)
    {
        var ae4ByAid = ae4.KnockbackFacts.GroupBy(k => k.ActionId).ToDictionary(g => g.Key, g => g.First());
        foreach (var bk in bmr.KnockbackFacts)
        {
            if (!ae4ByAid.TryGetValue(bk.ActionId, out var ak))
                continue;
            if (MathF.Abs(bk.Distance - ak.Distance) > 1.0f || bk.IsRadial != ak.IsRadial || bk.IsDrawIn != ak.IsDrawIn)
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P1,
                    "P1_KNOCKBACK_PARAM_MISMATCH",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"Knockback AID={bk.ActionId} parameter mismatch.",
                    $"dist={F(bk.Distance)}, radial={bk.IsRadial}, drawIn={bk.IsDrawIn}",
                    $"dist={F(ak.Distance)}, radial={ak.IsRadial}, drawIn={ak.IsDrawIn}",
                    ae4.ScriptPath));
            }
        }
    }

    private static void AuditSpreadStackTowers(BmrBossFact bmr, Ae4StageFact ae4, AuditReport report)
    {
        foreach (var bs in bmr.SpreadStackFacts)
        {
            var match = ae4.SpreadStackFacts.FirstOrDefault(a =>
                string.Equals(a.Kind, bs.Kind, StringComparison.Ordinal)
                && ((bs.ActionId != 0u && a.ActionId == bs.ActionId)
                    || (bs.IconId != 0u && a.IconId == bs.IconId)));
            if (match is null)
                continue;

            var radiusDiff = MathF.Abs(bs.Radius - match.Radius) > 1.0f;
            var innerDiff = bs.InnerRadius > 0f && MathF.Abs(bs.InnerRadius - match.InnerRadius) > 1.0f;
            var hwDiff = bs.HalfWidth > 0f && MathF.Abs(bs.HalfWidth - match.HalfWidth) > 1.0f;
            if (radiusDiff || innerDiff || hwDiff)
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P1,
                    "P1_SPREAD_STACK_RADIUS_MISMATCH",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"{bs.Kind} (AID={bs.ActionId}, Icon={bs.IconId}) radius mismatch.",
                    $"r={F(bs.Radius)}, inner={F(bs.InnerRadius)}, hw={F(bs.HalfWidth)}",
                    $"r={F(match.Radius)}, inner={F(match.InnerRadius)}, hw={F(match.HalfWidth)}",
                    ae4.ScriptPath));
            }
        }

        var ae4Towers = ae4.TowerFacts.GroupBy(t => t.ActionId).ToDictionary(g => g.Key, g => g.First());
        foreach (var bt in bmr.TowerFacts)
        {
            if (!ae4Towers.TryGetValue(bt.ActionId, out var at))
                continue;
            if (MathF.Abs(bt.Radius - at.Radius) > 1.0f)
            {
                report.Findings.Add(new AuditFinding(
                    AuditSeverity.P1,
                    "P1_SPREAD_STACK_RADIUS_MISMATCH",
                    bmr.DutyKey, bmr.TerritoryId, bmr.BossClassName, ae4.StageName,
                    $"Tower AID={bt.ActionId} radius mismatch.",
                    $"r={F(bt.Radius)} [{bt.MinSoakers}-{bt.MaxSoakers}]",
                    $"r={F(at.Radius)} [{at.MinSoakers}-{at.MaxSoakers}]",
                    ae4.ScriptPath));
            }
        }
    }

    private static string FormatArena(FactArena a) =>
        a.Kind switch
        {
            BmrArenaKind.Unbounded => "Unbounded",
            BmrArenaKind.Square => $"Square(({F(a.CenterXZ.X)},{F(a.CenterXZ.Y)}), {F(a.HalfWidthOrRadius)})",
            BmrArenaKind.Rect => $"Rect(({F(a.CenterXZ.X)},{F(a.CenterXZ.Y)}), {F(a.HalfWidthOrRadius)}x{F(a.HalfLength)})",
            _ => $"{a.Kind}(({F(a.CenterXZ.X)},{F(a.CenterXZ.Y)}), r={F(a.HalfWidthOrRadius)})"
        };

    private static string FormatAoe(FactAoe a) =>
        $"{a.Shape}({F(a.Param1)}, {F(a.Param2)}, {F(a.Param3)}) [{a.OriginSource}]";

    private static string FormatIds(uint[] ids) =>
        "[" + string.Join(", ", ids.Select(id => id.ToString(CultureInfo.InvariantCulture))) + "]";

    private static string FormatHexIds(IEnumerable<uint> ids) =>
        "[" + string.Join(", ", ids.Select(id => $"0x{id:X}")) + "]";

    private static string F(float value) =>
        float.IsFinite(value) ? MathF.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture) : "NaN";
}
