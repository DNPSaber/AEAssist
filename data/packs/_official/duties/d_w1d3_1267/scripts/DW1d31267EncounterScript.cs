using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DW1d31267;

/// <summary>
/// Full BMR-parity encounter script for duty 'd_w1d3_1267' (CFC 9, Territory 1267).
/// </summary>
public sealed class DW1d31267EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_w1d3_1267";
    public const uint MapTerritoryId = 1267u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DW1d31267EncounterScript()
    {
        RegisterBoss(new D082TempleGuardianModule(), [0x477Cu]);
        RegisterBoss(new D083AdjudicatorModule(), [0x477Eu]);
        RegisterBoss(new D081TeratotaurModule(), [0x477Au]);
    }

    private sealed class D082TempleGuardianModule : EncounterModule
    {
        public D082TempleGuardianModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(54f, -9f), 25f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D08Qarn/D082TempleGuardian.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x477Du], priority: 1, reasonCode: "soulstone"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42236u, HazardShape.Rect, 16.2f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42234u, HazardShape.Cone, 14.2f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42235u, HazardShape.Cone, 14.2f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42238u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D083AdjudicatorModule : EncounterModule
    {
        public D083AdjudicatorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(236f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D08Qarn/D083Adjudicator.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x477Fu, 0x4780u], priority: 1, reasonCode: "mythril_verge"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42244u, HazardShape.Rect, 60.6f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42241u, HazardShape.Rect, 60.6f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 20f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42246u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42248u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42247u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42242u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 42245u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class D081TeratotaurModule : EncounterModule
    {
        public D081TeratotaurModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-70.3f, -61.4f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D08Qarn/D081Teratotaur.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x477Bu], priority: 1, reasonCode: "dung_wespe"));
            ActivatePersistentComponent(new MortalRayPlatformComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42233u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42232u, HazardShape.Cone, 8.25f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 42229u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 42231u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class MortalRayPlatformComponent : EncounterComponent
        {
            private const uint OidPlatform1 = 0x1E87E2u;
            private const uint OidPlatform2 = 0x1E87E3u;
            private const uint OidPlatform3 = 0x1E87E4u;
            private const uint SidDoom = 5187u;

            private bool _hasPlatform;
            private Vector2 _platformPosXZ;
            private float _platformExpireSec;

            public MortalRayPlatformComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _hasPlatform = false;
                _platformPosXZ = Vector2.Zero;
                _platformExpireSec = 0f;
            }

            public override void OnActorRenderFlagsChanged(in EncounterActor actor, uint oldFlags, uint newFlags, float nowSec)
            {
                if (newFlags == 0u && IsPlatform(actor.DataId))
                {
                    _hasPlatform = true;
                    _platformPosXZ = actor.PosXZ;
                    _platformExpireSec = nowSec + 10f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_hasPlatform)
                {
                    // Fallback scan if render flags already 0 before callback.
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var actor = ref world.Actors[i];
                        if (actor.RenderFlags == 0u && IsPlatform(actor.DataId))
                        {
                            _hasPlatform = true;
                            _platformPosXZ = actor.PosXZ;
                            _platformExpireSec = world.NowSec + 10f;
                            break;
                        }
                    }
                }

                if (!_hasPlatform || !world.HasStatus(world.Player.EntityId, SidDoom))
                    return;

                var endSec = _platformExpireSec > world.NowSec ? _platformExpireSec : world.NowSec + 5f;
                var goal = new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _platformPosXZ,
                    RadiusYalms = 1.75f,
                    Weight = 10f,
                    StartSec = world.NowSec,
                    EndSec = endSec,
                    IsMandatory = true
                };
                sink.SubmitGoal(in goal);
            }

            private static bool IsPlatform(uint dataId) =>
                dataId == OidPlatform1 || dataId == OidPlatform2 || dataId == OidPlatform3;
        }
    }
}
