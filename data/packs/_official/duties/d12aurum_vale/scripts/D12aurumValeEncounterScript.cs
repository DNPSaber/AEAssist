using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D12aurumVale;

/// <summary>
/// Generated from BossModReborn CFC 5 for duty 'd12aurum_vale' (Territory 1331).
/// </summary>
public sealed class D12aurumValeEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d12aurum_vale";
    public const uint MapTerritoryId = 1331u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D12aurumValeEncounterScript()
    {
        RegisterBoss(new D121LocksmithModule(), [0x4B0Cu]);
        RegisterBoss(new D122CoincounterModule(), [0x4B0Du]);
        RegisterBoss(new D123MisersMistressModule(), [0x4B0Eu]);
    }

    private sealed class D121LocksmithModule : EncounterModule
    {
        private static readonly uint[] FruitDataIds = [0x1E8ED9u, 0x1E8ED7u, 0x1E8ED8u, 0x1E878Au];

        public D121LocksmithModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(36.7f, 6.0f), 22.5f, 32.4f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D12AurumVale/D121Locksmith.cs
            ActivatePersistentComponent(new MorbolFruitComponent(this, 302u, FruitDataIds, "eat_morbol_fruit_goldlung"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45741u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 45742u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class D122CoincounterModule : EncounterModule
    {
        // Source: data/duties/flows/1331.flow.json (boss_2_d122coincounter, DataId 19213)
        public D122CoincounterModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-150.779f, -140.829f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D12AurumVale/D122Coincounter.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45747u, HazardShape.DonutSector, 19f, 8f, 2.356f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45743u, HazardShape.Rect, 21f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45746u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45745u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45744u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 3779u, Severity = 4, HintCode = "cleanse" },
                new CombatHintRule { Kind = CombatHintKind.Cleanse, ActionId = 0u, StatusId = 3463u, Severity = 4, HintCode = "cleanse" },
            ]));
        }
    }

    private sealed class D123MisersMistressModule : EncounterModule
    {
        private static readonly uint[] FruitDataIds = [0x1E8EE3u, 0x1E8EE1u, 0x1E8EDEu, 0x1E8EDFu, 0x1E8EE0u, 0x1E8EE2u];

        public D123MisersMistressModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-399.8f, -126.0f), 30.1f, 18.3f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D12AurumVale/D123MisersMistress.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4B10u, 0x4B0Fu], priority: 1, reasonCode: "aurum_vale_adds"));
            ActivatePersistentComponent(new MorbolFruitComponent(this, 303u, FruitDataIds, "eat_morbol_fruit_burrs"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45996u, HazardShape.Cone, 15.85f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 45997u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 45998u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class MorbolFruitComponent(EncounterModule module, uint statusId, uint[] fruitDataIds, string hintCode)
        : EncounterComponent(module)
    {
        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (world.Player.EntityId == 0UL)
                return;

            var needsFruit = false;
            var remainingSec = 0f;
            for (var i = 0; i < world.Statuses.Length; i++)
            {
                var s = world.Statuses[i];
                if (s.TargetEntityId == world.Player.EntityId && s.StatusId == statusId && (s.Stacks > 2 || s.ExtraParam > 2))
                {
                    needsFruit = true;
                    remainingSec = s.RemainingSec;
                    break;
                }
            }
            if (!needsFruit)
                return;

            var closestFound = false;
            var closestId = 0UL;
            var closestDataId = 0u;
            var closestPos = Vector2.Zero;
            var closestDistSq = float.MaxValue;
            var playerPos = world.Player.PosXZ;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (!actor.IsTargetable || actor.IsDead)
                    continue;
                var isFruit = false;
                for (var k = 0; k < fruitDataIds.Length; k++)
                {
                    if (actor.DataId == fruitDataIds[k])
                    {
                        isFruit = true;
                        break;
                    }
                }
                if (!isFruit)
                    continue;

                var distSq = Vector2.DistanceSquared(playerPos, actor.PosXZ);
                if (distSq < closestDistSq)
                {
                    closestDistSq = distSq;
                    closestId = actor.EntityId;
                    closestDataId = actor.DataId;
                    closestPos = actor.PosXZ;
                    closestFound = true;
                }

                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = actor.DataId ^ (uint)(actor.EntityId & 0xFFFFUL),
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = actor.PosXZ,
                    RadiusYalms = 3f,
                    Label = "fruit"
                });
            }

            if (!closestFound)
                return;

            var endSec = world.NowSec + MathF.Max(1f, remainingSec);
            sink.SubmitAffordance(new AffordanceSpec
            {
                Id = 0x12F0u ^ (uint)(closestId & 0xFFFFUL),
                TriggerKind = AffordanceTriggerKind.InteractActor,
                ForceExecute = true,
                TargetEntityId = closestId,
                TargetDataId = closestDataId,
                TriggerXZ = closestPos,
                TriggerRadiusYalms = 2.5f,
                IsOneShotConsumable = true,
                ValidFromSec = world.NowSec,
                ValidUntilSec = endSec
            });

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = closestPos,
                RadiusYalms = 2f,
                TargetEntityId = closestId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 20f,
                StartSec = world.NowSec,
                EndSec = endSec,
                DeadbandYalms = 0.5f,
                IsMandatory = true,
                RequiresExactOccupancy = false
            });

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Cleanse,
                TargetEntityId = world.Player.EntityId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                ActionOrStatusId = statusId,
                TriggerAtSec = endSec,
                Severity = 5,
                HintCode = hintCode
            });
        }
    }
}
