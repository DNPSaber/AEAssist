using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon594;

/// <summary>
/// Generated from BossModReborn CFC 205 for duty 'deepdungeon_594' (Territory 594).
/// </summary>
public sealed class Deepdungeon594EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_594";
    public const uint MapTerritoryId = 594u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -220f),
        24.94f,
        0f,
        [ArenaCutout.Rect(new Vector2(-300f, -245.68f), 20f, 1.55f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon594EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD70Yaquaru.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7094u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2005400u, dropActionId: 7091u, dropDurationSec: 3.0f, despawnEventState: 7));
        ActivatePersistentComponent(new DousePuddleComponent(this));
        ActivatePersistentComponent(new FangsEndComponent(this));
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
                    certainty: HazardCertainty.DeterministicStatic, id: 7091100u ^ unchecked((uint)i),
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

    private sealed class FangsEndComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint HeavyStatusId = 14u;
        private PartyBitMask _heavy;

        public override void Reset() => _heavy = PartyBitMask.Empty;

        public override void Update(in EncounterWorldView world)
        {
            var limit = Math.Min(4, world.Party.Length);
            for (var i = 0; i < limit; i++)
            {
                ref readonly var member = ref world.Party[i];
                if (member.EntityId == 0UL || member.IsDead)
                {
                    _heavy = _heavy.Without(member.PartySlot >= 0 ? member.PartySlot : i);
                    continue;
                }

                var slot = member.PartySlot >= 0 ? member.PartySlot : i;
                if (world.TryGetStatus(member.EntityId, HeavyStatusId, out var status))
                {
                    if (status.RemainingSec > 8f)
                        _heavy = _heavy.With(slot);
                }
                else
                {
                    _heavy = _heavy.Without(slot);
                }
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == HeavyStatusId && actor.PartySlot >= 0)
                _heavy = _heavy.Without(actor.PartySlot);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_heavy.IsEmpty)
                return;

            for (var slot = 0; slot < 8; slot++)
            {
                if (!_heavy.Has(slot))
                    continue;
                var targetId = world.TryGetPartyMember(slot, out var member) ? member.EntityId : 0UL;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Cleanse,
                    TargetEntityId = targetId,
                    TargetPartyMask = PartyBitMask.FromSlot(slot),
                    ActionOrStatusId = HeavyStatusId,
                    TriggerAtSec = world.NowSec + 1f,
                    Severity = 3,
                    HintCode = "cleanse_heavy"
                });
            }
        }
    }
}
