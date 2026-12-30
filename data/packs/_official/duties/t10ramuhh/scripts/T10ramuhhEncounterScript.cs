using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T10ramuhh;

/// <summary>
/// Encounter script for The Striking Tree (Hard) (Ramuh Hard), duty 't10ramuhh' (Territory 374, CFC 77).
/// Verified against CN Lumina contiguous block (2274-2283, Status 66 Terror) and T374 planmap.lgb/bg.lgb.
/// Strictly excludes EX5 Ramuh (OID 0xBAE, 2284-2292, 2370) and unrelated adjacent rows (<=2273, >=2293).
/// </summary>
public sealed class T10ramuhhEncounterScript : EcsEncounterModule
{
    public const string Key = "t10ramuhh";
    public const uint MapTerritoryId = 374u;

    private const uint OidRamuhHard = 0xBABu;

    private const uint AidShockStrike = 2274u;
    private const uint AidThunderspark = 2275u;
    private const uint AidThunderstormShell = 2276u;
    private const uint AidThunderstormGround = 2277u;
    private const uint AidThunderstormPlayer = 2278u;
    private const uint AidJudgmentBolt = 2279u;
    private const uint AidChaoticStrike = 2280u;
    private const uint AidRollingThunder = 2281u;
    private const uint AidThunderstrike = 2282u;
    private const uint AidStaticCharge = 2283u;

    private const uint IconChaoticStrike = 1u;
    private const uint IconThunderstorm = 21u;
    private const uint SidTerror = 66u;

    // Real origin-centered arena inside T374 pushPlayerOut ring (r=26-27y) and MapRange 4722811 (r=30y).
    private static readonly ArenaBoundsSpec RamuhArena =
        ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.5f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T10ramuhhEncounterScript()
        : base(RamuhArena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(RamuhArena);
        b.Oid(OidRamuhHard, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Thunderstrike (Grey Arbiter line): ct=4, ER=48 (+2y hitbox = 50f), xAxis=4 (halfWidth=2f), castSec=3.0, omen=55.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidThunderstrike,
            HazardShape.Rect,
            50f,
            2f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 3.0f));

        // Thunderstorm ground: ct=2, ER=5, targetArea=true, castSec=4.0, omen=50.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidThunderstormGround,
            HazardShape.Circle,
            5f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 4.0f));

        // Thunderspark: ct=5, ER=3 (+4.2y hitbox = 7.2f), castSec=3.0, omen=1.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidThunderspark,
            HazardShape.Circle,
            7.2f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 3.0f));

        // Shock Strike: ct=2, ER=5, castSec=0, omen=0 (instant target-centered tankbuster circle).
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidShockStrike,
            HazardShape.Circle,
            5f,
            0f,
            activeOnlyDuringCast: false,
            enemyOids: [OidRamuhHard],
            originAtTarget: true));

        ActivatePersistentComponent(new SpreadFromIconComponent(
            this,
            IconThunderstorm,
            5f,
            durationSec: 4.1f,
            clearActionId: AidThunderstormPlayer));

        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionId = AidJudgmentBolt,
                    Severity = 3,
                    HintCode = "judgment_bolt"
                }
            ]));

        ActivatePersistentComponent(new ChaoticStrikeComponent(this));
        ActivatePersistentComponent(new RamuhHardOwnershipComponent(this));
    }

    private sealed class RamuhHardOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified non-hazard shell/tether casts in the 2274-2283 Hard block.
            sink.RegisterOwnedActionId(AidThunderstormShell);
            sink.RegisterOwnedActionId(AidRollingThunder);
            sink.RegisterOwnedActionId(AidStaticCharge);
        }
    }

    /// <summary>
    /// Owns Chaotic Strike (2280, Headmarker 1 -> Status 66 Terror) and softly guides a Thunderstorm-marked
    /// local player to clip the terrified ally to cleanse Terror. Uses targetEntityId (not actor) for authority.
    /// </summary>
    private sealed class ChaoticStrikeComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxStormTargets = 8;
        private const float SnapshotWindowSec = 0.35f;

        private ulong _terrorTargetId;
        private float _terrorExpireSec;
        private readonly ulong[] _stormTargets = new ulong[MaxStormTargets];
        private int _stormCount;
        private float _stormEndSec;

        public override void Reset()
        {
            _terrorTargetId = 0UL;
            _terrorExpireSec = 0f;
            Array.Clear(_stormTargets, 0, _stormTargets.Length);
            _stormCount = 0;
            _stormEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChaoticStrike);
            sink.RegisterOwnedHeadmarkerId(IconChaoticStrike);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedTarget = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (resolvedTarget == 0UL)
                return;

            if (iconId == IconChaoticStrike)
            {
                _terrorTargetId = resolvedTarget;
                _terrorExpireSec = nowSec + 6f;
            }
            else if (iconId == IconThunderstorm)
            {
                _stormEndSec = nowSec + 4.1f;
                for (var i = 0; i < _stormCount; i++)
                {
                    if (_stormTargets[i] == resolvedTarget)
                        return;
                }
                if (_stormCount < MaxStormTargets)
                    _stormTargets[_stormCount++] = resolvedTarget;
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
            if (cast.ActionId == AidThunderstormPlayer)
            {
                Array.Clear(_stormTargets, 0, _stormCount);
                _stormCount = 0;
            }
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
            if (_stormCount > 0 && world.NowSec > _stormEndSec + 0.5f)
            {
                Array.Clear(_stormTargets, 0, _stormCount);
                _stormCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfHasStorm = false;
            for (var i = 0; i < _stormCount; i++)
            {
                if (_stormTargets[i] == selfId)
                {
                    selfHasStorm = true;
                    break;
                }
            }
            if (!selfHasStorm || _terrorTargetId == 0UL || _terrorTargetId == selfId)
                return;
            if (!world.TryFindActor(_terrorTargetId, out var terrified) || terrified.IsDead)
                return;
            if (!world.HasStatus(_terrorTargetId, SidTerror))
                return;

            var startSec = MathF.Max(world.NowSec, _stormEndSec - SnapshotWindowSec);
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = terrified.PosXZ,
                RadiusYalms = 4.5f,
                TargetEntityId = _terrorTargetId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 2.0f,
                StartSec = startSec,
                EndSec = _stormEndSec,
                IsMandatory = false
            });
        }
    }
}
