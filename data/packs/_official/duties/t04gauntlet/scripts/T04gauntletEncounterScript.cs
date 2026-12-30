using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04gauntlet;

/// <summary>
/// Encounter script for The Binding Coil of Bahamut - Turn 4 (t04gauntlet, Territory 244 / CFC 96).
/// Verified against local Lumina Action tables (1231, 1233, 1236-1238, 1258), bg.lgb/planmap.lgb
/// (s1b4_b1_disk centered at origin, bumper posts at +/-26.35y), and BMR CFC 96.
/// Strictly excludes T1/T2 (1220-1227) and T5 (1240-1256) Coil action IDs.
/// </summary>
public sealed class T04gauntletEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t04gauntlet";
    public const uint MapTerritoryId = 244u;

    private const uint OidDreadnaught = 0x7E4u;
    private static readonly uint[] DreadnaughtOids = [OidDreadnaught];
    private static readonly uint[] PriorityAddOids = [0x8EAu, 0x7E0u, 0x7E1u, 0x7E2u, 0x7E3u];

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T04gauntletEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 25f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Rotoswipe (1238u) scoped to Dreadnought OID (0x7E4u) so other waves do not emit fake 11y cones.
        ActivatePersistentComponent(new CleaveComponent(
            this, 1238u, HazardShape.Cone, 11f, 1.047f, activeOnlyDuringCast: false, enemyOids: DreadnaughtOids, originAtTarget: false));
        // Spinning swipe (1231u/1233u): explicit Lumina castSec=0.5s (fixes default 4.0s = 8x inflation).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, 1231u, HazardShape.Circle, 5.4f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 0.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, 1233u, HazardShape.Circle, 5.4f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 0.5f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, DreadnaughtOids, priority: 20, reasonCode: "focus_dreadnaught"));
        ActivatePersistentComponent(new AddsPriorityComponent(this, PriorityAddOids, priority: 10, reasonCode: "focus_add"));
        ActivatePersistentComponent(new GravityThrustPoxComponent(this));
        ActivatePersistentComponent(new GauntletWaveTrackerComponent(this));
    }

    // Emits forward 50x50 rect warning for SpinnerRook GravityThrust/Pox targeting the local player (move behind rook).
    private sealed class GravityThrustPoxComponent : EncounterComponent
    {
        private const uint RookDataId = 0x7E3u;
        private const uint GravityThrustActionId = 1236u;
        private const uint PoxActionId = 1237u;

        public GravityThrustPoxComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(GravityThrustActionId);
            sink.RegisterOwnedActionId(PoxActionId);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            if (selfId == 0UL)
                return;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.IsDead || actor.DataId != RookDataId || !actor.IsCasting)
                    continue;
                if (actor.CastTargetId != selfId)
                    continue;
                if (actor.CastActionId != GravityThrustActionId && actor.CastActionId != PoxActionId)
                    continue;

                var endSec = world.NowSec + MathF.Max(0.2f, actor.CastRemainingSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    actor.PosXZ,
                    actor.CastRotationRad,
                    50f,
                    50f,
                    world.NowSec,
                    endSec,
                    certainty: HazardCertainty.DeterministicStatic,
                    ownerEntityId: actor.EntityId,
                    id: actor.CastActionId ^ (uint)(actor.EntityId & 0xFFFFu),
                    dangerWeight: 4f,
                    targetPartyMask: world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8, actionId: actor.CastActionId));
            }
        }
    }

    // Tracks T04Gauntlet wave progression (waves 1-6), EmergencyOverride soft enrage, and terminal completion.
    private sealed class GauntletWaveTrackerComponent : EncounterComponent
    {
        private const uint BugDataId = 0x7E0u;
        private const uint SoldierDataId = 0x7E1u;
        private const uint KnightDataId = 0x7E2u;
        private const uint RookDataId = 0x7E3u;
        private const uint DreadnaughtDataId = 0x7E4u;
        private const uint TerminalStartDataId = 0x1E86F9u;
        private const uint TerminalEndDataId = 0x1E86FAu;
        private const uint EmergencyOverrideActionId = 1258u;

        private int _waveIndex;
        private bool _enrageActive;
        private float _enrageAtSec;

        public GauntletWaveTrackerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _waveIndex = 0;
            _enrageActive = false;
            _enrageAtSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(EmergencyOverrideActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == EmergencyOverrideActionId)
            {
                _enrageActive = true;
                _enrageAtSec = nowSec + 5f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var hasSoldier = false;
            var hasKnight = false;
            var hasDread = false;
            var hasRook = false;
            var hasBug = false;
            var terminalReady = false;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == TerminalStartDataId || a.DataId == TerminalEndDataId)
                {
                    if (a.IsTargetable)
                        terminalReady = true;
                    continue;
                }
                if (a.IsDead || !a.IsTargetable)
                    continue;

                switch (a.DataId)
                {
                    case SoldierDataId: hasSoldier = true; break;
                    case KnightDataId: hasKnight = true; break;
                    case DreadnaughtDataId: hasDread = true; break;
                    case RookDataId: hasRook = true; break;
                    case BugDataId: hasBug = true; break;
                }
            }

            if (terminalReady && _waveIndex >= 1)
                _waveIndex = 6;
            else if (_waveIndex == 0 && (hasSoldier || hasKnight))
                _waveIndex = 1;
            else if (_waveIndex == 1 && hasDread)
                _waveIndex = 2;
            else if (_waveIndex == 2 && hasRook)
                _waveIndex = 3;
            else if (_waveIndex == 3 && hasDread && hasSoldier && hasKnight)
                _waveIndex = 4;
            else if (_waveIndex == 4 && hasDread && hasSoldier && hasKnight && hasBug)
                _waveIndex = 5;

            if (_enrageActive && world.NowSec > _enrageAtSec + 1f)
                _enrageAtSec = world.NowSec + 5f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_enrageActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = EmergencyOverrideActionId,
                    TriggerAtSec = _enrageAtSec,
                    Severity = 5,
                    HintCode = "soft_enrage_override"
                });
            }
        }
    }
}
