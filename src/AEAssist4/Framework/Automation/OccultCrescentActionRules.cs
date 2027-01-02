using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using static AEAssist4.Config.PhantomActionOption;

namespace AEAssist4.Framework.Automation;

// 新月岛触发条件只读同期战斗快照。可用技能槽和目标射程以游戏当前状态为准。
internal sealed class OccultCrescentActionRules(IMemApiAction actions, IMemApiData? data)
{
    // 爆发技冷却归零（增伤尚未生效）以来的首次观察时刻，按爆发技 ID 记录；Reset、增伤生效或离开就绪态时清除。
    private readonly Dictionary<uint, long> _burstReadySinceMs = new();

    private const uint Predict = 41636;
    private const uint Dance = 46598;
    private const int StarfallMinimumHp = 99;
    private static readonly uint[] OffensivePredictions = [41637, 41638, 41640];
    // 爆发对齐等待参数：起手最多等 30s 让增伤先开；增伤剩余 CD ≤ 20s（一个增伤窗口）时留到窗口里打；
    // 后续循环爆发技冷却归零但增伤尚未生效时，给 6s 宽限等本职 ACR 先开增伤，超时兜底放行。
    private const long OpenerAlignMs = 30_000;
    private const float BurstAlignWindowMs = 20_000f;
    private const long BurstReadyGraceMs = 6_000;

    public static bool InOccultCrescent(uint territoryId) => territoryId is 1252 or 1346;

    public PhantomActionSlots ReadActions(in CombatFrame frame) => ReadActions(actions, frame);

    /// <summary>战斗结束/场景切换时清空爆发对齐的就绪计时。</summary>
    public void Reset() => _burstReadySinceMs.Clear();

    public static PhantomActionSlots ReadActions(IMemApiAction actions, in CombatFrame frame)
    {
        var active = actions.ReadPhantomActions();
        for (var index = 0; index < PhantomActionSlots.Count; index++)
        {
            var id = active[index];
            if (id == 0)
                continue;
            // 变招占用原来的槽；已显示的变招优先，部分客户端仍在副本槽报告基础动作。
            var actual = actions.CheckActionChange(id);
            active[index] = actual != id && OccultCrescentCatalog.Actions.ContainsKey(actual) ? actual : id switch
            {
                Predict => StatusAction(frame, 4265, 41637, Predict),
                Dance => StatusAction(frame, 4794, 46599, Dance),
                _ => id
            };
        }
        return active;
    }

    private static uint StatusAction(in CombatFrame frame, uint firstStatus, uint firstAction, uint fallback)
    {
        for (uint offset = 0; offset < 4; offset++)
            if (HasStatus(frame, frame.Player.ObjectId, firstStatus + offset))
                return firstAction + offset;
        return fallback;
    }

    public static (int Priority, int WeaknessPotency) Rank(in CombatFrame frame, PhantomAction action,
        in ResolvedActionTarget target, long timeUntilCastCompletesMs)
    {
        // 能打中弱点的技能排在其他进攻动作前，治疗与防护仍有更高优先级。
        if (HasStatus(frame, target.ObjectId, (uint)action.Weakness, timeUntilCastCompletesMs))
            return (55, action.WeaknessPotency);

        var priority = action.Trigger switch
        {
            PhantomTrigger.EmergencyGuard => 95,
            PhantomTrigger.Cleanse => 85,
            PhantomTrigger.SelfHeal or PhantomTrigger.Heal or PhantomTrigger.PartyHeal or PhantomTrigger.AreaHealTarget
                or PhantomTrigger.WhiteWind or PhantomTrigger.PartyElixir or PhantomTrigger.Chakra => 75,
            PhantomTrigger.SelfDefense or PhantomTrigger.PartyDefense => 65,
            PhantomTrigger.Vampire => 60,
            PhantomTrigger.CombatBuff or PhantomTrigger.Dance or PhantomTrigger.Predict
                or PhantomTrigger.ExposeWeakness => 50,
            PhantomTrigger.EnemyControl or PhantomTrigger.PointBlankControl or PhantomTrigger.EnemyDebuff => 40,
            PhantomTrigger.Attack or PhantomTrigger.HpCostAttack or PhantomTrigger.Missile => 30,
            _ => 35
        };
        if (action.Id is 49076 or 49084 or 49101)
            priority += 2;
        return (priority, 0);
    }

