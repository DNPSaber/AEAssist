using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;
using AEAssist4.Jobs.WhiteMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证 Wave 0 的挑衅（util.provoke）、退避（ShirkOtherTank）与友方单体减伤 target 模式路由。</summary>
public sealed class PosCommandTargetingTests
{
    private const ulong PlayerId = 1;
    private const ulong CoTankId = 2;
    private const ulong HealerId = 3;
    private const ulong DpsId = 4;
    private const ulong BossId = 100;
    private const ulong AddId = 101;

    [Fact]
    public void AllyMitigationSpecDeclaresOptionalTargetParameter()
    {
        var tankSpec = AcrCommonCommands.AllyMitigationSpec("Tank ally mit.", "mit.ally.nascent_flash", tankDefaultCoTank: true);
        var healerSpec = AcrCommonCommands.AllyMitigationSpec("Healer ally mit.", "mit.ally.benison", tankDefaultCoTank: false);

        foreach (var spec in new[] { tankSpec, healerSpec })
        {
            var param = Assert.Single(spec.Parameters!);
            Assert.Equal("target", param.Name);
            Assert.Equal(TimelineValueKind.Utf8String, param.Kind);
            Assert.False(param.Required);
            Assert.Equal("auto", param.DefaultValue?.Utf8String);
            Assert.Equal(new[] { "auto", "cotank", "boss_target", "mt", "st" }, param.AllowedValues);
        }
    }

