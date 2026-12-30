using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10fellCourtOfTroia;

/// <summary>
/// Hand-verified encounter script from BossModReborn CFC 869 for duty 'd10fell_court_of_troia' (Territory 1070).
/// </summary>
public sealed class D10fellCourtOfTroiaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10fell_court_of_troia";
    public const uint MapTerritoryId = 1070u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10fellCourtOfTroiaEncounterScript()
    {
        RegisterBoss(new D100TroianScavangerModule(), [0x397Du]);
        RegisterBoss(new D101EvilDreamersModule(), [0x3988u, 0x3966u]);
        RegisterBoss(new D100TroianFootmanModule(), [0x399Eu]);
        RegisterBoss(new D100TroianBishopModule(), [0x3983u]);
        RegisterBoss(new D102BeatriceModule(), [0x396Du]);
        RegisterBoss(new D100TroianButlerModule(), [0x3986u]);
        RegisterBoss(new D103ScarmiglioneModule(), [0x39C5u]);
    }

    private sealed class D100TroianScavangerModule : EncounterModule
    {
        private static readonly uint[] TrashIds = [0x397Du, 0x397Cu, 0x397Eu];

        public D100TroianScavangerModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(64.65f, 173.35f), 136.65f, 61.35f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D10FellCourtOfTroia/D100TroianScavanger.cs
            // Bounds: planmap.lgb MR 9322500..9322513 trimmed south of Boss 1 doorway Z=110.25 (X=[-72.0,201.3], Z=[112.0,234.7]) + FFLogs ZVYafz/F39h4
            // Equal priority (0) across all trash pack enemies (mirrors CalculateModuleAIHints)
            ActivatePersistentComponent(new AddsPriorityComponent(this, TrashIds, priority: 0, PriorityTargetKind.FocusAdd, "trash_pack"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30213u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30214u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30212u, HazardShape.Cone, 6f, 45f * (MathF.PI / 180f), 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D101EvilDreamersModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(168f, 89.999f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(168f, 110.25f), 20f, 1.25f),
            ArenaCutout.Rect(new Vector2(188.34f, 90.007f), 1.25f, 20f),
        ];

        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f * 1.004839f, 0f, DoorwayCutouts);

        public D101EvilDreamersModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D10FellCourtOfTroia/D101EvilDreamers.cs
            ActivatePersistentComponent(new UniteMare3Component(this));
            // Headmarker 311u (0x0137) verified 1:1 with begincast 29626u via FFLogs F39h4tVdTMKkZHBJ#1 / ZVYafzNC42pByMmA#1.
            // Action 29622u keeps radius 18f: Status 1749 (enlarged AoE) verified applied during cast in FFLogs.
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 29626u, 6f, suppressHeadmarkerId: 311u, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29627u, HazardShape.Rect, 41f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 15f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29624u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29622u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 11f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29621u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 11f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29630u, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }

        private sealed class UniteMare3Component : EncounterComponent
        {
            private const uint OidEvilDreamer3 = 0x3968u;
            private const uint AidUniteMare3 = 29628u;
            private const int MaxCasts = 8;

            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public uint HazardId;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _count;
            private uint _seq = 1u;

            public UniteMare3Component(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidUniteMare3);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidUniteMare3 || _count >= MaxCasts)
                    return;

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
                _casts[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    HazardId = 0x101A0000u + _seq++,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidUniteMare3)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                // Only emit UniteMare3 AOEs if at least one EvilDreamer3 is dead (mirrors BMR ActiveAOEs)
                var anyDead = false;
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    if (actors[i].DataId == OidEvilDreamer3 && actors[i].IsDead)
                    {
                        anyDead = true;
                        break;
                    }
                }
                if (!anyDead)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.OriginXZ, 12f, c.StartSec, c.EndSec,
                        HazardCertainty.DeterministicStatic, c.CasterId, c.HazardId, actionId: AidUniteMare3, dangerWeight: 2f));
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_casts, index + 1, _casts, index, rem);
                _casts[--_count] = default;
            }
        }
    }

    private sealed class D100TroianFootmanModule : EncounterModule
    {
        private static readonly uint[] TrashIds = [0x399Eu, 0x397Fu, 0x3981u, 0x3980u];

        public D100TroianFootmanModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-82.3f, 5.0f), 119.6f, 98.8f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D10FellCourtOfTroia/D100TroianFootman.cs
            // Bounds: planmap.lgb MR 9322518..9322524 union (X=[-201.9,37.4], Z=[-93.8,103.7]) + FFLogs ZVYafz/F39h4
            ActivatePersistentComponent(new AddsPriorityComponent(this, TrashIds, priority: 0, PriorityTargetKind.FocusAdd, "trash_pack"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30218u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29712u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29713u, HazardShape.Cone, 12f, 60f * (MathF.PI / 180f), 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30215u, HazardShape.Cone, 6f, 60f * (MathF.PI / 180f), 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D100TroianBishopModule : EncounterModule
    {
        private static readonly uint[] TrashIds = [0x3983u, 0x3982u, 0x3980u];

        public D100TroianBishopModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-49.3f, -52.7f), 86.7f, 73.3f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D10FellCourtOfTroia/D100TroianBishop.cs
            // Bounds: planmap.lgb MR 9322524 trimmed south of Boss 2 doorway Z=-127.63 (X=[-136.0,37.4], Z=[-126.0,20.6]) + FFLogs ZVYafz/F39h4
            ActivatePersistentComponent(new AddsPriorityComponent(this, TrashIds, priority: 0, PriorityTargetKind.FocusAdd, "trash_pack"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30217u, HazardShape.Cone, 12f, 60f * (MathF.PI / 180f), 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30216u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D102BeatriceModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(0f, -148f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(0f, -127.63f), 20f, 1.25f),
            ArenaCutout.Rect(new Vector2(0f, -168.32f), 20f, 1.25f),
        ];

        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f * 1.004839f, 0f, DoorwayCutouts);

        public D102BeatriceModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D10FellCourtOfTroia/D102Beatrice.cs
            // Headmarkers 317u (0x013D -> 31208u), 139u (0x008B -> 29823u), 218u (0x00DA -> 29824u) verified via FFLogs.
            ActivatePersistentComponent(new StackWithCastComponent(this, 31208u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 317u, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31207u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 29823u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29822u, HazardShape.Cone, 20f, 60f * (MathF.PI / 180f), 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new Gaze(this, 29828u, invertLookAt: false));
            ActivatePersistentComponent(new Gaze(this, 29821u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29817u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10f));
            ActivatePersistentComponent(new BeatriceHeadmarkerOwnershipComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29818u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 29824u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 3364u, Severity = 4, HintCode = "cleanse" },
            ]));
        }

        private sealed class BeatriceHeadmarkerOwnershipComponent : EncounterComponent
        {
            private const uint IconSilentSlashTankbuster = 218u; // 0x00DA

            public BeatriceHeadmarkerOwnershipComponent(EncounterModule module) : base(module) { }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconSilentSlashTankbuster);
            }
        }
    }

    private sealed class D100TroianButlerModule : EncounterModule
    {
        private static readonly uint[] TrashIds = [0x3986u, 0x3985u, 0x3984u, 0x3987u];

        public D100TroianButlerModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-48.15f, -159.35f), 68.75f, 112.65f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D10FellCourtOfTroia/D100TroianButler.cs
            // Bounds: planmap.lgb MR 9322536..9322544 trimmed south of Boss 3 outer wall Z=-273.47 (X=[-116.9,20.6], Z=[-272.0,-46.7]) + FFLogs ZVYafz/F39h4
            ActivatePersistentComponent(new AddsPriorityComponent(this, TrashIds, priority: 0, PriorityTargetKind.FocusAdd, "trash_pack"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30220u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30221u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30223u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30222u, HazardShape.Cone, 6f, 60f * (MathF.PI / 180f), 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30219u, HazardShape.Cone, 30f, 45f * (MathF.PI / 180f), 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
        }
    }

    private sealed class D103ScarmiglioneModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;
        private const float StartingRadius = 24.5f * 1.001206f; // CosPI.Pi64th
        private const float DefaultRadius = 20f;
        private const float WallHalfWidth = 5f;
        private const float WallHalfHeight = 0.95f;
        private const uint AllWallsMask = 0xFFFu;
        private static readonly Vector2 ArenaCenterXZ = new(-35f, -298f);

        private static readonly ArenaCutout[] SafeWallCutouts =
        [
            ArenaCutout.Rect(new Vector2(-41.511f, -279.09f), WallHalfWidth, WallHalfHeight, -19f * DegToRad),  // ENVC 0B (0)
            ArenaCutout.Rect(new Vector2(-49.142f, -283.858f), WallHalfWidth, WallHalfHeight, -45f * DegToRad), // ENVC 0C (1)
            ArenaCutout.Rect(new Vector2(-53.91f, -291.489f), WallHalfWidth, WallHalfHeight, -71f * DegToRad),  // ENVC 0D (2)
            ArenaCutout.Rect(new Vector2(-53.91f, -304.511f), WallHalfWidth, WallHalfHeight, 71f * DegToRad),   // ENVC 0E (3)
            ArenaCutout.Rect(new Vector2(-49.142f, -312.142f), WallHalfWidth, WallHalfHeight, 45f * DegToRad),  // ENVC 0F (4)
            ArenaCutout.Rect(new Vector2(-41.511f, -316.91f), WallHalfWidth, WallHalfHeight, 19f * DegToRad),   // ENVC 10 (5)
            ArenaCutout.Rect(new Vector2(-28.489f, -316.911f), WallHalfWidth, WallHalfHeight, -19f * DegToRad), // ENVC 05 (6)
            ArenaCutout.Rect(new Vector2(-20.858f, -312.142f), WallHalfWidth, WallHalfHeight, -45f * DegToRad), // ENVC 06 (7)
            ArenaCutout.Rect(new Vector2(-16.09f, -304.511f), WallHalfWidth, WallHalfHeight, -71f * DegToRad),  // ENVC 07 (8)
            ArenaCutout.Rect(new Vector2(-16.09f, -291.489f), WallHalfWidth, WallHalfHeight, 71f * DegToRad),   // ENVC 08 (9)
            ArenaCutout.Rect(new Vector2(-20.858f, -283.858f), WallHalfWidth, WallHalfHeight, 45f * DegToRad),  // ENVC 09 (10)
            ArenaCutout.Rect(new Vector2(-28.489f, -279.09f), WallHalfWidth, WallHalfHeight, 19f * DegToRad),   // ENVC 0A (11)
        ];

        private static ArenaBoundsSpec BuildArenaBounds(float radius, uint wallMask)
        {
            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[12];
            var count = 0;
            for (var i = 0; i < 12; i++)
            {
                if ((wallMask & (1u << i)) != 0u)
                    cutouts[count++] = SafeWallCutouts[i];
            }
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, radius, 0f, cutouts[..count]);
        }

        private static int MapEffectIndexToWallIndex(byte index) => index switch
        {
            0x0B => 0,
            0x0C => 1,
            0x0D => 2,
            0x0E => 3,
            0x0F => 4,
            0x10 => 5,
            0x05 => 6,
            0x06 => 7,
            0x07 => 8,
            0x08 => 9,
            0x09 => 10,
            0x0A => 11,
            _ => -1
        };

        public D103ScarmiglioneModule()
            : base(BuildArenaBounds(StartingRadius, AllWallsMask))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D10FellCourtOfTroia/D103Scarmiglione.cs
            // Headmarkers 353u (0x0161 -> 30233u), 343u (0x0157 -> 30263u), 161u (0x00A1 -> 30243u/30254u) verified via FFLogs.
            ActivatePersistentComponent(new ArenaAndVacuumWaveComponent(this));
            ActivatePersistentComponent(new CorruptorsPitchComponent(this));
            ActivatePersistentComponent(new RottenRampageSpreadComponent(this));
            ActivatePersistentComponent(new ScarmiglioneHeadmarkerOwnershipComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 30242u, 6f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 30263u, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30261u, HazardShape.Cone, 40f, MathF.PI * 0.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30232u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30241u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30260u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 11f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30235u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.9f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 30254u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 161u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 30243u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 161u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 30257u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ScarmiglioneHeadmarkerOwnershipComponent : EncounterComponent
        {
            private const uint IconNoxTankbuster = 343u; // 0x0157

            public ScarmiglioneHeadmarkerOwnershipComponent(EncounterModule module) : base(module) { }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconNoxTankbuster);
            }
        }

        private sealed class ArenaAndVacuumWaveComponent : EncounterComponent
        {
            private const uint AidRottenRampageSpread = 30233u;
            private const uint AidVacuumWave = 30236u;
            private const float GapSectorHalfAngleRad = 15f * DegToRad;

            private uint _safeWallMask = AllWallsMask;
            private uint _pendingWallMask;
            private bool _defaultArena;
            private bool _outOfBounds;
            private bool _donutActive;
            private float _donutStartSec;
            private float _donutEndSec;

            private bool _vacuumActive;
            private float _vacuumStartSec;
            private float _vacuumEndSec;

            public ArenaAndVacuumWaveComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _safeWallMask = AllWallsMask;
                _pendingWallMask = 0u;
                _defaultArena = false;
                _outOfBounds = false;
                _donutActive = false;
                _vacuumActive = false;
                Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, BuildArenaBounds(StartingRadius, AllWallsMask));
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                // Own VacuumWave so AutoHazardSensor does not emit an un-walled 30y radial knockback
                sink.RegisterOwnedActionId(AidVacuumWave);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidRottenRampageSpread && Module.CurrentBounds.HalfWidthOrRadius > 21f)
                {
                    _donutActive = true;
                    _donutStartSec = nowSec;
                    _donutEndSec = MathF.Max(nowSec + 1f, (cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f) - 1f);
                }
                else if (cast.ActionId == AidVacuumWave)
                {
                    _vacuumActive = true;
                    _vacuumStartSec = nowSec;
                    _vacuumEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.4f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVacuumWave)
                    _vacuumActive = false;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00200010u)
                {
                    var wallIdx = MapEffectIndexToWallIndex(mapEffect.Index);
                    if (wallIdx >= 0)
                    {
                        var bit = 1u << wallIdx;
                        _pendingWallMask &= ~bit;
                        _safeWallMask &= ~bit;
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, BuildArenaBounds(_outOfBounds ? StartingRadius : DefaultRadius, _safeWallMask));
                    }
                }
                else if (mapEffect.State == 0x00020001u)
                {
                    if (mapEffect.Index == 0x04)
                    {
                        _donutActive = false;
                        _defaultArena = true;
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, BuildArenaBounds(DefaultRadius, _safeWallMask));
                    }
                    else
                    {
                        var wallIdx = MapEffectIndexToWallIndex(mapEffect.Index);
                        if (wallIdx >= 0)
                            _pendingWallMask |= 1u << wallIdx;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_vacuumActive && world.NowSec > _vacuumEndSec + 0.2f)
                    _vacuumActive = false;

                // Out-of-bounds recovery (mirrors BMR ArenaChanges.Update)
                if (world.Player.EntityId == 0UL)
                    return;

                var distSq = Vector2.DistanceSquared(world.Player.PosXZ, ArenaCenterXZ);
                if (!_donutActive && _defaultArena && distSq > DefaultRadius * DefaultRadius)
                {
                    _donutActive = true;
                    _donutStartSec = world.NowSec;
                    _donutEndSec = world.NowSec + 5f;
                    _outOfBounds = true;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, BuildArenaBounds(StartingRadius, _safeWallMask));
                }
                else if (_outOfBounds && distSq < 399f)
                {
                    _donutActive = false;
                    _outOfBounds = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, BuildArenaBounds(DefaultRadius, _safeWallMask));
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_donutActive)
                {
                    sink.SubmitHazard(HazardSpec.Donut(
                        ArenaCenterXZ, 20f, 25f, _donutStartSec, _donutEndSec,
                        HazardCertainty.DeterministicStatic, 0UL, 0x103AC001u, dangerWeight: 3f));
                }

                if (!_vacuumActive)
                    return;

                var usableMask = _safeWallMask & ~_pendingWallMask;
                if (usableMask == 0u)
                    return;

                var playerPos = world.Player.PosXZ;
                var safeWalls = default(SafeWallSegmentBuffer8);
                byte safeWallCount = 0;

                // Select up to 8 closest surviving non-pending wall segments for real SafeWall physics.
                Span<int> wallOrder = stackalloc int[12];
                Span<float> wallDistSq = stackalloc float[12];
                var candCount = 0;
                for (var i = 0; i < 12; i++)
                {
                    if ((usableMask & (1u << i)) == 0u)
                        continue;
                    wallOrder[candCount] = i;
                    wallDistSq[candCount] = Vector2.DistanceSquared(playerPos, SafeWallCutouts[i].CenterXZ);
                    candCount++;
                }
                for (var i = 0; i < candCount - 1; i++)
                {
                    for (var j = i + 1; j < candCount; j++)
                    {
                        if (wallDistSq[j] < wallDistSq[i])
                        {
                            (wallDistSq[i], wallDistSq[j]) = (wallDistSq[j], wallDistSq[i]);
                            (wallOrder[i], wallOrder[j]) = (wallOrder[j], wallOrder[i]);
                        }
                    }
                }
                var take = Math.Min(candCount, 8);
                for (var i = 0; i < take; i++)
                {
                    var w = SafeWallCutouts[wallOrder[i]];
                    var radial = MechanicsMath.NormalizeOrDefault(w.CenterXZ - ArenaCenterXZ, new Vector2(0f, -1f));
                    var tangent = new Vector2(-radial.Y, radial.X) * WallHalfWidth;
                    var innerCenter = w.CenterXZ - (radial * WallHalfHeight);
                    safeWalls[safeWallCount++] = new SafeWallSegment(innerCenter - tangent, innerCenter + tangent);
                }

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = ArenaCenterXZ,
                    DistanceYalms = 30f,
                    StartSec = _vacuumStartSec,
                    EndSec = _vacuumEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8,
                    SafeWalls = safeWalls,
                    SafeWallCount = safeWallCount
                });

                var bestFound = false;
                var bestAnchor = ArenaCenterXZ;
                var bestDistSq = float.PositiveInfinity;

                for (var i = 0; i < 12; i++)
                {
                    var wallCenter = SafeWallCutouts[i].CenterXZ;
                    var dir = MechanicsMath.NormalizeOrDefault(wallCenter - ArenaCenterXZ, new Vector2(0f, -1f));
                    if ((usableMask & (1u << i)) == 0u)
                    {
                        var facing = MechanicsMath.FacingFromDirection(dir);
                        sink.SubmitHazard(HazardSpec.Cone(
                            ArenaCenterXZ, facing, DefaultRadius, GapSectorHalfAngleRad,
                            _vacuumStartSec, _vacuumEndSec, id: 0x103B0000u + (uint)i, actionId: AidVacuumWave, dangerWeight: 3f));
                    }
                    else
                    {
                        var anchor = ArenaCenterXZ + (dir * 15f);
                        var dSq = Vector2.DistanceSquared(playerPos, anchor);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestAnchor = anchor;
                            bestFound = true;
                        }
                    }
                }

                if (bestFound)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = bestAnchor,
                        RadiusYalms = 1.5f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 12f,
                        StartSec = _vacuumStartSec,
                        EndSec = _vacuumEndSec,
                        DeadbandYalms = 0.75f,
                        IsMandatory = true
                    });
                }
            }
        }

        private sealed class CorruptorsPitchComponent : EncounterComponent
        {
            private const uint AidVisual = 30245u;
            private const uint AidResolve3 = 30249u;
            private const float DelaySec = 8.1f;

            private bool _active;
            private ulong _sourceId;
            private float _triggerAtSec;

            public CorruptorsPitchComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidResolve3);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisual)
                {
                    _active = true;
                    _sourceId = caster.EntityId;
                    _triggerAtSec = nowSec + DelaySec;
                }
                else if (cast.ActionId == AidResolve3)
                {
                    _active = false;
                }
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
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = _sourceId,
                    ActionOrStatusId = AidResolve3,
                    TriggerAtSec = _triggerAtSec,
                    Severity = 3,
                    HintCode = "corruptors_pitch"
                });
            }
        }

        private sealed class RottenRampageSpreadComponent : EncounterComponent
        {
            private const uint OidSafewallHitbox = 0x39C8u;
            private const uint AidSpread = 30233u;
            private const uint IconSpread = 353u; // 0x0161
            private const float SpreadRadius = 6f;
            private const float WallProtectRadius = 7f;
            private const int MaxSpreads = 8;

            private struct SpreadEntry
            {
                public ulong CasterId;
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
            private int _count;

            public RottenRampageSpreadComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_spreads, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSpread);
                sink.RegisterOwnedHeadmarkerId(IconSpread);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSpread || _count >= MaxSpreads)
                    return;

                var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                if (targetId == 0UL)
                    return;

                _spreads[_count++] = new SpreadEntry
                {
                    CasterId = caster.EntityId,
                    TargetId = targetId,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSpread)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_spreads[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _spreads[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfId = world.Player.EntityId;
                var selfTargeted = false;
                var selfStart = 0f;
                var selfEnd = 0f;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _spreads[i];
                    if (s.TargetId == selfId)
                    {
                        selfTargeted = true;
                        selfStart = s.StartSec;
                        selfEnd = s.EndSec;
                        continue;
                    }

                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;

                    var id = AidSpread ^ unchecked((uint)s.TargetId) ^ unchecked((uint)(s.TargetId >> 32));
                    sink.SubmitHazard(HazardSpec.Circle(
                        target.PosXZ, SpreadRadius, s.StartSec, s.EndSec,
                        HazardCertainty.AllyOwnedDynamic, s.TargetId, id, actionId: AidSpread, dangerWeight: 2f));
                }

                // Keep spread targets away from surviving SafewallHitbox actors
                if (selfTargeted)
                {
                    var actors = world.Actors;
                    for (var i = 0; i < actors.Length; i++)
                    {
                        ref readonly var a = ref actors[i];
                        if (a.DataId != OidSafewallHitbox || a.IsDead)
                            continue;

                        var id = 0x103E0000u ^ unchecked((uint)a.EntityId) ^ unchecked((uint)(a.EntityId >> 32));
                        sink.SubmitHazard(HazardSpec.Circle(
                            a.PosXZ, WallProtectRadius, selfStart, selfEnd,
                            HazardCertainty.DeterministicStatic, a.EntityId, id, actionId: AidSpread, dangerWeight: 2.5f));
                    }
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_spreads, index + 1, _spreads, index, rem);
                _spreads[--_count] = default;
            }
        }
    }
}
