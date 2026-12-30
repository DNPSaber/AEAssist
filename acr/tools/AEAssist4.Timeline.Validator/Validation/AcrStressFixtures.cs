using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Simulation;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>高难压力测试剖面类型：用于在 <c>eval-acr</c> 与 <c>audit-acr --grid</c> 中驱动长移动、团辅漂移、双目标斩杀与近战远离等压力工况。</summary>
public enum StressProfileKind
{
    /// <summary>无额外压力（保持默认场景行为）。</summary>
    None = 0,

    /// <summary>4 段确定性 10 秒连续移动窗口。</summary>
    LongMove = 1,

    /// <summary>队友团辅相对标准 120 秒周期发生 ±5 秒漂移，并施加可被观测的队友团辅状态。</summary>
    BuffDrift = 2,

    /// <summary>双目标血量不均转火与周期性 Add 斩杀刷新。</summary>
    AddExecute = 3,

    /// <summary>近战周期性被迫远离至 8y–15y。</summary>
    MeleeDisengage = 4,
}

/// <summary>高难压力靶子夹具与共享运行时驱动器，供 <see cref="EvalAcrCommand"/> 与 <see cref="AuditAcrCommand"/> 共用。</summary>
public static class AcrStressFixtures
{
    /// <summary>主目标 Boss 的实体 ObjectId（与模拟世界默认木桩 <c>DummyObjectId</c> 对齐）。</summary>
    public const ulong BossObjectId = 10UL;

    /// <summary>周期性刷新 Add 的实体 ObjectId。</summary>
    public const ulong AddObjectId = 11UL;

    private const ulong DefaultTeammateFallbackId = 1002UL;
    private const uint BattleVoiceStatusId = 141u;
    private const uint TechnicalFinishStatusId = 1822u;
    private const long TeammateBuffDurationMs = 20_000;

    private const uint BossMaxHp = 10_000_000;
    private const uint AddMaxHp = 1_000_000;
    private const uint AddStartHp = 350_000;
    private const uint AddEndHp = 30_000;
    private const long AddWindowDurationMs = 25_000;

    private static readonly (long StartMs, long EndMs)[] AddActiveWindows =
    [
        (30_000, 55_000),
        (105_000, 130_000),
        (180_000, 205_000),
    ];

    /// <summary>队友团辅 ±5 秒漂移下的绝对支援窗口表（锚定战斗开始时刻）。</summary>
    public static readonly SimulatedSupportWindow[] BuffDriftSupportWindows =
    [
        new(5_000, 25_000),
        new(120_000, 140_000),
        new(250_000, 270_000),
        new(365_000, 385_000),
    ];

    /// <summary>判定给定战斗时刻是否处于 <see cref="StressProfileKind.LongMove"/> 的 4 段 10 秒连续移动窗内。</summary>
    public static bool IsLongMoveWindow(long elapsedMs) =>
        elapsedMs is (>= 22_000 and < 32_000)
            or (>= 78_000 and < 88_000)
            or (>= 134_000 and < 144_000)
            or (>= 190_000 and < 200_000);

    /// <summary>返回 <see cref="StressProfileKind.MeleeDisengage"/> 在给定战斗时刻的目标判定框距离（yalms）。</summary>
    public static float DesiredHitboxDistance(long nowMs) => nowMs switch
    {
        >= 25_000 and < 35_000 => 8.0f,
        >= 85_000 and < 95_000 => 12.0f,
        >= 145_000 and < 155_000 => 15.0f,
        >= 205_000 and < 215_000 => 10.0f,
        _ => 2.5f,
    };

    /// <summary>根据压力剖面生成对应的模拟队伍规格；非 <see cref="StressProfileKind.BuffDrift"/> 时返回默认规格。</summary>
    public static SimulatedPartySpec CreatePartySpec(StressProfileKind kind) =>
        kind == StressProfileKind.BuffDrift
            ? SimulatedPartySpec.Default with { SupportWindows = BuffDriftSupportWindows }
            : SimulatedPartySpec.Default;

