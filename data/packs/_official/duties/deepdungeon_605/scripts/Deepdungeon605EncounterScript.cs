using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon605;

/// <summary>
/// Generated from BossModReborn CFC 216 for duty 'deepdungeon_605' (Territory 605).
/// </summary>
public sealed class Deepdungeon605EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_605";
    public const uint MapTerritoryId = 605u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -300f),
        24.256f,
        0f,
        [ArenaCutout.Rect(new Vector2(-300f, -325.134f), 20f, 1.55f)]);

    private const uint BeheMaxHp = 373545u;
    private const uint Breakpoint1 = BeheMaxHp * 30u / 100u;
    private const uint Breakpoint2 = BeheMaxHp * 21u / 100u;
    private const uint Breakpoint3 = BeheMaxHp * 16u / 100u;
    private const uint Breakpoint4 = BeheMaxHp * 15u / 100u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon605EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD180Dendainsonne.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7165u, HazardShape.Cone, 51.6f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 6384u, dropActionId: 0u));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7163u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7162u, HazardShape.Cone, 16.6f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7166u, StatusId = 0u, Severity = 5, HintCode = "ecliptic_meteor" },
        ]));
        ActivatePersistentComponent(new DendainsonneHintsComponent(this));
    }

    private sealed class DendainsonneHintsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint ThunderboltActionId = 7162u;
        private const uint CharybdisActionId = 7163u;
        private const uint TrounceActionId = 7165u;
        private const uint EclipticMeteorActionId = 7166u;

        private int _phase;
        private int _numCast;
        private bool _enrage;

        public override void Reset()
        {
            _phase = 0;
            _numCast = 0;
            _enrage = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == EclipticMeteorActionId)
            {
                _numCast = 11;
                _enrage = true;
            }
            else if (cast.ActionId is CharybdisActionId or TrounceActionId or ThunderboltActionId)
            {
                _numCast++;
                if (_numCast >= 10)
                    _numCast = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!world.HasPrimaryBoss)
                return;

            var hp = world.PrimaryBoss.CurrentHp;
            if (hp == 0u || world.PrimaryBoss.IsDead)
                return;

            // Track the same HP breakpoints as BMR's DD180DendainsonneStates.
            if (hp <= Breakpoint4)
            {
                _phase = 4;
                _enrage = true;
            }
            else if (hp <= Breakpoint3)
            {
                _phase = 3;
            }
            else if (hp <= Breakpoint2)
            {
                _phase = 2;
            }
            else if (hp <= Breakpoint1)
            {
                _phase = 1;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.HasPrimaryBoss)
                return;

            var label = _enrage
                ? "Ecliptic Meteor Enrage"
                : _numCast switch
                {
                    0 => "TB->Chx2->TB->Trounce(S)",
                    1 => "Chx2->TB->Trounce(S)",
                    2 => "Ch->TB->Trounce(S)",
                    3 => "TB->Trounce(S)",
                    4 => "Trounce(S) Wall",
                    5 => "Chx2->TB->Ch->Trounce(N)",
                    6 => "Ch->TB->Ch->Trounce(N)",
                    7 => "TB->Ch->Trounce(N)",
                    8 => "Ch->Trounce(N)",
                    9 => "Trounce(N) Wall",
                    _ => "Dendainsonne"
                };

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = 7166001u,
                Kind = RadarMarkerKind.TextHint,
                PosXZ = world.PrimaryBoss.PosXZ,
                Label = label,
                ExpiresAtSec = world.NowSec + 1f
            });

            if (_enrage && _phase >= 4)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.HealCheck,
                    SourceEntityId = world.PrimaryBoss.EntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = EclipticMeteorActionId,
                    TriggerAtSec = world.NowSec + 6f,
                    Severity = 5,
                    HintCode = "ecliptic_meteor_phase"
                });
            }
        }
    }
}
