using System.Numerics;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Simulation;

/// <summary>
/// P1 空间回放保真度回归测试：验证 <see cref="SimulatedCombatWorld.UseTargetLog"/> 友好目标记录、
/// <see cref="SimulatedCombatWorld.SlidecastWindowOverrideMs"/> 滑步打断门控与非强制打断计数、
/// 黑魔纹状态动态切换与加速倍率，以及 <see cref="ActionDisplacementCatalog"/> 队友/魔纹位移目录。
/// </summary>
public sealed class SpatialReplayFidelityP1Tests
{
    private const ulong PlayerId = 0x1001UL;
    private const ulong BossId = 0x2001UL;
    private const ulong AllyId = 0x3002UL;

    [Fact]
    public void UseTargetLogRecordsExactResolvedTargetObjectIdForAetherialManipulation()
    {
        var world = CreateBlackMageWorld();
        var result = world.TryUseAction(
            BlackMageActions.AetherialManipulation.CanonicalId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(AllyId));

        Assert.True(result.Succeeded);
        Assert.NotEmpty(world.UseTargetLog);

        var entry = world.UseTargetLog[^1];
        Assert.Equal(BlackMageActions.AetherialManipulation.CanonicalId, entry.ActionId);
        Assert.Equal(AllyId, entry.TargetObjectId);
    }

    [Fact]
    public void SlidecastWindowOverrideControlsCastInterruptAndTracksUnforcedVsEmergencyCounts()
    {
        // Case 1: 470ms remaining (> 450ms override) -> movement cancels cast and increments unforced count.
        var unforcedWorld = CreateBlackMageWorld();
        unforcedWorld.SlidecastWindowOverrideMs = 450L;
        unforcedWorld.NextMoveInterruptIsEmergency = false;

        Assert.True(unforcedWorld.TryUseAction(
            BlackMageActions.Fire.CanonicalId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(BossId)).Succeeded);

        // Fire castMs = 2000ms -> advance 1530ms so 470ms remains.
        unforcedWorld.Advance(1530L);
        Assert.Equal(470L, unforcedWorld.CastRemainingMs);

        unforcedWorld.SetPlayer(unforcedWorld.Player with { IsMoving = true });
        Assert.Equal(1, unforcedWorld.MoveInterruptedCastCount);
        Assert.Equal(1, unforcedWorld.UnforcedMoveInterruptedCastCount);
        Assert.Equal(0u, unforcedWorld.CastingActionId);

        // Case 2: 430ms remaining (<= 450ms override) -> movement preserves cast.
        var slidecastWorld = CreateBlackMageWorld();
        slidecastWorld.SlidecastWindowOverrideMs = 450L;

        Assert.True(slidecastWorld.TryUseAction(
            BlackMageActions.Fire.CanonicalId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(BossId)).Succeeded);

        slidecastWorld.Advance(1570L);
        Assert.Equal(430L, slidecastWorld.CastRemainingMs);

        slidecastWorld.SetPlayer(slidecastWorld.Player with { IsMoving = true });
        Assert.Equal(0, slidecastWorld.MoveInterruptedCastCount);
        Assert.Equal(0, slidecastWorld.UnforcedMoveInterruptedCastCount);
        Assert.NotEqual(0u, slidecastWorld.CastingActionId);

        // Case 3: Emergency interrupt consumes flag and does NOT increment unforced count.
        var emergencyWorld = CreateBlackMageWorld();
        emergencyWorld.SlidecastWindowOverrideMs = 450L;
        emergencyWorld.NextMoveInterruptIsEmergency = true;

        Assert.True(emergencyWorld.TryUseAction(
            BlackMageActions.Fire.CanonicalId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(BossId)).Succeeded);

        emergencyWorld.Advance(1530L);
        emergencyWorld.SetPlayer(emergencyWorld.Player with { IsMoving = true });

        Assert.Equal(1, emergencyWorld.MoveInterruptedCastCount);
        Assert.Equal(0, emergencyWorld.UnforcedMoveInterruptedCastCount);
        Assert.False(emergencyWorld.NextMoveInterruptIsEmergency);
    }