    public ResolvedActionTarget? SelectTarget(in CombatFrame frame, PhantomAction rule, DutyActionSettings settings,
        PhantomActionPolicy policy)
    {
        var player = frame.Player;
        var playerId = player.ObjectId;
        if (!TargetSelection.TryFindEntity(frame, playerId, out var self))
            return null;
        var inCombat = player.InCombat == true;
        // 无目标回退仅在战斗中启用：脱战（PreEngage 等）只认当前锁定目标，避免路过野怪就交技能。
        var target = inCombat ? CurrentEnemyOrNearest(frame) : CurrentEnemy(frame);
        var current = target ?? default;
        if (current.IsInvincible && RequiresDamageableEnemy(frame, rule, settings))
            return null;
        var engaged = inCombat && current.InCombat == true;
        var hp = FrameQuery.HpPercent(player);
        var hpThreshold = policy[HpAtMost];
        // 防护留给已知机制。残血自保和紧急保命仍可独立触发。
        if (rule.Mitigation != PhantomMitigation.None
            && rule.Trigger != PhantomTrigger.EmergencyGuard && !(rule.Trigger == PhantomTrigger.SelfDefense && hp <= 45))
            return null;
        var mp = FrameQuery.MpPercent(player) ?? 101;
        var gap = FrameQuery.HitboxDistanceYalms(player, current) ?? float.PositiveInfinity;
        var status = rule.Parameter;

        return rule.Trigger switch
        {
            PhantomTrigger.Attack => engaged && AttackCondition(rule.Id, current, gap, policy)
                && BurstAlignAllows(frame, playerId, policy) ? Lock(current) : null,
            PhantomTrigger.Missile => engaged && current.IsBoss == false && FrameQuery.HpPercent(current) >= 50 ? Lock(current) : null,
            PhantomTrigger.HpCostAttack => engaged && hp >= 35 && BurstAlignAllows(frame, playerId, policy) ? Lock(current) : null,
            PhantomTrigger.Vampire => engaged && hp <= 55 && IsThreatened(frame, self)
                && !HasStatus(frame, playerId, status) ? Lock(current) : null,
            PhantomTrigger.EnemyDebuff => engaged && !HasStatus(frame, current.ObjectId, status)
                && (rule.Id != 41642 || current.IsBoss == false)
                && (rule.Id != 41630 || !HasStatus(frame, current.ObjectId, 4802))
                && (rule.Id != 46605 || !HasStatus(frame, current.ObjectId, 4264)) ? Lock(current) : null,
            PhantomTrigger.EnemyControl => engaged && current.IsCasting == true && current.IsBoss == false
                && !HasStatus(frame, current.ObjectId, status) ? Lock(current) : null,
            PhantomTrigger.ExposeWeakness => engaged && !HasKnownWeakness(frame, current.ObjectId) ? Lock(current) : null,
            PhantomTrigger.PointBlankDamage => engaged && gap <= status ? Lock(self) : null,
            PhantomTrigger.PointBlankControl => engaged && gap <= status && current.IsCasting == true
                && !HasStatus(frame, current.ObjectId, 4248) ? Lock(self) : null,
            PhantomTrigger.Starfall => engaged && gap <= status && hp >= StarfallMinimumHp && !IsThreatened(frame, self) ? Lock(self) : null,
            PhantomTrigger.CombatBuff => engaged && !HasStatus(frame, playerId, status)
                && (rule.Id != 41599 || !HasStatus(frame, playerId, 4241))
                && (rule.Id != 41608 || !HasStatus(frame, playerId, 4250)) ? Lock(self) : null,
            PhantomTrigger.SelfHeal => hp <= hpThreshold ? Lock(self) : null,
            PhantomTrigger.SelfRegen => hp <= hpThreshold && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.Chakra => hp <= hpThreshold || mp <= policy[MpAtMost] ? Lock(self) : null,
            PhantomTrigger.Heal or PhantomTrigger.ManaHeal or PhantomTrigger.Cleanse
                or PhantomTrigger.DelayedHeal or PhantomTrigger.AreaHealTarget or PhantomTrigger.ThreatenedAlly
                or PhantomTrigger.EmergencyGuard => SelectAlly(frame, rule, self, policy),
            PhantomTrigger.PartyHeal => PartyNeedsRecovery(frame, self, status, hpThreshold) ? Lock(self) : null,
            PhantomTrigger.WhiteWind => hp >= 45 && PartyNeedsRecovery(frame, self, status, hpThreshold) ? Lock(self) : null,
            PhantomTrigger.PartyElixir => PartyNeedsRecovery(frame, self, status, hpThreshold, policy[MpAtMost]) ? Lock(self) : null,
            PhantomTrigger.SelfDefense => inCombat && hp <= 45 && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.PartyDefense => inCombat && PartyUnderThreat(frame, self) && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.SelfMaintenance => inCombat && !HasStatus(frame, playerId, status, 5000) ? Lock(self) : null,
            PhantomTrigger.PreEngage => player.InCombat == false && target.HasValue && gap <= 15 && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.Travel => player.InCombat == false && player.IsMoving == true
                && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.Float => player.InCombat == false && NearTrapControl(frame, 15)
                && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.Weather => frame.Encounter.WeatherId is 1 or 2
                ? PartyNeedsRecovery(frame, self, 15, OccultCrescentCatalog.Actions[41613].Policy(settings)[HpAtMost]) ? Lock(self) : null
                : engaged ? Lock(self) : null,
            PhantomTrigger.Predict => engaged && !HasStatus(frame, playerId, 4269)
                && CanStartPrediction(frame, self, settings, gap, hp) ? Lock(self) : null,
            PhantomTrigger.Dance => engaged && gap <= 30
                && (settings.IsActionEnabled(46599) || settings.IsActionEnabled(46600) || settings.IsActionEnabled(46601) || settings.IsActionEnabled(46602)) ? Lock(self) : null,
            _ => null
        };
    }

