using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07neverreap;

/// <summary>
/// Encounter script for 'd07neverreap' (Neverreap, Territory 420, CFC 33).
/// Verified against FFLogs v2 (Enc 4500), CN Lumina, planmap.lgb, and BMR D07Neverreap.
/// </summary>
public sealed class D07neverreapEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07neverreap";
    public const uint MapTerritoryId = 420u;

    // Boss & mechanic DataIds (BMR D07Neverreap + FFLogs).
    public const uint OidNunyenunc = 0xF6Bu;
    public const uint OidNunyenuncsShadow = 0xF80u;
    public const uint OidNunyenuncsFeather = 0xF81u;

    public const uint OidCanuVanu = 0xF82u;
    public const uint OidCanuVanusTotem = 0xEC8u;
    public const uint OidTotem1 = 0x1E997Du;
    public const uint OidTotem6 = 0x1E9982u;

    public const uint OidWaukkeon = 0xF83u;
    public const uint OidDivineWind = 0xF84u; // 3972
    public const uint OidDivineMist = 0xF85u;
    public const uint OidDivineGale = 0x10DBu;

    // Boss 1 (Nunyenunc) IDs.
    public const uint AidCountershade = 3882u;
    public const uint AidFiloplumes = 3883u;
    public const uint AidFeatherSquallVisual = 3884u;
    public const uint AidFeatherSquall = 3885u;
    public const uint AidSideslip = 3886u;

    // Boss 2 (Canu Vanu) IDs.
    public const uint AidSacredTotemVisual = 4108u;
    public const uint AidSacredTotem = 4109u;
    public const uint AidVanuStripe = 4111u;
    public const uint AidMorrowcloud = 4112u;
    public const uint AidWriggle = 4985u;
    public const uint SidBleeding = 273u;
    public const uint IconSacredTotem = 23u;

    // Boss 3 (Waukkeon) IDs.
    public const uint AidDeepDepression = 4114u;
    public const uint AidVacuumWave = 4115u;
    public const uint AidTurbine = 4116u;
    public const uint AidFinRays = 4117u;
    public const uint AidSeventyFourDegrees = 4118u;
    public const uint AidOverflow = 4119u;
    public const uint SidWindwall = 679u;
    public const uint IconSeventyFourDegrees = 1u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07neverreapEncounterScript()
    {
        RegisterBoss(new D071NunyenuncModule(), [OidNunyenunc]);
        RegisterBoss(new D072CanuVanuModule(), [OidCanuVanu]);
        RegisterBoss(new D073WaukkeonModule(), [OidWaukkeon]);
    }

    private sealed class D071NunyenuncModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(53f, 241.9f), new(58.2f, 241.3f), new(61.5f, 240.1f), new(64.3f, 238.2f), new(70.2f, 231.9f),
            new(71.8f, 228.8f), new(73.2f, 222f), new(73.1f, 218.5f), new(69.1f, 210.7f), new(67f, 208f),
            new(64.3f, 205.8f), new(58.1f, 203.2f), new(53f, 202.3f), new(44.5f, 203.7f), new(40.2f, 206.7f),
            new(37.8f, 209.2f), new(35.4f, 213.8f), new(33.3f, 222f), new(35.9f, 231.9f), new(39.2f, 235.8f),
            new(46.3f, 240.5f)
        ];

        public D071NunyenuncModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([ArenaVertices])))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D07Neverreap/D071Nunyenunc.cs cross-checked with Lumina & FFLogs.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidFeatherSquall,
                HazardShape.Circle,
                6f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidNunyenuncsFeather], priority: 20, reasonCode: "feather"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidNunyenuncsShadow], priority: 15, reasonCode: "shadow"));
            ActivatePersistentComponent(new CleaveComponent(
                this,
                AidFiloplumes,
                HazardShape.Rect,
                8.8f,
                1.5f,
                activeOnlyDuringCast: false,
                enemyOids: [OidNunyenunc],
                originAtTarget: false));
            ActivatePersistentComponent(new NunyenuncVisualOwnershipComponent(this));
        }

        /// <summary>Owns non-AoE / visual Nunyenunc actions observed in FFLogs.</summary>
        private sealed class NunyenuncVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCountershade);
                sink.RegisterOwnedActionId(AidFeatherSquallVisual);
                sink.RegisterOwnedActionId(AidSideslip);
            }
        }
    }

    private sealed class D072CanuVanuModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(170f, 10.1f), new(177.4f, 8.2f), new(183.3f, 3.9f), new(187.4f, 0.2f), new(188.9f, -3.2f),
            new(190.1f, -10.2f), new(189.7f, -13.7f), new(187.9f, -18.5f), new(185.4f, -22.8f), new(175.8f, -28f),
            new(173f, -28.8f), new(170f, -28.7f), new(167f, -28.9f), new(165.7f, -27.9f), new(162.9f, -27.2f),
            new(158.9f, -25.3f), new(155.4f, -22.2f), new(152.9f, -18.2f), new(152.2f, -15.1f), new(151.3f, -13.6f),
            new(151.2f, -7f), new(151.3f, -5.2f), new(153.8f, -0.6f), new(154.8f, 3.2f), new(156f, 4.6f),
            new(159.1f, 6.9f), new(168.1f, 10.1f)
        ];

        public D072CanuVanuModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([ArenaVertices])))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D07Neverreap/D072CanuVanu.cs cross-checked with Lumina & FFLogs.
            // TotemChant (4110, 12s cast, omen=40) is deliberately left to AutoHazardSensor.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidWriggle,
                HazardShape.Circle,
                6f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 1.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidVanuStripe,
                HazardShape.Cone,
                10.6f,
                0.785f,
                originSource: AoeOriginSource.SourceActor,
                defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = SidBleeding, Severity = 4, HintCode = "cleanse" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidMorrowcloud, StatusId = 0u, Severity = 4, HintCode = "tankbuster" }
            ]));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidCanuVanusTotem], priority: 10, reasonCode: "totem"));
            ActivatePersistentComponent(new SacredTotemComponent(this));
        }

        /// <summary>
        /// Owns FFLogs-verified Sacred Totem marker (icon 23 -> 4108/4109) and keeps the marked player
        /// outside 24y of existing totem objects (0x1E997D..0x1E9982).
        /// </summary>
        private sealed class SacredTotemComponent(EncounterModule module) : EncounterComponent(module)
        {
            private ulong _targetId;
            private float _endSec;
            private bool _active;

            public override void Reset()
            {
                _targetId = 0UL;
                _endSec = 0f;
                _active = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconSacredTotem);
                sink.RegisterOwnedActionId(AidSacredTotemVisual);
                sink.RegisterOwnedActionId(AidSacredTotem);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconSacredTotem)
                    return;
                _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _endSec = nowSec + 5.0f;
                _active = true;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSacredTotemVisual && _active)
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSacredTotemVisual)
                    Reset();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSacredTotem)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId != world.Player.EntityId)
                    return;

                var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId < OidTotem1 || a.DataId > OidTotem6 || a.EventState == 7)
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(
                        a.PosXZ,
                        24f,
                        startSec,
                        _endSec,
                        ownerEntityId: a.EntityId,
                        id: 41090u + (uint)i,
                        dangerWeight: 2.0f,
                        actionId: AidSacredTotem));
                }
            }
        }
    }

    private sealed class D073WaukkeonModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(172f, -322f), new(179.7f, -323.9f), new(181.4f, -324.8f), new(185.5f, -328.9f), new(187.2f, -329.8f),
            new(189.2f, -333f), new(190.6f, -336.3f), new(190.8f, -340f), new(191.9f, -343.3f), new(191.3f, -345f),
            new(191.7f, -346.7f), new(188.9f, -351.2f), new(188.8f, -352.8f), new(187.2f, -353.8f), new(186.5f, -355.2f),
            new(180.4f, -359.5f), new(177.7f, -360.7f), new(174.8f, -360.8f), new(173.4f, -361.4f), new(172f, -361f),
            new(170.5f, -362.7f), new(167.5f, -361.9f), new(165f, -360f), new(163.5f, -359.7f), new(160.8f, -358.4f),
            new(157.3f, -355.3f), new(153.6f, -349.9f), new(152.6f, -346.7f), new(151.2f, -339.4f), new(152.5f, -337.9f),
            new(152.5f, -335.9f), new(154.2f, -332.5f), new(159f, -326.4f), new(160.5f, -325.1f), new(164.2f, -323.6f)
        ];

        public D073WaukkeonModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([ArenaVertices])))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D07Neverreap/D073Waukkeon.cs cross-checked with Lumina & FFLogs.
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidTurbine, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidDivineMist], priority: 20, reasonCode: "divine_mist"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidDivineGale], priority: 15, reasonCode: "divine_gale"));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidDivineWind, dropActionId: 0u, moveHintLength: 4f));
            ActivatePersistentComponent(new KnockbackComponent(this, AidTurbine, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new CleaveComponent(
                this,
                AidFinRays,
                HazardShape.Cone,
                13.4f,
                1.047f,
                activeOnlyDuringCast: false,
                enemyOids: [OidWaukkeon],
                originAtTarget: false));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, SidWindwall, reasonCode: "windwall_invulnerable"));
            ActivatePersistentComponent(new WaukkeonVisualOwnershipComponent(this));
        }

        /// <summary>Owns FFLogs-verified Seventy-Four Degrees marker (icon 1 -> 4118) and instant boss actions.</summary>
        private sealed class WaukkeonVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconSeventyFourDegrees);
                sink.RegisterOwnedActionId(AidDeepDepression);
                sink.RegisterOwnedActionId(AidVacuumWave);
                sink.RegisterOwnedActionId(AidSeventyFourDegrees);
                sink.RegisterOwnedActionId(AidOverflow);
            }
        }
    }
}