    /// <summary>构造 <see cref="StressProfileKind.AddExecute"/> 初始双目标敌对实体列表（Boss 存活，Add 初始休眠待 30 秒刷新）。</summary>
    public static SimEntity[] CreateInitialAddExecuteHostiles(ulong playerObjectId = 1UL) =>
    [
        new SimEntity(
            new EntitySnapshot(
                BossObjectId, (uint)BossObjectId, CombatEntityCategory.Hostile,
                new Vector3(0f, 0f, 3f), 0.5f, 0f,
                false, false, null, null,
                IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
                BossMaxHp, BossMaxHp, 0, 0, playerObjectId, IsDummy: false)
            {
                IsBoss = true,
            },
            "StressBoss"),
        new SimEntity(
            new EntitySnapshot(
                AddObjectId, (uint)AddObjectId, CombatEntityCategory.Hostile,
                new Vector3(1.5f, 0f, 3.2f), 0.5f, 0f,
                false, false, null, null,
                IsTargetable: false, IsHostile: true, IsDead: true, InCombat: false,
                0, AddMaxHp, 0, 0, playerObjectId, IsDummy: false)
            {
                IsBoss = false,
            },
            "StressAdd"),
    ];

    /// <summary>按期望判定框距离调整指定实体的坐标位置（仅当坐标变化时写回世界实体表）。</summary>
    public static void UpdateTargetDistance(SimulatedCombatWorld world, ulong targetObjectId, float desiredHitboxDistance)
    {
        var span = world.Entities;
        var updated = new SimEntity[span.Length];
        var changed = false;
        for (var i = 0; i < span.Length; i++)
        {
            var ent = span[i];
            if (ent.Snapshot.ObjectId == targetObjectId)
            {
                var targetZ = desiredHitboxDistance + world.Player.HitboxRadiusYalms + (ent.Snapshot.HitboxRadiusYalms ?? 0f);
                var targetPos = new Vector3(0f, 0f, targetZ);
                if (ent.Snapshot.PositionYalms != targetPos)
                {
                    ent = ent with { Snapshot = ent.Snapshot with { PositionYalms = targetPos } };
                    changed = true;
                }
            }

            updated[i] = ent;
        }

        if (changed)
            world.SetEntities(updated);
    }

    /// <summary>按压力剖面创建每场运行态驱动器；<see cref="StressProfileKind.None"/> 返回 <c>null</c>。</summary>
    public static StressRunDriver? CreateDriver(StressProfileKind kind) =>
        kind == StressProfileKind.None ? null : new StressRunDriver(kind);

    /// <summary>单场压力模拟的轻量化运行期状态驱动器。</summary>
    public sealed class StressRunDriver
    {
        private readonly bool[] _appliedBuffWindows;

        /// <summary>初始化指定压力剖面的运行态驱动器。</summary>
        public StressRunDriver(StressProfileKind kind)
        {
            Kind = kind;
            _appliedBuffWindows = kind == StressProfileKind.BuffDrift
                ? new bool[BuffDriftSupportWindows.Length]
                : [];
        }

        /// <summary>当前驱动的压力剖面类型。</summary>
        public StressProfileKind Kind { get; }

        /// <summary>在世界初始化阶段应用压力剖面所需的队伍规格或双目标实体。</summary>
        public void ApplySetup(SimulatedCombatWorld world)
        {
            switch (Kind)
            {
                case StressProfileKind.BuffDrift:
                    world.DeclareParty(CreatePartySpec(Kind));
                    break;

                case StressProfileKind.AddExecute:
                {
                    var playerId = world.Player.ObjectId;
                    var current = world.Entities;
                    var partyEntities = new List<SimEntity>(current.Length);
                    SimEntity? playerEntity = null;
                    for (var i = 0; i < current.Length; i++)
                    {
                        var ent = current[i];
                        if (ent.Snapshot.ObjectId == playerId)
                            playerEntity = ent;
                        else if (ent.Snapshot.Category != CombatEntityCategory.Hostile)
                            partyEntities.Add(ent);
                    }

                    var hostiles = CreateInitialAddExecuteHostiles(playerId);
                    var rebuilt = new List<SimEntity>(partyEntities.Count + hostiles.Length + 1);
                    if (playerEntity is { } pe)
                        rebuilt.Add(pe);
                    rebuilt.AddRange(hostiles);
                    rebuilt.AddRange(partyEntities);
                    world.SetEntities(CollectionsMarshal.AsSpan(rebuilt));
                    world.SetCurrentTarget(BossObjectId);
                    world.SetUserTargetObservation(TargetObservationOrigin.User, BossObjectId, CombatEntityCategory.Hostile);
                    break;
                }
            }
        }