    internal static bool RequiresDamageableEnemy(in CombatFrame frame, PhantomAction rule, DutyActionSettings settings)
    {
        // Counterattacks and defensive buffs can protect against an invincible caster.
        if (rule.Mitigation != PhantomMitigation.None)
            return false;

        return rule.Trigger switch
        {
            PhantomTrigger.Attack or PhantomTrigger.HpCostAttack or PhantomTrigger.Missile
                or PhantomTrigger.ExposeWeakness or PhantomTrigger.PointBlankDamage or PhantomTrigger.Starfall
                or PhantomTrigger.Dance or PhantomTrigger.PreEngage => true,
            // Mage Masher, Pilfer Weapon and Mesmerize reduce incoming damage without a damaging hit.
            PhantomTrigger.EnemyDebuff => rule.Id is not (41624 or 41649 or 46605),
            PhantomTrigger.CombatBuff => rule.Id != 41610, // Hero's Rime also grants mitigation and stronger healing.
            PhantomTrigger.Predict => !TargetSelection.TryFindEntity(frame, frame.Player.ObjectId, out var self)
                || !NeedsHealingPrediction(frame, self, settings),
            // Drain Touch prevents lethal damage independently of HP absorption. Its trigger requires low HP and a threat.
            PhantomTrigger.Vampire => false,
            _ => false
        };
    }

    // 「爆发对齐」：①本职定时爆发增伤生效期间直接用（此窗口内优先于主职 GCD）；②起手增伤尚未开启时等增伤先开
    // （打进增伤+爆发药），最多等 OpenerAlignMs；③增伤即将开启（剩余 CD ≤ 一个增伤窗口）时留到增伤里打；
    // ④爆发技冷却已归零但增伤尚未生效时给短宽限（等本职 ACR 先开增伤），超时兜底放行；⑤其余情况冷却好了就用。
    internal bool BurstAlignAllows(in CombatFrame frame, ulong playerId, PhantomActionPolicy policy)
    {
        if (policy[OwnBuffOnly] == 0)
            return true;
        // 无定时爆发窗事实的职业（常驻维护增益、治疗等）条件不适用，不拦截——UI 也不展示该选项。
        if (!BurstWindowFacts.TryGet(frame.Player.JobId, out var window))
            return true;
        if (OwnDamageBuffActive(frame, playerId, window.BurstStatusIds))
        {
            _burstReadySinceMs.Remove(window.BurstActionId);
            return true;
        }
        var cooldownMs = actions.GetCooldownMs(window.BurstActionId);
        // 爆发技冷却读不到（未知哨兵）时不做对齐假设，避免永远拦截；离开就绪态即清零就绪计时。
        if (float.IsPositiveInfinity(cooldownMs) || cooldownMs < 0f)
        {
            _burstReadySinceMs.Remove(window.BurstActionId);
            return true;
        }
        if (cooldownMs > BurstAlignWindowMs)
        {
            _burstReadySinceMs.Remove(window.BurstActionId);
            return true; // 离增伤窗口还远：冷却好了就用。
        }
        if (cooldownMs > 0f)
        {
            _burstReadySinceMs.Remove(window.BurstActionId);
            return false; // 增伤即将开启：留到窗口里打。
        }
        // 爆发技已就绪但增伤尚未生效：宽限等待本职 ACR 先开增伤；起手用起手等待上限，后续循环用短宽限。
        var nowMs = frame.Header.SampledAtMs;
        var graceMs = frame.Encounter.CombatElapsedMs is not { } combatElapsedMs || combatElapsedMs <= OpenerAlignMs
            ? OpenerAlignMs
            : BurstReadyGraceMs;
        if (!_burstReadySinceMs.TryGetValue(window.BurstActionId, out var readySinceMs))
            _burstReadySinceMs[window.BurstActionId] = readySinceMs = nowMs;
        return nowMs - readySinceMs >= graceMs;
    }

