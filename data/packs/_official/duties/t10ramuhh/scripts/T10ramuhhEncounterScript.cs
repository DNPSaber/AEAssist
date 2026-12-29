using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T10ramuhh;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 77 for duty 't10ramuhh' (Territory 374).
/// </summary>
public sealed class T10ramuhhEncounterScript : EcsEncounterModule
{
    public const string Key = "t10ramuhh";
    public const uint MapTerritoryId = 374u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T10ramuhhEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T10RamuhH/T10RamuhH.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.5f));
        b.Oid(0xBABu, 10, isBoss: true);
        b.SimpleAoe(2282u, HazardShape.Rect, 50f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2277u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2275u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 2279u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 21u, 5f, durationSec: 4.1f, clearActionId: 2278u));
        ActivatePersistentComponent(new CleaveComponent(this, 2274u, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, originAtTarget: true));
        ActivatePersistentComponent(new ChaoticStrikeComponent(this));
    }

    /// <summary>Owns Chaotic Strike (2280, Headmarker 1 -> Status 66 Terror) so AutoHazardSensor does not emit a 5y dodge circle.</summary>
    private sealed class ChaoticStrikeComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AidChaoticStrike = 2280u;
        private const uint AidThunderstorm = 2278u;
        private const uint IconChaoticStrike = 1u;
        private const uint IconThunderstorm = 21u;
        private const uint SidTerror = 66u;
        private const float SnapshotWindowSec = 0.35f;

        private ulong _terrorTargetId;
        private float _terrorExpireSec;
        private bool _selfHasThunderstorm;
        private float _selfThunderstormEndSec;

        public override void Reset()
        {
            _terrorTargetId = 0UL;
            _terrorExpireSec = 0f;
            _selfHasThunderstorm = false;
            _selfThunderstormEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChaoticStrike);
            sink.RegisterOwnedHeadmarkerId(IconChaoticStrike);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTarget = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (iconId == IconChaoticStrike && resolvedTarget != 0UL)
            {
                _terrorTargetId = resolvedTarget;
                _terrorExpireSec = nowSec + 6f;
            }
            else if (iconId == IconThunderstorm && actor.IsPlayer)
            {
                _selfHasThunderstorm = true;
                _selfThunderstormEndSec = nowSec + 4.1f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidTerror)
                return;
            _terrorTargetId = actor.EntityId;
            _terrorExpireSec = nowSec + MathF.Max(1f, status.RemainingSec > 0f ? status.RemainingSec : 40f);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidTerror && actor.EntityId == _terrorTargetId)
                _terrorTargetId = 0UL;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidThunderstorm)
                _selfHasThunderstorm = false;
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (actor.EntityId == _terrorTargetId)
                _terrorTargetId = 0UL;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_terrorTargetId != 0UL && world.NowSec > _terrorExpireSec)
                _terrorTargetId = 0UL;
            if (_selfHasThunderstorm && world.NowSec > _selfThunderstormEndSec + 0.5f)
                _selfHasThunderstorm = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_selfHasThunderstorm || _terrorTargetId == 0UL || _terrorTargetId == world.Player.EntityId)
                return;
            if (!world.TryFindActor(_terrorTargetId, out var terrified) || terrified.IsDead)
                return;
            if (!world.HasStatus(_terrorTargetId, SidTerror))
                return;

            // Soft preference to clip the Terrified ally with Thunderstorm (r=5) to cleanse Terror without contradicting ally spreads.
            var startSec = MathF.Max(world.NowSec, _selfThunderstormEndSec - SnapshotWindowSec);
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = terrified.PosXZ,
                RadiusYalms = 4.5f,
                TargetEntityId = _terrorTargetId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 2.0f,
                StartSec = startSec,
                EndSec = _selfThunderstormEndSec,
                IsMandatory = false
            });
        }
    }
}