    [Fact]
    public void ApplyAndRemoveCircleOfPowerTogglesHasteWithoutClearingLeyLinesStatus()
    {
        var world = CreateBlackMageWorld();
        world.ApplyPlayerStatus(BlackMageJobFacts.LeyLinesStatus, 20_000L);
        world.ApplyPlayerStatus(BlackMageJobFacts.CircleOfPowerStatus, 20_000L);
        Assert.True(world.HasPlayerStatus(BlackMageJobFacts.LeyLinesStatus));
        Assert.True(world.HasPlayerStatus(BlackMageJobFacts.CircleOfPowerStatus));

        // With Circle of Power (738u) active, Fire cast time & GCD are hasted to 0.85x.
        Assert.True(world.TryUseAction(
            BlackMageActions.Fire.CanonicalId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(BossId)).Succeeded);
        var hastedGcdMs = world.GetRemainingGCDMs();
        var hastedCastMs = world.CastRemainingMs;
        Assert.InRange(hastedGcdMs, 2050f, 2180f);
        Assert.InRange(hastedCastMs ?? 0L, 1650L, 1750L);

        // Remove only Circle of Power (738u); Ley Lines (737u) must stay active.
        world.RemovePlayerStatus(BlackMageJobFacts.CircleOfPowerStatus);
        Assert.True(world.HasPlayerStatus(BlackMageJobFacts.LeyLinesStatus));
        Assert.False(world.HasPlayerStatus(BlackMageJobFacts.CircleOfPowerStatus));

        // Finish cast and wait past GCD, then cast Fire again at 1.0x speed.
        world.Advance(3000L);
        Assert.True(world.TryUseAction(
            BlackMageActions.Fire.CanonicalId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(BossId)).Succeeded);
        var normalGcdMs = world.GetRemainingGCDMs();
        var normalCastMs = world.CastRemainingMs;
        Assert.InRange(normalGcdMs, 2450f, 2550f);
        Assert.InRange(normalCastMs ?? 0L, 1950L, 2050L);
        Assert.InRange(hastedGcdMs / normalGcdMs, 0.82f, 0.88f);
    }

    [Fact]
    public void ActionDisplacementCatalogSupportsAllyAndLeyLinesDisplacements()
    {
        Assert.True(ActionDisplacementCatalog.TryGet(155u, out var am));
        Assert.Equal(DisplacementKind.GapCloseToAlly, am.Kind);
        var amDest = ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(
            in am,
            playerXZ: Vector2.Zero,
            allyXZ: new Vector2(10f, 0f),
            leyLinesCenterXZ: null);
        Assert.InRange(amDest.X, 9.60f, 9.70f);
        Assert.Equal(0f, amDest.Y);

        Assert.True(ActionDisplacementCatalog.TryGet(7419u, out var btl));
        Assert.Equal(DisplacementKind.TeleportToLeyLines, btl.Kind);
        var btlDest = ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(
            in btl,
            playerXZ: new Vector2(10f, 0f),
            allyXZ: null,
            leyLinesCenterXZ: new Vector2(2f, 3f));
        Assert.Equal(new Vector2(2f, 3f), btlDest);

        Assert.True(ActionDisplacementCatalog.TryGet(36988u, out var retrace));
        Assert.Equal(DisplacementKind.RelocateLeyLines, retrace.Kind);
        var retraceDest = ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(
            in retrace,
            playerXZ: new Vector2(5f, -4f),
            allyXZ: null,
            leyLinesCenterXZ: Vector2.Zero);
        Assert.Equal(new Vector2(5f, -4f), retraceDest);
    }

    private static SimulatedCombatWorld CreateBlackMageWorld()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(new SimulatedPlayer(
            ObjectId: PlayerId,
            Name: "SimBLM",
            Job: JobId.BlackMage,
            Level: BlackMageJobFacts.MaxLevel,
            PositionYalms: Vector3.Zero,
            FacingRadians: 0f,
            CurrentHp: 50_000u,
            MaxHp: 50_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsDead: false)
        {
            Role = JobRole.MagicDps
        });
        world.SetEntities(
        [
            new SimEntity(
                new EntitySnapshot(
                    ObjectId: BossId,
                    DataId: 100u,
                    Category: CombatEntityCategory.Hostile,
                    PositionYalms: new Vector3(0f, 0f, 5f),
                    HitboxRadiusYalms: 2.0f,
                    FacingRadians: 0f,
                    IsMoving: null,
                    IsCasting: false,
                    CastActionId: null,
                    CastRemainingMs: null,
                    IsTargetable: true,
                    IsHostile: true,
                    IsDead: false,
                    InCombat: true,
                    CurrentHp: 1_000_000u,
                    MaxHp: 1_000_000u,
                    CurrentMp: 0u,
                    MaxMp: 0u,
                    CurrentTargetObjectId: PlayerId),
                "Boss"),
            new SimEntity(
                new EntitySnapshot(
                    ObjectId: AllyId,
                    DataId: 0u,
                    Category: CombatEntityCategory.PartyMember,
                    PositionYalms: new Vector3(12f, 0f, 0f),
                    HitboxRadiusYalms: 0.5f,
                    FacingRadians: 0f,
                    IsMoving: null,
                    IsCasting: false,
                    CastActionId: null,
                    CastRemainingMs: null,
                    IsTargetable: true,
                    IsHostile: false,
                    IsDead: false,
                    InCombat: true,
                    CurrentHp: 50_000u,
                    MaxHp: 50_000u,
                    CurrentMp: 10_000u,
                    MaxMp: 10_000u,
                    CurrentTargetObjectId: BossId),
                "Ally")
        ]);
        world.SetCurrentTarget(BossId);
        world.DeclareRange(BlackMageActionTable.ForLevel(BlackMageJobFacts.MaxLevel));
        return world;
    }
}
