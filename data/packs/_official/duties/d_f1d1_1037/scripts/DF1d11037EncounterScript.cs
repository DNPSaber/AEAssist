using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DF1d11037;

/// <summary>
/// Encounter script for The Tam-Tara Deepcroft (4p dungeon, d_f1d1_1037, Territory 1037, CFC 2).
/// Patch 6.1 added Duty Support NPCs without reworking boss layouts or core skills.
/// Cross-checked against CN Lumina (911/912/971/987/988), read-only flow.json, planmap.lgb
/// (LVD_maprange_01/02), bg.lgb (LVD_gimmick_01 gates), and d24tamtaradeepcrofthard (T373) blacklist.
/// No standalone FFLogs Zone; unverified runtime add DataIds, tether IDs, and invincibility status IDs
/// are intentionally omitted rather than guessed.
/// </summary>
public sealed class DF1d11037EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_f1d1_1037";
    public const uint MapTerritoryId = 1037u;

    // Actor OIDs (verified in flow.json primaryBossDataId=76 and BMR CFC 2; d24 hard 0xBEA/0xBED/0xBF0/0xBF3 excluded).
    public const uint OidGalvanthTheDominator = 0x4Cu;  // 76 Final Boss
    public const uint OidVoidSoulcounter = 0x237u;      // 567 Mini-Boss (3 Seal rooms)

    // Action IDs (verified in CN Lumina; single-target 911/971/988 and d24 hard 2389..2407 excluded).
    public const uint AidCondemnation = 912u;           // 2.5s, CT=3, r=0, er=6, Omen=4 (gl_fan090_1bf)
    public const uint AidMindBlast = 987u;              // 5.0s, CT=5, r=0, er=8, Omen=1 (general_1bf)

    // Galvanth tomb: flow.json boss_1_d_f1d1_1037_b1 inside planmap.lgb LVD_maprange_01 cylinder (-52.37,-11.74 r=22)
    // and LVD_maprange_02 box (-52.07,-12.82 hw=21 hl=19 rot=-1.09).
    public static readonly ArenaBoundsSpec GalvanthArenaBounds =
        ArenaBoundsSpec.Circle(new Vector2(-52.765f, -12.789f), 18f);

    // Three Void Soulcounter rooms verified against planmap.lgb LVD_maprange_02, flow.json pull/orb nodes,
    // and bg.lgb LVD_gimmick_01 barrier gates (rotation sign matches ArenaBounds.ToRectLocal).
    public static readonly ArenaBoundsSpec Seal1RoomBounds =
        ArenaBoundsSpec.Rect(new Vector2(-5.59f, -16.26f), 11f, 10f, 0f);
    public static readonly ArenaBoundsSpec Seal2RoomBounds =
        ArenaBoundsSpec.Rect(new Vector2(-22.18f, 22.93f), 11f, 10f, -0.94f);
    public static readonly ArenaBoundsSpec Seal3RoomBounds =
        ArenaBoundsSpec.Rect(new Vector2(-92.84f, 9.15f), 11f, 12f, -1.05f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DF1d11037EncounterScript()
    {
        RegisterBoss(new D022GalvanthTheDominatorModule(), [OidGalvanthTheDominator], GalvanthArenaBounds);
        RegisterBoss(new D021VoidSoulcounterModule(), [OidVoidSoulcounter], Seal1RoomBounds);
    }

    private sealed class D022GalvanthTheDominatorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D022GalvanthTheDominatorModule()
            : base(GalvanthArenaBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D02TamTaraDeepcroft/D022GalvanthTheDominator.cs
            b.BaseArena(GalvanthArenaBounds);
            b.Oid(OidGalvanthTheDominator, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina: 987u Mind Blast castSec=5.0, CT=5, er=8 (+ 1.95y Galvanth hitbox = 9.95y).
            // Fixes legacy default 4.0s duration truncation and CastLocation origin.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidMindBlast,
                HazardShape.Circle,
                9.95f,
                0f,
                0f,
                AoeOriginSource.SourceActor,
                isChargeRect: false,
                defaultDurationSec: 5.0f));
        }
    }

    private sealed class D021VoidSoulcounterModule : EcsEncounterModule
    {
        private const ushort RoomBoundsModifierId = 0x1037;

        private static readonly ArenaBoundsSpec[] Rooms =
        [
            Seal1RoomBounds,
            Seal2RoomBounds,
            Seal3RoomBounds
        ];

        private static readonly ArenaBounds[] CachedRooms =
        [
            Seal1RoomBounds.ToArenaBounds(),
            Seal2RoomBounds.ToArenaBounds(),
            Seal3RoomBounds.ToArenaBounds()
        ];

        private int _activeRoomIndex;

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D021VoidSoulcounterModule()
            : base(Seal1RoomBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D02TamTaraDeepcroft/D021VoidSoulcounter.cs
            // Default to verified Seal 1 LVD_maprange_02 room; Update() snaps dynamically across Seals 1/2/3.
            b.BaseArena(Seal1RoomBounds);
            b.Oid(OidVoidSoulcounter, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        public override void ResetRun()
        {
            _activeRoomIndex = 0;
            base.ResetRun();
        }

        public override void ResetTransientCombatState()
        {
            _activeRoomIndex = 0;
            base.ResetTransientCombatState();
        }

        public override void Update(in EncounterWorldView world)
        {
            var refPos = world.Player.PosXZ;
            var foundBoss = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId == OidVoidSoulcounter && actor.IsHostile && !actor.IsDead)
                {
                    refPos = actor.PosXZ;
                    foundBoss = true;
                    break;
                }
            }

            if (foundBoss || world.Player.EntityId != 0UL)
            {
                var bestIdx = SelectRoomIndex(refPos);
                if (bestIdx != _activeRoomIndex)
                {
                    _activeRoomIndex = bestIdx;
                    SetArenaModifier(RoomBoundsModifierId, priority: 10, ArenaModifierOp.ReplaceOuter, Rooms[bestIdx]);
                }
            }

            base.Update(in world);
        }

        private static int SelectRoomIndex(Vector2 posXZ)
        {
            var bestIdx = 0;
            var bestDist = CachedRooms[0].SignedDistanceInside(posXZ, applyPlayerInset: false);
            for (var i = 1; i < CachedRooms.Length; i++)
            {
                var dist = CachedRooms[i].SignedDistanceInside(posXZ, applyPlayerInset: false);
                if (dist > bestDist)
                {
                    bestDist = dist;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private void RegisterComponents()
        {
            // CN Lumina: 912u Condemnation castSec=2.5, CT=3, er=6 (+ ~1.0y hitbox = 7.0y), 90 deg cone (Omen=4).
            // Fixes legacy default 4.0s duration and CastLocation origin.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidCondemnation,
                HazardShape.Cone,
                7.0f,
                MathF.PI / 4f,
                0f,
                AoeOriginSource.SourceActor,
                isChargeRect: false,
                defaultDurationSec: 2.5f));
        }
    }
}
