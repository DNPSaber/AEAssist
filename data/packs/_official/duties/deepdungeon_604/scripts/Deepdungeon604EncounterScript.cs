using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon604;

/// <summary>
/// Generated from BossModReborn CFC 215 for duty 'deepdungeon_604' (Territory 604).
/// </summary>
public sealed class Deepdungeon604EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_604";
    public const uint MapTerritoryId = 604u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -300f),
        24.256f,
        0f,
        [ArenaCutout.Rect(new Vector2(-300f, -325.134f), 20f, 1.55f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon604EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD170Yulunggu.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7161u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CleaveComponent(this, 7160u, HazardShape.Cone, 15.75f, 0.7853982f, activeOnlyDuringCast: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2005400u, dropActionId: 7158u, dropDurationSec: 3.0f, despawnEventState: 7));
        ActivatePersistentComponent(new DousePuddleComponent(this));
    }

    private sealed class DousePuddleComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint VoidzoneDataId = 2005400u;
        private const byte DespawnState = 7;
        private const float PuddleRadius = 8f;
        private const float TankDist = 2f;

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.HasPrimaryBoss || world.PrimaryBoss.TargetId != world.Player.EntityId)
                return;

            var boss = world.PrimaryBoss;
            var hitbox = boss.HitboxRadius;
            var effPuddleSize = PuddleRadius + hitbox;
            var bossInPuddle = false;

            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId != VoidzoneDataId || actor.EventState == DespawnState)
                    continue;
                if (Vector2.DistanceSquared(boss.PosXZ, actor.PosXZ) <= effPuddleSize * effPuddleSize)
                {
                    bossInPuddle = true;
                    break;
                }
            }

            if (!bossInPuddle)
                return;

            var effRadius = effPuddleSize + hitbox + TankDist + 1f;
            var targetMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId != VoidzoneDataId || actor.EventState == DespawnState)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    actor.PosXZ, effRadius, world.NowSec, world.NowSec + 1f,
                    certainty: HazardCertainty.DeterministicStatic, id: 7158100u ^ unchecked((uint)i),
                    dangerWeight: 0.8f, targetPartyMask: targetMask));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StayOutside,
                    TargetXZ = actor.PosXZ,
                    RadiusYalms = effRadius,
                    TargetPartyMask = targetMask,
                    Weight = 0.8f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 1f
                });
            }
        }
    }
}