    // 本职业定时爆发增伤状态任一处于生效期（事实表来自 BurstWindowFacts，不含常驻维护增益/减伤姿态/爆发药）。
    private static bool OwnDamageBuffActive(in CombatFrame frame, ulong playerId, ReadOnlyMemory<uint> burstStatusIds)
    {
        var statuses = frame.Statuses.Span;
        var ids = burstStatusIds.Span;
        for (var index = 0; index < statuses.Length; index++)
        {
            ref readonly var status = ref statuses[index];
            if (status.TargetObjectId != playerId || status.StatusId == 0)
                continue;
            for (var idIndex = 0; idIndex < ids.Length; idIndex++)
                if (ids[idIndex] == status.StatusId)
                    return true;
        }
        return false;
    }

    private static bool AttackCondition(uint id, in EntitySnapshot target, float gap, PhantomActionPolicy policy)
    {
        // 限制踢击位移距离，避免对远处敌人突进。偷盗留到敌人低血量时使用。
        return id switch
        {
            41595 => gap <= 5,
            41606 => policy[OnlyBoss] == 0 || target.IsBoss == true,
            41645 => FrameQuery.HpPercent(target) <= 30,
            _ => true
        };
    }

    private static bool NeedsHealingPrediction(in CombatFrame frame, in EntitySnapshot self, DutyActionSettings settings)
    {
        var blessing = OccultCrescentCatalog.Actions[41639];
        return settings.IsActionEnabled(blessing.Id)
            && PartyNeedsRecovery(frame, self, blessing.Parameter, blessing.Policy(settings)[HpAtMost]);
    }

    private static bool CanStartPrediction(in CombatFrame frame, in EntitySnapshot self, DutyActionSettings settings,
        float gap, int? hp)
    {
        if (NeedsHealingPrediction(frame, self, settings))
            return true;
        foreach (var id in OffensivePredictions)
        {
            if (!settings.IsActionEnabled(id))
                continue;
            var card = OccultCrescentCatalog.Actions[id];
            if (gap <= card.Parameter && (id != 41640 || hp >= StarfallMinimumHp && !IsThreatened(frame, self)))
                return true;
        }
        return false;
    }

