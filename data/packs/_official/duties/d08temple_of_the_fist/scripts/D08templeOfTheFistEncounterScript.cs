using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D08templeOfTheFist;

/// <summary>
/// Generated from BossModReborn CFC 236 for duty 'd08temple_of_the_fist' (Territory 663).
/// </summary>
public sealed class D08templeOfTheFistEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d08temple_of_the_fist";
    public const uint MapTerritoryId = 663u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D08templeOfTheFistEncounterScript()
    {
        RegisterBoss(new D083IvonCoeurlfistModule(), [0x1B56u]);
        RegisterBoss(new D082ArbudaModule(), [0x1B55u]);
        RegisterBoss(new D081CoeurlSrutiModule(), [0x1B53u, 0x1B54u]);
    }

    private sealed class D083IvonCoeurlfistModule : EncounterModule
    {
        public D083IvonCoeurlfistModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-250f, -462f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D08TempleOfTheFist/D083IvonCoeurlfist.cs
            ActivatePersistentComponent(new SpiritOrbsComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 7000u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 6999u, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 8174u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8173u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8171u, HazardShape.Rect, 62.5f, 6f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8165u, HazardShape.Cone, 8.5f, 2.356f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new DelayedCastHintComponent(this, 8175u, 8176u, 4.0f, CombatHintKind.Raidwide, 3, "raidwide"));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 8166u, StatusId = 0u, HeadmarkerId = 16u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8167u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Matches BMR RaidwideCastDelay by holding hint until the delayed hit EventCast.</summary>
        private sealed class DelayedCastHintComponent(
            EncounterModule module,
            uint visualActionId,
            uint resolveActionId,
            float delaySec,
            CombatHintKind kind,
            byte severity,
            string hintCode) : EncounterComponent(module)
        {
            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _triggerAtSec;

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(visualActionId);
                sink.RegisterOwnedActionId(resolveActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != visualActionId)
                    return;
                _active = true;
                _sourceId = caster.EntityId;
                _targetId = cast.TargetEntityId;
                _triggerAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 15f) + delaySec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == resolveActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _triggerAtSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = kind,
                    SourceEntityId = _sourceId,
                    TargetEntityId = _targetId,
                    ActionOrStatusId = resolveActionId,
                    TriggerAtSec = _triggerAtSec,
                    Severity = severity,
                    HintCode = hintCode
                });
            }
        }

        /// <summary>Guides players to collect living SpiritOrb (0x1B59) actors to weaken Furious Fists.</summary>
        private sealed class SpiritOrbsComponent : EncounterComponent
        {
            private const uint OidSpiritOrb = 0x1B59u;
            private const uint TetherSpiritOrb = 2u; // 0x0002: SpiritOrb (7001) -> Ivon (6998)

            public SpiritOrbsComponent(EncounterModule module) : base(module) { }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedTetherId(TetherSpiritOrb);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var startSec = world.NowSec;
                var endSec = startSec + 2.0f;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidSpiritOrb || a.IsDead)
                        continue;

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = a.PosXZ,
                        RadiusYalms = 1.0f,
                        TargetEntityId = a.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 2f,
                        StartSec = startSec,
                        EndSec = endSec,
                        IsMandatory = false
                    });
                }
            }
        }
    }

    private sealed class D082ArbudaModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-250f, -98f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(-250f, -78.47f), 10f, 1f),
            ArenaCutout.Rect(new Vector2(-250f, -117.35f), 10f, 1f),
        ];

        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f, 0f, DoorwayCutouts);

        public D082ArbudaModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D08TempleOfTheFist/D082Arbuda.cs
            ActivatePersistentComponent(new HellsealComponent(this));
            ActivatePersistentComponent(new DirectionalParryComponent(this, statusId: 680u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8164u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8157u, HazardShape.Cone, 30.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 8153u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Guides Sunseal (1135) and Moonseal (1136) players onto the active matching floor glyph.</summary>
        private sealed class HellsealComponent : EncounterComponent
        {
            private const uint OidFloor = 0x1EA491u;
            private const uint AidHellsealVisual = 8161u;
            private const uint HmHellsealA = 88u; // 0x0058
            private const uint HmHellsealB = 89u; // 0x0059
            private const uint SidSunseal = 1135u;
            private const uint SidMoonseal = 1136u;

            private static readonly Vector2 Nw = new(-260.6f, -108.6f);
            private static readonly Vector2 Se = new(-239.4f, -87.4f);
            private static readonly Vector2 Ne = new(-239.4f, -108.6f);
            private static readonly Vector2 Sw = new(-260.6f, -87.4f);

            private byte _mode;

            public HellsealComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _mode = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHellsealVisual);
                sink.RegisterOwnedHeadmarkerId(HmHellsealA);
                sink.RegisterOwnedHeadmarkerId(HmHellsealB);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidFloor)
                    return;

                var state = ((uint)param1 << 16) | param2;
                _mode = state switch
                {
                    0x00040008u => 1,
                    0x00200040u => 2,
                    _ => 0
                };
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_mode == 0)
                    return;

                bool isSun;
                if (world.HasStatus(world.Player.EntityId, SidSunseal))
                    isSun = true;
                else if (world.HasStatus(world.Player.EntityId, SidMoonseal))
                    isSun = false;
                else
                    return;

                Vector2 best;
                if (_mode == 1)
                {
                    var a = isSun ? Se : Ne;
                    var b = isSun ? Nw : Sw;
                    var p = world.Player.PosXZ;
                    best = Vector2.DistanceSquared(p, a) <= Vector2.DistanceSquared(p, b) ? a : b;
                }
                else
                {
                    best = isSun ? Se : Sw;
                }

                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = best,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = mask,
                    Weight = 10f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 5.0f,
                    IsMandatory = true
                });
            }
        }
    }

    private sealed class D081CoeurlSrutiModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(423.15f, 460.90f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(423.15f, 441.71f), 10f, 1f),
            ArenaCutout.Rect(new Vector2(442.76f, 460.90f), 1f, 10f),
        ];

        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f, 0f, DoorwayCutouts);

        private bool _seenBossAlive;

        public D081CoeurlSrutiModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        public override void ResetRun()
        {
            _seenBossAlive = false;
            base.ResetRun();
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            var anyAlive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if ((actor.DataId == 0x1B53u || actor.DataId == 0x1B54u) && !actor.IsDead)
                {
                    anyAlive = true;
                    break;
                }
            }

            if (anyAlive)
            {
                _seenBossAlive = true;
                return false;
            }

            return _seenBossAlive;
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D08TempleOfTheFist/D081CoeurlSruti.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B53u], priority: 1, reasonCode: "coeurl_sruti_focus"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1B54u], priority: 0, reasonCode: "coeurl_smriti_secondary"));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 8152u, 5f, suppressHeadmarkerId: 24u, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8148u, HazardShape.Cone, 30.2f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8147u, HazardShape.Circle, 15.2f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 8150u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = 8149u, StatusId = 0u, Severity = 2, HintCode = "basic_instinct_damage_up" },
            ]));
        }
    }
}
