using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon595;

/// <summary>
/// Generated from BossModReborn CFC 206 for duty 'deepdungeon_595' (Territory 595).
/// </summary>
public sealed class Deepdungeon595EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_595";
    public const uint MapTerritoryId = 595u;

    private static readonly Vector2 ArenaCenter = new(-300f, -220f);
    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        ArenaCenter,
        24.94f,
        0f,
        [ArenaCutout.Rect(new Vector2(-300f, -245.68f), 20f, 1.55f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon595EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD80Gudanna.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7098u, HazardShape.Cone, 51.6f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 6384u, dropActionId: 0u));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7096u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7095u, HazardShape.Cone, 16.6f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7099u, StatusId = 0u, Severity = 5, HintCode = "ecliptic_meteor" },
        ]));
        ActivatePersistentComponent(new EncounterHintsComponent(this));
    }

    private sealed class EncounterHintsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _disabled;
        private int _numCast;

        public override void Reset()
        {
            _disabled = false;
            _numCast = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_disabled)
                return;

            if (cast.ActionId == 7099u)
            {
                _disabled = true;
            }
            else if (cast.ActionId is 7096u or 7098u or 7095u)
            {
                _numCast++;
                if (_numCast >= 8)
                    _numCast = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_disabled)
                return;

            switch (_numCast)
            {
                case 0 or 2 or 5:
                    if (world.HasPrimaryBoss)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = world.PrimaryBoss.PosXZ,
                            RadiusYalms = 6f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 0.5f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 1f
                        });
                    }
                    break;
                case 1 or 4 or 6:
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StayOutside,
                        TargetXZ = ArenaCenter,
                        RadiusYalms = 22f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 0.5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f
                    });
                    break;
                case 3:
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ArenaCenter + new Vector2(21f, 0f),
                        RadiusYalms = 3f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 0.5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f
                    });
                    break;
                case 7:
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ArenaCenter + new Vector2(-21f, 0f),
                        RadiusYalms = 3f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 0.5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f
                    });
                    break;
            }
        }
    }
}
