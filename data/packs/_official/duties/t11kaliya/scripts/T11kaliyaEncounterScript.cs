using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T11kaliya;

/// <summary>
/// Encounter script for The Final Coil of Bahamut - Turn 2 (t11kaliya, Territory 194 / CFC 108).
/// Verified against Cactbot t11.{ts,txt}, local CN Lumina Action/Status tables (2923-2950;
/// statuses 577, 580, 581, 587), and T194 terrain/planmap.lgb (env (-0.17, -0.62, -0.30),
/// LVD_gimmick_Boss hw=23.45/hl=21.57, LVD_Boss_01 cylinder r=15).
/// Strictly isolated from T1-T5, T6-T9, and T12-T13 (2951+).
/// </summary>
public sealed class T11kaliyaEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t11kaliya";
    public const uint MapTerritoryId = 194u;

    private static readonly Vector2 ArenaCenterXZ = new(0f, 0f);
    private const float ArenaRadiusYalms = 22f;

    private const uint AidResonance = 2923u;               // 0xB6B (0s instant cone)
    private const uint AidNerveGasFront = 2924u;           // 0xB6C (3.0s CT=3 er=30 fan120)
    private const uint AidNerveGasSideA = 2925u;           // 0xB6D (3.0s CT=3 er=30 fan180)
    private const uint AidNerveGasSideB = 2926u;           // 0xB6E (3.0s CT=3 er=30 fan180)
    private const uint AidBarofieldCast = 2927u;           // 0xB6F (3.0s cast)
    private const uint AidBarofieldResolve = 2928u;        // 0xB70 (0s resolve)
    private const uint AidMainHead = 2929u;                // 0xB71 (0s TB resolve)
    private const uint AidSecondaryHeadCast = 2930u;       // 0xB72 (3.0s TB)
    private const uint AidSecondaryHeadStun = 2931u;       // 0xB73 (0s stun)
    private const uint AidSeedRiver = 2934u;               // 0xB76 (0s stack)
    private const uint AidSeedSea = 2935u;                 // 0xB77 (0s spread)
    private const uint AidEmergencyMode = 2936u;           // 0xB78 (5.0s phase transition)
    private const uint AidNerveCloud = 2937u;              // 0xB79 (4.0s raidwide)
    private const uint AidNerveCloudEnrage = 2938u;        // 0xB7A (8.0s enrage)
    private const uint AidNanosporeJet = 2939u;            // 0xB7B (4.0s cast)
    private const uint AidNanosporeCollapse = 2940u;       // 0xB7C (0s resolve)
    private const uint AidAutoCannon = 2941u;              // 0xB7D (3.0s CT=4 er=40 xa=5)
    private const uint AidVaporize = 2942u;                // 0xB7E (3.0s CT=5 er=6)
    private const uint AidVacuumWave = 2943u;              // 0xB7F (0s raidwide)
    private const uint AidAssimilate = 2945u;              // 0xB81 (0s add mechanic)
    private const uint AidObject199 = 2946u;               // 0xB82 (4.0s raidwide)
    private const uint AidRepellingCannons = 2947u;        // 0xB83 (0s er=8)
    private const uint AidGravityField = 2948u;            // 0xB84 (0s ta=true er=4)
    private const uint AidForkedLightningApply = 2949u;    // 0xB85 (0s apply)
    private const uint AidForkedLightningHit = 2950u;      // 0xB86 (0s er=5 spread hit)

    private const uint TetherAlphaRed = 28u;               // 0x001C
    private const uint TetherBetaBlue = 29u;               // 0x001D
    private const uint SidForkedLightning = 587u;          // 0x24B

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T11kaliyaEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Nerve Gas cones (3.0s, 30y; front 120-deg and side 180-deg around Kaliya).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidNerveGasFront, HazardShape.Cone, 30f, MathF.PI / 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidNerveGasSideA, HazardShape.Cone, 30f, MathF.PI * 0.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidNerveGasSideB, HazardShape.Cone, 30f, MathF.PI * 0.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));

        // Add-phase telegraphed AoEs (Auto-cannon 3.0s 40x5 line; Vaporize 3.0s 6y circle).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidAutoCannon, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidVaporize, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));

        // Forked Lightning (587u -> 2950u 5y spread circle) and Nanospore pair tethers (28u/29u).
        ActivatePersistentComponent(new ForkedLightningComponent(this));
        ActivatePersistentComponent(new NanosporeTetherComponent(this));

        // Combat hints for tankbuster, raidwides, phase transitions, and enrage.
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidSecondaryHeadCast, StatusId = 0u, Severity = 4, HintCode = "secondary_head_tb" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidBarofieldCast, StatusId = 0u, ResolveActionId = AidBarofieldResolve, Severity = 3, HintCode = "barofield" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidEmergencyMode, StatusId = 0u, Severity = 3, HintCode = "emergency_mode" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidNerveCloud, StatusId = 0u, Severity = 4, HintCode = "nerve_cloud" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidNerveCloudEnrage, StatusId = 0u, Severity = 5, HintCode = "enrage_nerve_cloud" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidObject199, StatusId = 0u, Severity = 3, HintCode = "object_199" },
        ]));

        // Explicit ownership for instant T11 Normal actions without cast bars.
        ActivatePersistentComponent(new T11OwnershipComponent(this));
    }

    /// <summary>Tracks Forked Lightning (587u) debuffs and emits 5y ally-owned spread hazards before 2950u.</summary>
    private sealed class ForkedLightningComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxCarriers = 8;
        private const float DefaultDurationSec = 5.0f;
        private const float RadiusYalms = 5.0f;

        private struct Entry
        {
            public ulong EntityId;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxCarriers];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidForkedLightningApply);
            sink.RegisterOwnedActionId(AidForkedLightningHit);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidForkedLightning || actor.EntityId == 0UL)
                return;

            var endSec = nowSec + (status.RemainingSec > 0.5f ? status.RemainingSec : DefaultDurationSec);
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].EntityId == actor.EntityId)
                {
                    _entries[i].EndSec = endSec;
                    return;
                }
            }
            if (_count < MaxCarriers)
                _entries[_count++] = new Entry { EntityId = actor.EntityId, EndSec = endSec };
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidForkedLightning)
                RemoveByEntity(actor.EntityId);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);
        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var entry = ref _entries[i];
                if (entry.EntityId == selfId)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = selfId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                        ActionOrStatusId = AidForkedLightningHit,
                        TriggerAtSec = entry.EndSec,
                        Severity = 3,
                        HintCode = "forked_lightning_self"
                    });
                    continue;
                }

                if (!world.TryFindActor(entry.EntityId, out var carrier) || carrier.IsDead)
                    continue;

                var startSec = MathF.Max(world.NowSec, entry.EndSec - 1.5f);
                var endSec = MathF.Max(entry.EndSec, world.NowSec + 0.1f);
                sink.SubmitHazard(HazardSpec.Circle(
                    carrier.PosXZ,
                    RadiusYalms,
                    startSec,
                    endSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: carrier.EntityId,
                    id: AidForkedLightningHit ^ (uint)(i + 1),
                    dangerWeight: 2f,
                    actionId: AidForkedLightningHit));
            }
        }

        private void RemoveByEntity(ulong entityId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].EntityId == entityId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    /// <summary>Tracks red/blue Nanospore pair tethers (28u/29u) and guides linked allies to stay close together.</summary>
    private sealed class NanosporeTetherComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float DefaultDurationSec = 10.0f;
        private const float StackRadiusYalms = 6.0f;

        private ulong _redA;
        private ulong _redB;
        private float _redEndSec;
        private ulong _blueA;
        private ulong _blueB;
        private float _blueEndSec;

        public override void Reset()
        {
            _redA = 0UL;
            _redB = 0UL;
            _redEndSec = 0f;
            _blueA = 0UL;
            _blueB = 0UL;
            _blueEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherAlphaRed);
            sink.RegisterOwnedTetherId(TetherBetaBlue);
            sink.RegisterOwnedActionId(AidNanosporeJet);
            sink.RegisterOwnedActionId(AidNanosporeCollapse);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.EntityId == 0UL)
                return;

            var endSec = nowSec + DefaultDurationSec;
            if (tether.TetherId == TetherAlphaRed)
            {
                AssignPair(ref _redA, ref _redB, ref _redEndSec, source.EntityId, endSec);
            }
            else if (tether.TetherId == TetherBetaBlue)
            {
                AssignPair(ref _blueA, ref _blueB, ref _blueEndSec, source.EntityId, endSec);
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == 0u || tether.TetherId == TetherAlphaRed)
            {
                if (source.EntityId == _redA || source.EntityId == _redB)
                {
                    _redA = 0UL;
                    _redB = 0UL;
                    _redEndSec = 0f;
                }
            }
            if (tether.TetherId == 0u || tether.TetherId == TetherBetaBlue)
            {
                if (source.EntityId == _blueA || source.EntityId == _blueB)
                {
                    _blueA = 0UL;
                    _blueB = 0UL;
                    _blueEndSec = 0f;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidNanosporeJet or AidNanosporeCollapse)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_redA != 0UL && world.NowSec > _redEndSec + 0.5f)
            {
                _redA = 0UL;
                _redB = 0UL;
                _redEndSec = 0f;
            }
            if (_blueA != 0UL && world.NowSec > _blueEndSec + 0.5f)
            {
                _blueA = 0UL;
                _blueB = 0UL;
                _blueEndSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            if (selfId == 0UL)
                return;

            TryEmitPartnerGoal(in world, sink, selfId, _redA, _redB, _redEndSec);
            TryEmitPartnerGoal(in world, sink, selfId, _blueA, _blueB, _blueEndSec);
        }

        private static void AssignPair(ref ulong slotA, ref ulong slotB, ref float endSec, ulong entityId, float newEndSec)
        {
            if (slotA == entityId || slotB == entityId)
            {
                endSec = newEndSec;
                return;
            }
            if (slotA == 0UL)
            {
                slotA = entityId;
                endSec = newEndSec;
            }
            else if (slotB == 0UL)
            {
                slotB = entityId;
                endSec = newEndSec;
            }
        }

        private static void TryEmitPartnerGoal(
            in EncounterWorldView world,
            IMechanicSink sink,
            ulong selfId,
            ulong a,
            ulong b,
            float endSec)
        {
            if (a == 0UL || b == 0UL)
                return;

            var partnerId = selfId == a ? b : selfId == b ? a : 0UL;
            if (partnerId == 0UL)
                return;
            if (!world.TryFindActor(partnerId, out var partner) || partner.IsDead)
                return;

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = partner.PosXZ,
                RadiusYalms = StackRadiusYalms,
                TargetEntityId = partnerId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 6f,
                StartSec = world.NowSec,
                EndSec = MathF.Max(endSec, world.NowSec + 0.1f),
                IsMandatory = true
            });
        }
    }

    /// <summary>Registers instant T11 Normal action IDs that have no active cast bar.</summary>
    private sealed class T11OwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        private static readonly uint[] OwnedInstantActions =
        [
            AidResonance,
            AidBarofieldResolve,
            AidMainHead,
            AidSecondaryHeadStun,
            AidSeedRiver,
            AidSeedSea,
            AidVacuumWave,
            AidAssimilate,
            AidRepellingCannons,
            AidGravityField
        ];

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedInstantActions.Length; i++)
                sink.RegisterOwnedActionId(OwnedInstantActions[i]);
        }
    }
}