    public ResolvedActionTarget? SelectMitigationTarget(in CombatFrame frame, PhantomAction rule, MitigationRequest request)
    {
        if (rule.Mitigation == PhantomMitigation.None
            || rule.DamageType is { } required && (request.EnemyActionId == 0 || data?.GetActionDamageType(request.EnemyActionId) != required))
            return null;

        var playerId = frame.Player.ObjectId;
        var recipientId = request.TargetObjectId;
        var buster = recipientId != 0;
        if (!buster)
            recipientId = request.MarkerKind is DamageMarkerKind.Stack or DamageMarkerKind.MultiHitStack
                && DamageMarkerTracker.IsPartyRecipient(frame, request.MarkerTargetObjectId) ? request.MarkerTargetObjectId
                : playerId;
        if (!TargetSelection.TryFindEntity(frame, recipientId, out var recipient) || recipient.IsDead != false)
            return null;

        var untilImpactMs = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (HasStatus(frame, rule.Mitigation == PhantomMitigation.Self ? playerId : recipientId, rule.Parameter, untilImpactMs))
            return null;

        switch (rule.Mitigation)
        {
            case PhantomMitigation.Ally:
                if (rule.Trigger == PhantomTrigger.EmergencyGuard && (!buster || rule.Id == 41644 && recipientId == playerId))
                    return null;
                return Lock(recipient);
            case PhantomMitigation.Self when buster && recipientId != playerId:
                return null;
            case PhantomMitigation.Party when recipientId != playerId
                && !Within(frame.Player.PositionYalms, recipient.PositionYalms, rule.MitigationRadius):
                return null;
            case PhantomMitigation.Counterattack:
                // 魔跳跃的减伤只有两秒，等到近命中时再对施法者出招。
                if (buster && recipientId != playerId || untilImpactMs > 1850)
                    return null;
                var enemy = request.CasterObjectId == 0 ? CurrentEnemy(frame)
                    : TargetSelection.TryFindEntity(frame, request.CasterObjectId, out var caster) ? caster : (EntitySnapshot?)null;
                return enemy is { IsHostile: true, IsDead: false } hostile ? Lock(hostile) : null;
            default:
                return TargetSelection.TryFindEntity(frame, playerId, out var self) ? Lock(self) : null;
        }
    }