    [Fact]
    public void ExecuteProvokePrefersCurrentTargetThenNearestBossAndSetsAllowIdleOgcd()
    {
        var boss = HostileEntity(BossId, new Vector3(0, 0, 12f), isBoss: true);
        var closeAdd = HostileEntity(AddId, new Vector3(0, 0, 4f), isBoss: false);
        var provokeState = ReadyState(WarriorActions.Provoke);

        // 1. 当前目标为合法敌对且在射程内 -> 优先挑衅当前目标（即使不是 Boss）。
        var curFrame = MakeFrame(JobId.Warrior, new[] { boss, closeAdd }, Array.Empty<PartyMemberSnapshot>(), new[] { provokeState }, currentTarget: AddId);
        var curRes = AcrCommonCommands.ExecuteProvoke(curFrame, WarriorActions.Provoke, WarriorJobFacts.ProvokeRange, JobId.Warrior);
        Assert.Equal(NamedCommandOutcome.Execute, curRes.Outcome);
        Assert.Equal(ActionTarget.ForObjectId(AddId), curRes.Intent.Target);
        Assert.True(curRes.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        // 2. 当前目标为空 -> 在已准入敌对中优先 Boss 而非更近的小怪。
        var bossFrame = MakeFrame(JobId.Warrior, new[] { boss, closeAdd }, Array.Empty<PartyMemberSnapshot>(), new[] { provokeState }, currentTarget: null);
        var bossRes = AcrCommonCommands.ExecuteProvoke(bossFrame, WarriorActions.Provoke, WarriorJobFacts.ProvokeRange, JobId.Warrior);
        Assert.Equal(NamedCommandOutcome.Execute, bossRes.Outcome);
        Assert.Equal(ActionTarget.ForObjectId(BossId), bossRes.Intent.Target);
        Assert.True(bossRes.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        // 3. 非战斗拒绝。
        var oocFrame = curFrame with { Encounter = curFrame.Encounter with { InCombat = false } };
        Assert.Equal(NamedCommandOutcome.Rejected, AcrCommonCommands.ExecuteProvoke(oocFrame, WarriorActions.Provoke, WarriorJobFacts.ProvokeRange, JobId.Warrior).Outcome);

        // 4. 冷却中拒绝。
        var cdFrame = curFrame with { ActionStates = new[] { provokeState with { IsUsable = false, IsOffCooldown = false } } };
        Assert.Equal(NamedCommandOutcome.Rejected, AcrCommonCommands.ExecuteProvoke(cdFrame, WarriorActions.Provoke, WarriorJobFacts.ProvokeRange, JobId.Warrior).Outcome);

        // 5. 超射程拒绝。
        var farBoss = HostileEntity(BossId, new Vector3(0, 0, 40f), isBoss: true);
        var farFrame = MakeFrame(JobId.Warrior, new[] { farBoss }, Array.Empty<PartyMemberSnapshot>(), new[] { provokeState }, currentTarget: BossId);
        Assert.Equal(NamedCommandOutcome.Rejected, AcrCommonCommands.ExecuteProvoke(farFrame, WarriorActions.Provoke, WarriorJobFacts.ProvokeRange, JobId.Warrior).Outcome);
    }

    [Fact]
    public void ExecuteShirkCoTankSetsAllowIdleOgcd()
    {
        var coTank = Member(2, CoTankId, JobId.Paladin, JobRole.Tank, PartyPosition.ST, 90);
        var frame = MakeFrame(JobId.Warrior, new[] { HostileEntity(BossId, new Vector3(0, 0, 3f), true) }, new[] { coTank }, new[] { ReadyState(WarriorActions.Shirk) }, currentTarget: BossId);
        var res = AcrCommonCommands.ExecuteShirkCoTank(frame, WarriorActions.Shirk, WarriorJobFacts.ShirkRange, JobId.Warrior);
        Assert.Equal(NamedCommandOutcome.Execute, res.Outcome);
        Assert.Equal(ActionTarget.ForObjectId(CoTankId), res.Intent.Target);
        Assert.True(res.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
    }

    [Fact]
    public void TankExecuteAllyMitigationSupportsAutoCoTankMtStAndBossTargetModes()
    {
        var stTank = Member(2, CoTankId, JobId.Paladin, JobRole.Tank, PartyPosition.ST, 95);
        var lowDps = Member(3, DpsId, JobId.Samurai, JobRole.MeleeDps, PartyPosition.D1, 40);
        var healer = Member(4, HealerId, JobId.WhiteMage, JobRole.Healer, PartyPosition.H1, 80);
        var boss = HostileEntity(BossId, new Vector3(0, 0, 4f), isBoss: true, targetId: CoTankId);
        var actionState = ReadyState(WarriorActions.NascentFlash);

        // auto + 显式友方目标优先。
        var explicitFrame = MakeFrame(JobId.Warrior, new[] { boss }, new[] { stTank, lowDps, healer }, new[] { actionState }, currentTarget: DpsId);
        var explicitRes = AcrCommonCommands.ExecuteAllyMitigation(
            explicitFrame, WarriorActions.NascentFlash, WarriorJobFacts.NascentFlashRange, JobId.Warrior,
            actionMinLevel: WarriorJobFacts.NascentFlashLevel, context: ContextWithTarget("auto"), preferCoTankFallback: true);
        Assert.Equal(ActionTarget.ForObjectId(DpsId), explicitRes.Intent.Target);

        // auto 无显式友方目标 -> 坦克默认优先搭档坦（而非血量更低的 DPS）。
        var autoFrame = MakeFrame(JobId.Warrior, new[] { boss }, new[] { stTank, lowDps, healer }, new[] { actionState }, currentTarget: BossId);
        var autoRes = AcrCommonCommands.ExecuteAllyMitigation(
            autoFrame, WarriorActions.NascentFlash, WarriorJobFacts.NascentFlashRange, JobId.Warrior,
            actionMinLevel: WarriorJobFacts.NascentFlashLevel, context: new NamedCommandContext(1, default), preferCoTankFallback: true);
        Assert.Equal(ActionTarget.ForObjectId(CoTankId), autoRes.Intent.Target);

        // cotank 无搭档坦时拒绝。
        var soloTankFrame = MakeFrame(JobId.Warrior, new[] { boss }, new[] { lowDps, healer }, new[] { actionState }, currentTarget: BossId);
        Assert.Equal(
            NamedCommandOutcome.Rejected,
            AcrCommonCommands.ExecuteAllyMitigation(
                soloTankFrame, WarriorActions.NascentFlash, WarriorJobFacts.NascentFlashRange, JobId.Warrior,
                actionMinLevel: WarriorJobFacts.NascentFlashLevel, context: ContextWithTarget("cotank"), preferCoTankFallback: true).Outcome);

        // st 精准命中 ST 位置。
        var stRes = AcrCommonCommands.ExecuteAllyMitigation(
            autoFrame, WarriorActions.NascentFlash, WarriorJobFacts.NascentFlashRange, JobId.Warrior,
            actionMinLevel: WarriorJobFacts.NascentFlashLevel, context: ContextWithTarget("st"), preferCoTankFallback: true);
        Assert.Equal(ActionTarget.ForObjectId(CoTankId), stRes.Intent.Target);

        // 非法 target 参数拒绝。
        Assert.Equal(
            NamedCommandOutcome.Rejected,
            AcrCommonCommands.ExecuteAllyMitigation(
                autoFrame, WarriorActions.NascentFlash, WarriorJobFacts.NascentFlashRange, JobId.Warrior,
                actionMinLevel: WarriorJobFacts.NascentFlashLevel, context: ContextWithTarget("invalid"), preferCoTankFallback: true).Outcome);
    }

    [Fact]
    public void HealerExecuteAllyMitigationFollowsBossTargetMtStAndSelf()
    {
        var mtTank = Member(2, CoTankId, JobId.Warrior, JobRole.Tank, PartyPosition.MT, 100);
        var stTank = Member(3, 5UL, JobId.Paladin, JobRole.Tank, PartyPosition.ST, 60);
        var bossOnMt = HostileEntity(BossId, new Vector3(0, 0, 4f), isBoss: true, targetId: CoTankId);
        var bossOnSelf = HostileEntity(BossId, new Vector3(0, 0, 4f), isBoss: true, targetId: PlayerId);
        var actionState = ReadyState(WhiteMageActions.Benison);

        // auto 默认走 boss_target（即使 ST 血量更低，依然保护当前 Boss 目标 MT）。
        var mtFrame = MakeFrame(JobId.WhiteMage, new[] { bossOnMt }, new[] { mtTank, stTank }, new[] { actionState }, currentTarget: BossId);
        var autoRes = AcrCommonCommands.ExecuteAllyMitigation(
            mtFrame, WhiteMageActions.Benison, WhiteMageJobFacts.HealRange, JobId.WhiteMage,
            preferTankAndSelfFallback: true, context: new NamedCommandContext(1, default));
        Assert.Equal(ActionTarget.ForObjectId(CoTankId), autoRes.Intent.Target);

        // 显式 target: "st" 命中 ST。
        var stRes = AcrCommonCommands.ExecuteAllyMitigation(
            mtFrame, WhiteMageActions.Benison, WhiteMageJobFacts.HealRange, JobId.WhiteMage,
            preferTankAndSelfFallback: true, context: ContextWithTarget("st"));
        Assert.Equal(ActionTarget.ForObjectId(5UL), stRes.Intent.Target);

        // 显式 target: "boss_target" 当 Boss 目标为自身时回退 Self。
        var selfFrame = MakeFrame(JobId.WhiteMage, new[] { bossOnSelf }, new[] { mtTank, stTank }, new[] { actionState }, currentTarget: BossId);
        var selfRes = AcrCommonCommands.ExecuteAllyMitigation(
            selfFrame, WhiteMageActions.Benison, WhiteMageJobFacts.HealRange, JobId.WhiteMage,
            preferTankAndSelfFallback: true, context: ContextWithTarget("boss_target"));
        Assert.Equal(ActionTarget.Self, selfRes.Intent.Target);
    }

    private static NamedCommandContext ContextWithTarget(string mode) =>
        new(1, default, arguments: new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
        {
            ["target"] = TimelineValue.FromUtf8String(mode),
        });

    private static PartyMemberSnapshot Member(byte slot, ulong objectId, JobId job, JobRole role, PartyPosition pos, uint hp) =>
        new(slot, objectId, job, 100, hp, 100, 10_000, 10_000, false)
        {
            Role = role,
            PositionYalms = new Vector3(slot, 0, 0),
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
            ResolvedPartyPosition = pos,
        };

    private static EntitySnapshot HostileEntity(ulong id, Vector3 pos, bool isBoss, ulong? targetId = null) =>
        new(id, (uint)id, CombatEntityCategory.Hostile, pos, 1f, 0f, false, false, null, null,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            CurrentHp: 1000, MaxHp: 1000, CurrentMp: null, MaxMp: null, CurrentTargetObjectId: targetId)
        {
            IsBoss = isBoss,
        };

    private static ActionStateSnapshot ReadyState(in ActionCatalogEntry entry) => new(
        entry.Key, Availability.Available, entry.CanonicalId, entry.CanonicalId, true, true,
        2_500, 0, 1, 1, 0, 0, 600, 0, 25, entry.TargetCompatibility,
        IsOffCooldown: true, IsResourceSufficient: true);

    private static CombatFrame MakeFrame(
        JobId job,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party,
        ActionStateSnapshot[] actions,
        ulong? currentTarget)
    {
        var enemies = new EnemyListEntry[entities.Length];
        for (var i = 0; i < entities.Length; i++)
            enemies[i] = new EnemyListEntry(entities[i].ObjectId, 100);

        return default(CombatFrame) with
        {
            Header = new CombatFrameHeader(1_000, 1, 1),
            Player = new PlayerSnapshot(PlayerId, job, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, IsDead: false, InCombat: true)
            {
                HitboxRadiusYalms = 0.5f,
            },
            Encounter = new EncounterSnapshot(true, 10_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
            CurrentTarget = new CurrentTargetSnapshot(currentTarget),
            Entities = entities,
            Party = party,
            ActionStates = actions,
            Events = new CombatEventBatch(1_000, 1_000, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>()),
            EnemyList = new EnemyListSnapshot(Availability.Available, enemies),
        };
    }
}
