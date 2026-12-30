using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D01sastasha;

/// <summary>
/// Generated from BossModReborn CFC 4 for duty 'd01sastasha' (Territory 1036).
/// </summary>
public sealed class D01sastashaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d01sastasha";
    public const uint MapTerritoryId = 1036u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D01sastashaEncounterScript()
    {
        RegisterBoss(new D011ChopperModule(), [0x19Bu]);
        RegisterBoss(new D013DennTheOrcatoothedModule(), [0x1A1u]);
        RegisterBoss(new D012CaptainMadisonModule(), [0x19Du]);
        RegisterBoss(new D012CaptainMadisonSecondModule(), [0x1A0u]);
    }

    private sealed class D011ChopperModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(56.70f, -60.70f), new(64.20f, -64.10f), new(91.50f, -67.70f), new(101.70f, -54.50f),
            new(95.70f, -35.90f), new(84.20f, -28.90f), new(69.10f, -29.00f), new(59.20f, -38.30f),
        ];

        public D011ChopperModule()
            : base(ArenaBoundsSpec.ConvexPolygon(ArenaVertices))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D01Sastasha/D011Chopper.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 351u, HazardShape.Circle, 6.15f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }

    private sealed class D013DennTheOrcatoothedModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(-360.06f, 279.52f), new(-280.86f, 279.22f), new(-280.39f, 335.85f), new(-284.98f, 357.52f),
            new(-292.58f, 371.09f), new(-318.27f, 375.45f), new(-339.95f, 371.56f), new(-353.14f, 358.68f),
        ];

        public D013DennTheOrcatoothedModule()
            : base(ArenaBoundsSpec.ConvexPolygon(ArenaVertices))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D01Sastasha/D013DennTheOrcatoothed.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1A2u], priority: 20, reasonCode: "baleen_guard"));
            ActivatePersistentComponent(new RippleSpawnHintComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 556u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
        }

        /// <summary>Tracks Unnatural Ripples EAnim to hint upcoming Baleen Guard spawns.</summary>
        private sealed class RippleSpawnHintComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly bool[] _active = new bool[4];

            public override void Reset() => Array.Clear(_active, 0, _active.Length);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId < 0x1E8615u || actor.DataId > 0x1E8618u)
                    return;
                var state = ((uint)param1 << 16) | param2;
                _active[actor.DataId - 0x1E8615u] = (state & 0x00040000u) == 0x00040000u;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _active.Length; i++)
                {
                    if (!_active[i])
                        continue;
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Raidwide,
                        ActionOrStatusId = 0x1E8615u + (uint)i,
                        TriggerAtSec = world.NowSec + 3f,
                        Severity = 2,
                        HintCode = "adds_spawning"
                    });
                    return;
                }
            }
        }
    }

    private sealed class D012CaptainMadisonModule : EncounterModule
    {
        // Source: data/duties/flows/1036.flow.json (boss_2_d012captain_madison, DataId 413)
        public D012CaptainMadisonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-39.113f, 125.326f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D01Sastasha/D012CaptainMadison.cs
            // Madison surrenders (turns non-hostile) instead of dying; only prioritize nearby adds.
            ActivatePersistentComponent(new MadisonNearbyAddsComponent(this));
        }
    }

    private sealed class D012CaptainMadisonSecondModule : EncounterModule
    {
        // Source: flow.json (lgb_dock_20, Madison second encounter area) + planmap.lgb MR 4092439 + BMR Circle(20f).
        public D012CaptainMadisonSecondModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-160.973f, 210.551f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D01Sastasha/D012CaptainMadison.cs
            ActivatePersistentComponent(new MadisonNearbyAddsComponent(this));
        }
    }

    /// <summary>Prioritizes nearby Madison adds without pulling distant deck mobs.</summary>
    private sealed class MadisonNearbyAddsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float MaxEngageRangeSq = 25f * 25f;

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.HasPrimaryBoss)
                return;
            var bossPos = world.PrimaryBoss.PosXZ;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                    continue;
                if (actor.DataId is not (0x3EEu or 0x19Eu or 0x19Fu))
                    continue;
                if (Vector2.DistanceSquared(actor.PosXZ, bossPos) > MaxEngageRangeSq)
                    continue;
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = actor.EntityId,
                    DataId = actor.DataId,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 10,
                    ReasonCode = "madison_add"
                });
            }
        }
    }
}