        /// <summary>在每个模拟步进前更新压力剖面对应的移动、队友团辅、Add 斩杀或拉远状态。</summary>
        public void BeforeTick(SimulatedCombatWorld world)
        {
            if (Kind == StressProfileKind.None || !world.IsInCombat)
                return;

            var combatMs = world.CombatElapsedMs;
            switch (Kind)
            {
                case StressProfileKind.LongMove:
                {
                    var shouldMove = IsLongMoveWindow(combatMs);
                    if (world.Player.IsMoving != shouldMove)
                        world.SetPlayer(world.Player with { IsMoving = shouldMove });
                    break;
                }

                case StressProfileKind.BuffDrift:
                    ApplyDriftedTeammateBuffIfDue(world, combatMs);
                    break;

                case StressProfileKind.AddExecute:
                    UpdateAddExecuteState(world, combatMs);
                    break;

                case StressProfileKind.MeleeDisengage:
                    UpdateTargetDistance(world, BossObjectId, DesiredHitboxDistance(combatMs));
                    break;
            }
        }

        private void ApplyDriftedTeammateBuffIfDue(SimulatedCombatWorld world, long combatMs)
        {
            for (var i = 0; i < BuffDriftSupportWindows.Length; i++)
            {
                if (_appliedBuffWindows[i])
                    continue;

                var win = BuffDriftSupportWindows[i];
                if (combatMs >= win.StartMs && combatMs < win.EndMs)
                {
                    _appliedBuffWindows[i] = true;
                    var playerId = world.Player.ObjectId;
                    var teammateId = ResolveFirstTeammateId(world, playerId);
                    var statusId = world.Player.Job == JobId.Dancer
                        ? BattleVoiceStatusId
                        : TechnicalFinishStatusId;
                    world.ApplyNpcStatus(
                        playerId,
                        statusId,
                        sourceObjectId: teammateId,
                        durationMs: TeammateBuffDurationMs);
                }
            }
        }

        private static ulong ResolveFirstTeammateId(SimulatedCombatWorld world, ulong playerId)
        {
            foreach (ref readonly var member in world.Party)
            {
                if (member.ObjectId != playerId)
                    return member.ObjectId;
            }

            return DefaultTeammateFallbackId;
        }

        private static void UpdateAddExecuteState(SimulatedCombatWorld world, long combatMs)
        {
            var isActive = false;
            uint desiredHp = 0;
            foreach (var (startMs, endMs) in AddActiveWindows)
            {
                if (combatMs >= startMs && combatMs < endMs)
                {
                    isActive = true;
                    var progress = Math.Clamp((combatMs - startMs) / (double)AddWindowDurationMs, 0.0, 1.0);
                    var rawHp = Math.Round(AddStartHp - ((AddStartHp - AddEndHp) * progress));
                    desiredHp = (uint)Math.Clamp((long)rawHp, AddEndHp, AddStartHp);
                    break;
                }
            }

            var desiredDead = !isActive;
            var desiredTargetable = isActive;
            var desiredInCombat = isActive;

            var span = world.Entities;
            var updated = new SimEntity[span.Length];
            var changed = false;
            for (var i = 0; i < span.Length; i++)
            {
                var ent = span[i];
                if (ent.Snapshot.ObjectId == AddObjectId)
                {
                    var snap = ent.Snapshot;
                    if (snap.CurrentHp != desiredHp
                        || snap.IsDead != desiredDead
                        || snap.IsTargetable != desiredTargetable
                        || snap.InCombat != desiredInCombat)
                    {
                        ent = ent with
                        {
                            Snapshot = snap with
                            {
                                CurrentHp = desiredHp,
                                IsDead = desiredDead,
                                IsTargetable = desiredTargetable,
                                InCombat = desiredInCombat,
                            }
                        };
                        changed = true;
                    }
                }

                updated[i] = ent;
            }

            if (changed)
                world.SetEntities(updated);

            var currentTargetId = world.CurrentTargetObjectId;
            var needResetToBoss = currentTargetId is null;
            if (!needResetToBoss && currentTargetId is { } tid)
            {
                if (!world.TryGetEntity(tid, out var currentEntity)
                    || currentEntity.Snapshot.IsTargetable != true
                    || currentEntity.Snapshot.IsDead == true)
                {
                    needResetToBoss = true;
                }
            }

            if (needResetToBoss)
            {
                world.SetCurrentTarget(BossObjectId);
                world.SetUserTargetObservation(TargetObservationOrigin.User, BossObjectId, CombatEntityCategory.Hostile);
            }
        }
    }
}