    private ResolvedActionTarget? SelectAlly(in CombatFrame frame, PhantomAction rule, in EntitySnapshot self, PhantomActionPolicy policy)
    {
        ResolvedActionTarget? best = null;
        var bestScore = int.MaxValue;
        var selfOnly = policy[SelfOnly] != 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            var isSelf = entity.ObjectId == self.ObjectId;
            if (entity.IsTargetable != true || entity.IsDead != false
                || !isSelf && (entity.Category != CombatEntityCategory.PartyMember || selfOnly)
                || isSelf && rule.Id == 41644)
                continue;
            if (FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } distance || distance > 30)
                continue;
            var score = AllyScore(frame, rule, entity, policy);
            if (score >= bestScore)
                continue;
            if (Lock(entity) is not { } frozen || actions.CheckActionRange(rule.Id, frozen) != ActionRangeCheck.Ok)
                continue;
            best = frozen;
            bestScore = score;
        }
        return best;
    }

    private static int AllyScore(in CombatFrame frame, PhantomAction rule, in EntitySnapshot entity, PhantomActionPolicy policy)
    {
        var id = entity.ObjectId;
        var hp = FrameQuery.HpPercent(entity) ?? 101;
        var mp = FrameQuery.MpPercent(entity) ?? 101;
        var parameter = rule.Parameter;
        return rule.Trigger switch
        {
            PhantomTrigger.Heal when hp <= policy[HpAtMost] => hp,
            PhantomTrigger.ManaHeal when mp <= policy[MpAtMost] => mp,
            PhantomTrigger.Cleanse when !HasStatus(frame, id, parameter) && FrameQuery.HasDispellableDebuff(frame, id) => hp,
            PhantomTrigger.DelayedHeal when !HasStatus(frame, id, parameter) && IsThreatened(frame, entity) => hp,
            PhantomTrigger.AreaHealTarget when PartyNeedsRecovery(frame, entity, parameter, policy[HpAtMost]) => hp,
            PhantomTrigger.ThreatenedAlly when !HasStatus(frame, id, parameter) && IsThreatened(frame, entity) => hp,
            PhantomTrigger.EmergencyGuard when hp <= 35 && !HasStatus(frame, id, parameter) && IsThreatened(frame, entity) => hp,
            _ => int.MaxValue
        };
    }

    private static EntitySnapshot? CurrentEnemy(in CombatFrame frame) =>
        frame.CurrentTarget.ObjectId is { } id && TargetSelection.TryFindEntity(frame, id, out var target)
            && target is { IsHostile: true, IsTargetable: true, IsDead: false, IsDummy: not true } ? target : null;

    // 战斗中玩家未锁定目标（FATE 群怪、自动选敌关闭）时，回退取最近的交战敌人；
    // 仅在战斗中调用（脱战的 PreEngage 只认当前目标）。公共探索区优先限定仇恨列表与 FATE 归属，
    // 避免对他人拉着的野怪出手；射程校验仍由提交时把关，无敌目标交给 RequiresDamageableEnemy 拦截。
    private static EntitySnapshot? CurrentEnemyOrNearest(in CombatFrame frame)
    {
        var current = CurrentEnemy(frame);
        if (current.HasValue)
            return current;
        if (frame.Player.PositionYalms is not { } playerPosition)
            return null;
        var activeFateId = frame.Encounter.ActiveFateId;
        var enemyList = frame.EnemyList;
        EntitySnapshot? best = null;
        var bestDistanceSq = float.MaxValue;
        var entities = frame.Entities.Span;
        for (var index = 0; index < entities.Length; index++)
        {
            ref readonly var entity = ref entities[index];
            if (entity is not { ObjectId: > 0, IsHostile: true, IsTargetable: true, IsDead: false, IsDummy: not true, InCombat: true }
                || entity.IsInvincible == true)
                continue;
            // 处于 FATE 时只考虑本 FATE 的怪（FateId 未知的怪交给仇恨列表把关）。
            if (activeFateId is { } fate && entity.FateId is { } entityFate && entityFate != fate)
                continue;
            // 仇恨列表可用时只在已进列表的敌人里选，避免打到公共探索区他人目标。
            if (enemyList.IsAvailable && !enemyList.Contains(entity.ObjectId))
                continue;
            if (entity.PositionYalms is not { } position)
                continue;
            var distanceSq = Vector3.DistanceSquared(playerPosition, position);
            if (distanceSq >= bestDistanceSq)
                continue;
            bestDistanceSq = distanceSq;
            best = entity;
        }
        return best;
    }

    private static bool IsThreatened(in CombatFrame frame, in EntitySnapshot ally)
    {
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is not { IsHostile: true, IsDead: false, InCombat: true })
                continue;
            if (enemy.CastTargetObjectId == ally.ObjectId && enemy.CastRemainingMs is > 0 and <= 5000
                || enemy.CurrentTargetObjectId == ally.ObjectId && Within(enemy.PositionYalms, ally.PositionYalms, 8))
                return true;
        }
        return false;
    }

    private static bool PartyUnderThreat(in CombatFrame frame, in EntitySnapshot self)
    {
        if (IsThreatened(frame, self))
            return true;
        foreach (ref readonly var member in frame.Party.Span)
            if (member.IsDead == false && Within(member.PositionYalms, self.PositionYalms, 20)
                && TargetSelection.TryFindEntity(frame, member.ObjectId, out var entity) && IsThreatened(frame, entity))
                return true;
        return false;
    }

    private static bool PartyNeedsRecovery(in CombatFrame frame, in EntitySnapshot center, float radius, int hpThreshold, int? mpThreshold = null)
    {
        var player = frame.Player;
        if (Within(player.PositionYalms, center.PositionYalms, radius)
            && (FrameQuery.HpPercent(player) <= hpThreshold || FrameQuery.MpPercent(player) <= mpThreshold))
            return true;
        foreach (ref readonly var member in frame.Party.Span)
            if (member.IsDead == false && Within(member.PositionYalms, center.PositionYalms, radius)
                && (FrameQuery.HpPercent(member) <= hpThreshold || FrameQuery.MpPercent(member) <= mpThreshold))
                return true;
        return false;
    }

    private static bool HasKnownWeakness(in CombatFrame frame, ulong id)
        => HasStatus(frame, id, (uint)PhantomWeakness.Fire) || HasStatus(frame, id, (uint)PhantomWeakness.Ice)
            || HasStatus(frame, id, (uint)PhantomWeakness.Lightning) || HasStatus(frame, id, (uint)PhantomWeakness.Wind);

    private static bool HasStatus(in CombatFrame frame, ulong id, uint status, long minimumMs = 0)
        => status != 0 && FrameQuery.Status(frame, id, status) is { } value
            && (value.RemainingMs is not { } remaining || remaining > minimumMs);

    private static bool NearTrapControl(in CombatFrame frame, float range)
    {
        foreach (ref readonly var entity in frame.Entities.Span)
            if (entity.DataId is >= 2014563 and <= 2014566 or 2014573 or 2014574
                && Within(frame.Player.PositionYalms, entity.PositionYalms, range))
                return true;
        return false;
    }

    private static bool Within(Vector3? left, Vector3? right, float range) =>
        left is { } a && right is { } b && Vector3.DistanceSquared(a, b) <= range * range;

    private static ResolvedActionTarget? Lock(in EntitySnapshot entity) =>
        entity.ObjectId != 0 && entity.IsTargetable == true ? ActionTargetResolver.FreezeEntity(entity) : null;
}
