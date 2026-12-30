using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using CsCheck;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// CombinatorialSlotSolver 栈上匈牙利分配与穷举排列暴力参考预言机的等价性属性测试：
/// 覆盖全局最优总代价、平局确定性以及单人塔 AlignTowers 跨帧重排/增删/抖动下的双射与下标合法性。
/// </summary>
public sealed class SlotSolverEquivalenceTests
{
    private const string DefaultSeed = "000000000011";
    private const float ForbiddenCost = 10_000f;

    private static string ResolveSeed(string fallback) =>
        Environment.GetEnvironmentVariable("AE4_CSCHECK_SEED") is { Length: > 0 } env ? env : fallback;

    private readonly record struct RawMemberSpec(
        float X,
        float Z,
        PartyPosition Pos,
        JobRole Role,
        PairSymbol Sym,
        SlotGroupTag Grp,
        bool HasStation,
        float StationX,
        float StationZ);

    private readonly record struct RawSlotSpec(
        float AnchorX,
        float AnchorZ,
        PartyPosition Pref,
        PartyPositionMask Allowed,
        PairSymbol Sym,
        byte PairGrp,
        SlotUptimeAffinity Aff,
        int ForbiddenSlot);

    [Fact]
    public void GeneralHungarianSolve_TotalCostAndBijectionMatchExhaustivePermutationOracle()
    {
        var partyPosGen = Gen.OneOf(
            PartyPosition.None, PartyPosition.MT, PartyPosition.ST,
            PartyPosition.H1, PartyPosition.H2,
            PartyPosition.D1, PartyPosition.D2, PartyPosition.D3, PartyPosition.D4);
        var roleGen = Gen.OneOf(
            JobRole.Tank, JobRole.Healer, JobRole.MeleeDps, JobRole.RangedDps, JobRole.MagicDps);
        var symbolGen = Gen.OneOf(
            PairSymbol.None, PairSymbol.Circle, PairSymbol.Cross, PairSymbol.Triangle, PairSymbol.Square);
        var groupGen = Gen.OneOf(
            SlotGroupTag.None, SlotGroupTag.GroupA, SlotGroupTag.GroupB, SlotGroupTag.Support, SlotGroupTag.Dps);
        var affinityGen = Gen.OneOf(
            SlotUptimeAffinity.Default, SlotUptimeAffinity.MeleeMaxUptime,
            SlotUptimeAffinity.CasterLowMove, SlotUptimeAffinity.RangedFlex, SlotUptimeAffinity.OuterBait);
        var allowedMaskGen = Gen.OneOf(
            PartyPositionMask.None,
            PartyPositionMask.All,
            PartyPositionMask.MT | PartyPositionMask.ST | PartyPositionMask.H1 | PartyPositionMask.H2,
            PartyPositionMask.D1 | PartyPositionMask.D2 | PartyPositionMask.D3 | PartyPositionMask.D4);

        var memberSpecGen = Gen.Select(
            Gen.Float[-25f, 25f],
            Gen.Float[-25f, 25f],
            partyPosGen,
            roleGen,
            symbolGen,
            groupGen,
            Gen.Bool,
            Gen.Float[-15f, 15f],
            Gen.Float[-15f, 15f],
            (x, z, pos, role, sym, grp, hasStation, sx, sz) =>
                new RawMemberSpec(x, z, pos, role, sym, grp, hasStation, sx, sz));

        var slotSpecGen = Gen.Select(
            Gen.Float[-25f, 25f],
            Gen.Float[-25f, 25f],
            partyPosGen,
            allowedMaskGen,
            symbolGen,
            Gen.Byte[0, 4],
            affinityGen,
            Gen.Int[-1, 5],
            (ax, az, pref, allowed, sym, pairGrp, aff, forbiddenSlot) =>
                new RawSlotSpec(ax, az, pref, allowed, sym, pairGrp, aff, forbiddenSlot));

        var scenarioGen = Gen.Select(
            memberSpecGen.Array[1, 6],
            slotSpecGen.Array[1, 6],
            Gen.Int[0, 5]);

        scenarioGen.Sample((rawMembers, rawSlots, selfHint) =>
        {
            var mCount = rawMembers.Length;
            var sCount = rawSlots.Length;
            var selfIdx = selfHint % mCount;

            var members = new SlotMemberState[mCount];
            for (var i = 0; i < mCount; i++)
            {
                var rm = rawMembers[i];
                members[i] = new SlotMemberState
                {
                    EntityId = (ulong)(100 + i),
                    PartySlotIndex = i,
                    PartyPosition = rm.Pos,
                    Role = rm.Role,
                    PositionXZ = new Vector2(rm.X, rm.Z),
                    MoveSpeedYalmsPerSec = 6f,
                    Symbol = rm.Sym,
                    GroupTag = rm.Grp,
                    IsAlive = true,
                    IsSelf = i == selfIdx,
                    HasActiveStationAnchor = rm.HasStation,
                    ActiveStationCenterXZ = new Vector2(rm.StationX, rm.StationZ),
                    ActiveStationRadiusYalms = 3.0f,
                    StationLeavePenalty = 12f
                };
            }

            var slots = default(SlotCandidateBuffer8);
            for (var s = 0; s < sCount; s++)
            {
                var rs = rawSlots[s];
                var forbidden = rs.ForbiddenSlot >= 0 && rs.ForbiddenSlot < mCount
                    ? PartyBitMask.FromSlot(rs.ForbiddenSlot)
                    : default;
                slots[s] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)s,
                    AnchorXZ = new Vector2(rs.AnchorX, rs.AnchorZ),
                    CoreRadiusYalms = 2.0f,
                    PreferredPosition = rs.Pref,
                    AllowedPositions = rs.Allowed,
                    Symbol = rs.Sym,
                    PairGroupId = rs.PairGrp,
                    UptimeAffinity = rs.Aff,
                    ForbiddenPartyMask = forbidden,
                    IsVitalSlot = true
                };
            }

            var rule = new SlotAssignmentSpec
            {
                RuleId = 7001u,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = (byte)sCount,
                Slots = slots,
                ResolveAtSec = 12f,
                AllowedPartyMask = PartyBitMask.All8
            };

            var strategy = DutyStrategyRuntime.Default;
            var solver = new CombinatorialSlotSolver();
            var result = solver.Solve(in rule, strategy, members, nowSec: 1.0f);

            var matrixSize = Math.Max(mCount, sCount);
            var matrix = new float[matrixSize * matrixSize];
            for (var m = 0; m < mCount; m++)
            {
                for (var s = 0; s < sCount; s++)
                    matrix[(m * matrixSize) + s] = ComputeExpectedGeneralPairCost(in members[m], m, in slots[s], strategy);
            }

            var oracleMinCost = SolveBruteForceMinimumCost(matrix, matrixSize);
            Assert.Equal(oracleMinCost, result.TotalCost, 1e-2f);

            AssertValidPartialBijection(in result, in rule, members, sCount);

            var emittedCostSum = 0f;
            var assignedMembers = new HashSet<ulong>();
            for (var i = 0; i < result.AssignmentCount; i++)
            {
                var entry = result.GetAssignment(i);
                var mIdx = FindMemberIndex(members, entry.EntityId);
                Assert.True(mIdx >= 0);
                var c = matrix[(mIdx * matrixSize) + entry.SlotIndex];
                Assert.True(c < ForbiddenCost, "Forbidden slot must never appear in emitted assignments.");
                emittedCostSum += c;
                assignedMembers.Add(entry.EntityId);
            }

            // 若最优匹配不包含任何 10000 禁用惩罚项，则有效分配数必等于 min(M, S)，且条目代价和精确等于全局最优总代价。
            if (oracleMinCost < ForbiddenCost * 0.5f)
            {
                Assert.Equal(Math.Min(mCount, sCount), result.AssignmentCount);
                Assert.Equal(oracleMinCost, emittedCostSum, 1e-2f);
            }
        }, seed: ResolveSeed(DefaultSeed), iter: 200, time: -1, threads: 1);
    }

    [Fact]
    public void SingleSoakerTowers_OptimalAgainstOracleAndDeterministicAcrossTiePermutations()
    {
        // 同时生成随机分布与完全对称平局分布，检验 OrderTowerInputs 在成员顺序/本机身份/塔顺序任意置换下的确定性。
        var coordGen = Gen.OneOf(
            Gen.Const(0f),
            Gen.Const(10f),
            Gen.Const(-10f),
            Gen.Float[-18f, 18f]);

        var scenarioGen = Gen.Select(
            Gen.Select(coordGen, coordGen).Array[1, 6],
            Gen.Select(Gen.Int[-4, 4], Gen.Int[-4, 4]).Array[1, 6],
            Gen.Int[0, 100],
            Gen.Int[0, 100]);

        scenarioGen.Sample((memberCoords, rawTowerGrid, memberPermSeed, slotPermSeed) =>
        {
            // 去重塔锚点以保证每个塔有唯一几何位置，测试置换不变性。
            var uniqueAnchors = new List<Vector2>(rawTowerGrid.Length);
            for (var i = 0; i < rawTowerGrid.Length; i++)
            {
                var cand = new Vector2(rawTowerGrid[i].Item1 * 4f, rawTowerGrid[i].Item2 * 4f);
                if (!uniqueAnchors.Contains(cand))
                    uniqueAnchors.Add(cand);
            }

            var mCount = memberCoords.Length;
            var sCount = uniqueAnchors.Count;
            var members = new SlotMemberState[mCount];
            for (var i = 0; i < mCount; i++)
            {
                members[i] = new SlotMemberState
                {
                    EntityId = (ulong)(i + 1),
                    PartySlotIndex = i,
                    PartyPosition = PartyPosition.None,
                    Role = JobRole.MeleeDps,
                    PositionXZ = new Vector2(memberCoords[i].Item1, memberCoords[i].Item2),
                    MoveSpeedYalmsPerSec = 6f,
                    IsAlive = true,
                    IsSelf = i == 0
                };
            }

            var rule = BuildSingleSoakerRule(9001u, uniqueAnchors, resolveAtSec: 12f);
            var nowSec = 2.0f;
            var exitMarginSec = 0.2f;
            var solverA = new CombinatorialSlotSolver();
            var resA = solverA.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec, exitMarginSec);
            AssertValidPartialBijection(in resA, in rule, members, sCount);

            // 与单人塔首帧穷举排列预言机核对覆盖塔数与总代价最优性。
            var size = Math.Max(mCount, sCount);
            var towerMatrix = BuildFirstFrameSingleSoakerMatrix(members, uniqueAnchors, nowSec, 12f, exitMarginSec);
            var (_, expectedRealAssigned, oracleRealAssignedCost) = SolveBruteForceSingleSoaker(towerMatrix, size, mCount, sCount);
            Assert.Equal(expectedRealAssigned, resA.AssignmentCount);
            Assert.Equal(oracleRealAssignedCost, resA.TotalCost, 1e-2f);

            // 置换成员输入顺序（同步切换谁是 IsSelf）并置换塔锚点顺序：EntityId -> AnchorXZ 映射必须 100% 一致。
            var permMembers = PermuteCopy(members, memberPermSeed);
            for (var i = 0; i < permMembers.Length; i++)
                permMembers[i] = permMembers[i] with { IsSelf = i == (memberPermSeed % permMembers.Length) };

            var permAnchors = PermuteCopy(uniqueAnchors.ToArray(), slotPermSeed);
            var permRule = BuildSingleSoakerRule(9001u, permAnchors, resolveAtSec: 12f);

            var solverB = new CombinatorialSlotSolver();
            var resB = solverB.Solve(in permRule, DutyStrategyRuntime.Default, permMembers, nowSec, exitMarginSec);
            AssertValidPartialBijection(in resB, in permRule, permMembers, sCount);

            Assert.Equal(resA.AssignmentCount, resB.AssignmentCount);
            Assert.Equal(resA.TotalCost, resB.TotalCost, 1e-3f);

            var mapA = ExtractEntityToAnchorMap(in resA);
            var mapB = ExtractEntityToAnchorMap(in resB);
            Assert.Equal(mapA.Count, mapB.Count);
            foreach (var kv in mapA)
            {
                Assert.True(mapB.TryGetValue(kv.Key, out var anchorB));
                Assert.Equal(kv.Value, anchorB);
            }
        }, seed: ResolveSeed("000000000012"), iter: 180, time: -1, threads: 1);
    }

    [Fact]
    public void AlignTowers_RandomMultiFrameReorderJitterResizeAndReplace_MaintainsValidBijectionWithoutOob()
    {
        // 覆盖 1..8 规模下跨帧增删塔、重排顺序、<=0.25y 微抖匹配及 >0.25y 替换锚点，验证无越界、无重列。
        var frameStepGen = Gen.Select(
            Gen.Int[1, 8],
            Gen.Int[0, 500],
            Gen.Float[-0.18f, 0.18f],
            Gen.Float[-0.18f, 0.18f],
            Gen.Bool);

        var scenarioGen = Gen.Select(
            Gen.Int[1, 8],
            Gen.Int[1, 8],
            frameStepGen.Array[2, 6]);

        scenarioGen.Sample((memberCount, initTowerCount, steps) =>
        {
            var solver = new CombinatorialSlotSolver();
            var members = new SlotMemberState[memberCount];
            for (var m = 0; m < memberCount; m++)
            {
                members[m] = new SlotMemberState
                {
                    EntityId = (ulong)(m + 1),
                    PartySlotIndex = m,
                    PartyPosition = (PartyPosition)((m % 8) + 1),
                    Role = m == 0 ? JobRole.MagicDps : JobRole.MeleeDps,
                    PositionXZ = new Vector2((m % 4) * 5f, (m / 4) * 5f),
                    MoveSpeedYalmsPerSec = 6f,
                    IsAlive = true,
                    IsSelf = m == 0
                };
            }

            var currentAnchors = new List<Vector2>(8);
            for (var s = 0; s < initTowerCount; s++)
                currentAnchors.Add(new Vector2((s % 4) * 6f, (s / 4) * 6f));

            var nowSec = 1.5f;
            var initRule = BuildSingleSoakerRule(9100u, currentAnchors, resolveAtSec: 14f);
            var initRes = solver.Solve(in initRule, DutyStrategyRuntime.Default, members, nowSec);
            AssertValidPartialBijection(in initRes, in initRule, members, currentAnchors.Count);

            for (var stepIdx = 0; stepIdx < steps.Length; stepIdx++)
            {
                var (targetCount, permSeed, jx, jz, replaceOne) = steps[stepIdx];
                nowSec += 0.4f;

                var nextAnchors = new List<Vector2>(targetCount);
                var keepCount = Math.Min(currentAnchors.Count, targetCount);
                for (var k = 0; k < keepCount; k++)
                {
                    if (replaceOne && k == 0)
                        nextAnchors.Add(new Vector2(22f + stepIdx * 3f, -18f + k * 4f));
                    else
                        nextAnchors.Add(currentAnchors[k] + new Vector2(jx, jz));
                }

                for (var add = keepCount; add < targetCount; add++)
                    nextAnchors.Add(new Vector2(-20f + (add * 5.5f), 16f + (stepIdx * 3.5f)));

                var permuted = PermuteCopy(nextAnchors.ToArray(), permSeed);
                currentAnchors = [.. permuted];

                var frameRule = BuildSingleSoakerRule(9100u, currentAnchors, resolveAtSec: 14f);
                var frameRes = solver.Solve(in frameRule, DutyStrategyRuntime.Default, members, nowSec);

                AssertValidPartialBijection(in frameRes, in frameRule, members, currentAnchors.Count);
                Assert.True(solver.TryGetStageDebugState(frameRes.StageIndex, nowSec, out var dbgRuleId,
                    out var dbgSelfSlot, out var dbgStdSlot, out var dbgLocked, out _, out _));
                Assert.Equal(9100u, dbgRuleId);
                Assert.Equal(frameRes.SelfSlotIndex, dbgSelfSlot);
                Assert.Equal(frameRes.StandardSelfSlotIndex, dbgStdSlot);
                Assert.Equal(frameRes.IsSelfLocked, dbgLocked);
            }
        }, seed: ResolveSeed("000000000013"), iter: 150, time: -1, threads: 1);
    }

    [Fact]
    public void AlignTowers_PureSlotReorderAndSubThresholdJitter_PreservesSelfCommitmentWithoutRebind()
    {
        var gen = Gen.Select(
            Gen.Int[2, 8],
            Gen.Select(Gen.Int[0, 1000], Gen.Float[-0.08f, 0.08f], Gen.Float[-0.08f, 0.08f]).Array[2, 5]);

        gen.Sample((count, frames) =>
        {
            var solver = new CombinatorialSlotSolver();
            var baseAnchors = new Vector2[count];
            var members = new SlotMemberState[count];
            for (var i = 0; i < count; i++)
            {
                // 各塔间距 >= 6y，远大于 0.25y AlignTowers 匹配容差，确保微抖与重排下双射唯一。
                baseAnchors[i] = new Vector2((i % 4) * 6f, (i / 4) * 6f);
                members[i] = new SlotMemberState
                {
                    EntityId = (ulong)(i + 1),
                    PartySlotIndex = i,
                    Role = i == 0 ? JobRole.MagicDps : JobRole.MeleeDps,
                    PositionXZ = baseAnchors[i],
                    MoveSpeedYalmsPerSec = 6f,
                    IsAlive = true,
                    IsSelf = i == 0
                };
            }

            var rule0 = BuildSingleSoakerRule(9200u, baseAnchors, resolveAtSec: 15f);
            var res0 = solver.Solve(in rule0, DutyStrategyRuntime.Default, members, nowSec: 2.0f);
            Assert.Equal(count, res0.AssignmentCount);
            Assert.Equal(0, res0.SelfSlotIndex);

            // 相对基准锚点加 <=0.08y 微抖（相邻两帧最大位移 <=0.16y < 0.25y AlignTowers 匹配阈值）
            var now = 2.0f;
            for (var f = 0; f < frames.Length; f++)
            {
                now += 0.35f;
                var (permSeed, dx, dz) = frames[f];
                var jitter = new Vector2(dx, dz);

                var order = BuildPermutationIndices(count, permSeed);
                var frameAnchors = new Vector2[count];
                var expectedSelfSlot = -1;
                for (var s = 0; s < count; s++)
                {
                    var origIdx = order[s];
                    frameAnchors[s] = baseAnchors[origIdx] + jitter;
                    if (origIdx == 0)
                        expectedSelfSlot = s;
                }

                var frameRule = BuildSingleSoakerRule(9200u, frameAnchors, resolveAtSec: 15f);
                var res = solver.Solve(in frameRule, DutyStrategyRuntime.Default, members, now);

                AssertValidPartialBijection(in res, in frameRule, members, count);
                Assert.Equal(count, res.AssignmentCount);
                Assert.Equal(expectedSelfSlot, res.SelfSlotIndex);
                Assert.False(res.DidRebindSelf);
                Assert.Equal(0, res.TotalSelfRebinds);
            }
        }, seed: ResolveSeed("000000000014"), iter: 140, time: -1, threads: 1);
    }

    private static SlotAssignmentSpec BuildSingleSoakerRule(uint ruleId, IReadOnlyList<Vector2> anchors, float resolveAtSec)
    {
        var slots = default(SlotCandidateBuffer8);
        for (var i = 0; i < anchors.Count; i++)
        {
            slots[i] = new SlotCandidateSpec
            {
                SlotIndex = (byte)i,
                AnchorXZ = anchors[i],
                CoreRadiusYalms = 3.0f,
                AllowedPositions = PartyPositionMask.All,
                IsVitalSlot = true,
                MinSoakers = 1,
                MaxSoakers = 1
            };
        }

        return new SlotAssignmentSpec
        {
            RuleId = ruleId,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = (byte)anchors.Count,
            Slots = slots,
            ResolveAtSec = resolveAtSec,
            AllowedPartyMask = PartyBitMask.All8,
            IsSingleSoakerTowerSet = true
        };
    }

    private static float ComputeExpectedGeneralPairCost(
        in SlotMemberState mem,
        int partyMaskSlot,
        in SlotCandidateSpec cand,
        DutyStrategyRuntime strategy)
    {
        if (!mem.IsAlive || mem.IsIncapacitated || (!cand.ForbiddenPartyMask.IsEmpty && cand.ForbiddenPartyMask.Has(partyMaskSlot)))
            return ForbiddenCost;

        var cost = Vector2.Distance(mem.PositionXZ, cand.AnchorXZ);
        if (cand.AllowedPositions != PartyPositionMask.None && mem.PartyPosition != PartyPosition.None
            && (cand.AllowedPositions & mem.PartyPosition.ToMask()) == PartyPositionMask.None)
        {
            cost += 500f;
        }

        if (cand.PreferredPosition != PartyPosition.None && cand.PreferredPosition == mem.PartyPosition)
            cost -= 25f;
        if (cand.Symbol != PairSymbol.None && mem.Symbol != PairSymbol.None)
            cost += cand.Symbol == mem.Symbol ? -200f : 2_000f;
        if (cand.PairGroupId != 0 && mem.GroupTag != SlotGroupTag.None)
            cost += (byte)mem.GroupTag == cand.PairGroupId ? -150f : 500f;

        if (cand.UptimeAffinity != SlotUptimeAffinity.Default)
        {
            var match = cand.UptimeAffinity switch
            {
                SlotUptimeAffinity.MeleeMaxUptime => mem.Role is JobRole.MeleeDps or JobRole.Tank,
                SlotUptimeAffinity.CasterLowMove => mem.Role is JobRole.MagicDps or JobRole.Healer,
                SlotUptimeAffinity.RangedFlex or SlotUptimeAffinity.OuterBait => mem.Role is JobRole.RangedDps or JobRole.MagicDps,
                _ => false
            };
            if (match)
                cost -= 4f;
        }

        if (mem.HasActiveStationAnchor)
        {
            var r = mem.ActiveStationRadiusYalms > 0.05f ? mem.ActiveStationRadiusYalms : CombinatorialSlotSolver.DefaultStationRadiusYalms;
            if (Vector2.Distance(cand.AnchorXZ, mem.ActiveStationCenterXZ) > r)
                cost += mem.StationLeavePenalty > 0f ? mem.StationLeavePenalty : CombinatorialSlotSolver.DefaultStationLeavePenalty;
        }

        cost += strategy.GetRoleRank(mem.PartyPosition) * 0.01f;
        return cost;
    }

    private static float[] BuildFirstFrameSingleSoakerMatrix(
        SlotMemberState[] members,
        IReadOnlyList<Vector2> anchors,
        float nowSec,
        float resolveAtSec,
        float exitMarginSec)
    {
        var mCount = members.Length;
        var sCount = anchors.Count;
        var size = Math.Max(mCount, sCount);
        var matrix = new float[size * size];
        Array.Fill(matrix, ForbiddenCost);

        var remaining = MathF.Max(0f, resolveAtSec - nowSec);
        for (var m = 0; m < mCount; m++)
        {
            var mem = members[m];
            var fillReach = MathF.Max(0f, remaining - exitMarginSec - CombinatorialSlotSolver.MinEmptySlotReachMarginSec) * mem.EffectiveMoveSpeed;
            for (var s = 0; s < sCount; s++)
            {
                var dist = Vector2.Distance(mem.PositionXZ, anchors[s]);
                if (dist > 3.0f + fillReach)
                    continue;
                var cost = dist + (DutyStrategyRuntime.Default.GetRoleRank(mem.PartyPosition) * 0.01f);
                if (dist <= 3.0f)
                    cost -= 1_000f;
                matrix[(m * size) + s] = cost;
            }
        }

        return matrix;
    }

    private static (float FullCost, int RealCount, float RealCost) SolveBruteForceSingleSoaker(
        float[] matrix,
        int n,
        int mCount,
        int sCount)
    {
        var used = new bool[n];
        var assign = new int[n];
        var bestFull = float.PositiveInfinity;
        var bestCount = 0;
        var bestRealCost = 0f;

        void Search(int row, float curFull)
        {
            if (row == n)
            {
                if (curFull < bestFull - 1e-4f)
                {
                    bestFull = curFull;
                    var rc = 0;
                    var rsum = 0f;
                    for (var r = 0; r < mCount; r++)
                    {
                        var c = assign[r];
                        if (c < sCount && matrix[(r * n) + c] < ForbiddenCost)
                        {
                            rc++;
                            rsum += matrix[(r * n) + c];
                        }
                    }

                    bestCount = rc;
                    bestRealCost = rsum;
                }

                return;
            }

            var rowOffset = row * n;
            for (var col = 0; col < n; col++)
            {
                if (used[col])
                    continue;
                used[col] = true;
                assign[row] = col;
                Search(row + 1, curFull + matrix[rowOffset + col]);
                used[col] = false;
            }
        }

        Search(0, 0f);
        return (bestFull, bestCount, bestRealCost);
    }

    private static float SolveBruteForceMinimumCost(float[] matrix, int n)
    {
        var used = new bool[n];
        var best = float.PositiveInfinity;
        SearchPermutations(matrix, n, row: 0, currentCost: 0f, used, ref best);
        return best;
    }

    private static void SearchPermutations(float[] matrix, int n, int row, float currentCost, bool[] used, ref float best)
    {
        if (row == n)
        {
            if (currentCost < best)
                best = currentCost;
            return;
        }

        var rowOffset = row * n;
        for (var col = 0; col < n; col++)
        {
            if (used[col])
                continue;
            used[col] = true;
            SearchPermutations(matrix, n, row + 1, currentCost + matrix[rowOffset + col], used, ref best);
            used[col] = false;
        }
    }

    private static void AssertValidPartialBijection(
        in SlotSolveResult result,
        in SlotAssignmentSpec rule,
        ReadOnlySpan<SlotMemberState> members,
        int slotCount)
    {
        Assert.InRange(result.AssignmentCount, 0, Math.Min(slotCount, members.Length));

        var seenSlots = new HashSet<int>();
        var seenEntities = new HashSet<ulong>();
        var selfFromEntries = -1;

        for (var i = 0; i < result.AssignmentCount; i++)
        {
            var entry = result.GetAssignment(i);
            Assert.InRange(entry.SlotIndex, 0, slotCount - 1);
            Assert.Equal(rule.Slots[entry.SlotIndex].AnchorXZ, entry.AnchorXZ);
            Assert.True(seenSlots.Add(entry.SlotIndex), $"Duplicate column assignment for slot {entry.SlotIndex}.");
            Assert.True(seenEntities.Add(entry.EntityId), $"Duplicate row assignment for entity {entry.EntityId}.");

            var mIdx = FindMemberIndex(members, entry.EntityId);
            Assert.True(mIdx >= 0, $"Assigned unknown entity {entry.EntityId}.");
            if (members[mIdx].IsSelf)
                selfFromEntries = entry.SlotIndex;
        }

        Assert.Equal(selfFromEntries, result.SelfSlotIndex);
        if (result.SelfSlotIndex >= 0)
        {
            Assert.InRange(result.SelfSlotIndex, 0, slotCount - 1);
            Assert.Equal(rule.Slots[result.SelfSlotIndex].AnchorXZ, result.SelfAnchorXZ);
        }
        else
        {
            Assert.Equal(Vector2.Zero, result.SelfAnchorXZ);
        }
    }

    private static int FindMemberIndex(ReadOnlySpan<SlotMemberState> members, ulong entityId)
    {
        for (var i = 0; i < members.Length; i++)
        {
            if (members[i].EntityId == entityId)
                return i;
        }

        return -1;
    }

    private static Dictionary<ulong, Vector2> ExtractEntityToAnchorMap(in SlotSolveResult result)
    {
        var dict = new Dictionary<ulong, Vector2>(result.AssignmentCount);
        for (var i = 0; i < result.AssignmentCount; i++)
        {
            var e = result.GetAssignment(i);
            dict[e.EntityId] = e.AnchorXZ;
        }

        return dict;
    }

    private static T[] PermuteCopy<T>(T[] source, int seed)
    {
        var order = BuildPermutationIndices(source.Length, seed);
        var copy = new T[source.Length];
        for (var i = 0; i < source.Length; i++)
            copy[i] = source[order[i]];
        return copy;
    }

    private static int[] BuildPermutationIndices(int n, int seed)
    {
        var idx = new int[n];
        for (var i = 0; i < n; i++)
            idx[i] = i;

        var state = (uint)seed * 747796405u + 2891336453u;
        for (var i = n - 1; i > 0; i--)
        {
            state = state * 1664525u + 1013904223u;
            var j = (int)(state % (uint)(i + 1));
            (idx[i], idx[j]) = (idx[j], idx[i]);
        }

        return idx;
    }
}
