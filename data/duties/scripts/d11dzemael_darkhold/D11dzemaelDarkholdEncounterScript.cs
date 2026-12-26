using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D11dzemaelDarkhold;

/// <summary>
/// Generated from BossModReborn CFC 13 for duty 'd11dzemael_darkhold' (Territory 1330).
/// </summary>
public sealed class D11dzemaelDarkholdEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d11dzemael_darkhold";
    public const uint MapTerritoryId = 1330u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D11dzemaelDarkholdEncounterScript()
    {
        RegisterBoss(new D111AllSeeingEyeModule(), [0x4A8Au]);
        RegisterBoss(new D112TaulurdModule(), [0x4A8Bu]);
        RegisterBoss(new D113BatraalModule(), [0x4A8Du]);
    }

    private sealed class D111AllSeeingEyeModule : EncounterModule
    {
        private static readonly ArenaCutout[] DoorCutouts =
        [
            ArenaCutout.Rect(new Vector2(62.43887f, 92.40965f), 8f, 1.25f, 45.855f * (MathF.PI / 180f)),
        ];

        public D111AllSeeingEyeModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(new Vector2(48f, 78f), 19.5f, 0f, DoorCutouts))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D11DzemaelDarkhold/D111AllSeeingEye.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45568u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45570u, HazardShape.Rect, 55f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 45569u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D112TaulurdModule : EncounterModule
    {
        // Source: data/duties/flows/1330.flow.json (boss_2_d112taulurd, DataId 19083)
        public D112TaulurdModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-96.214f, -30.25f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D11DzemaelDarkhold/D112Taulurd.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45575u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45572u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45571u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class D113BatraalModule : EncounterModule
    {
        public D113BatraalModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(80.1f, -175.4f), 24.4f, 29.0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D11DzemaelDarkhold/D113Batraal.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4A8Eu], priority: 1, reasonCode: "corrupted_crystal"));
            ActivatePersistentComponent(new BatraalInvincibilityComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45583u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45582u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45579u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }

        private sealed class BatraalInvincibilityComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint InvincibilityStatusId = 4410u;

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead)
                    return;
                if (!world.HasStatus(world.PrimaryBoss.EntityId, InvincibilityStatusId))
                    return;

                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = world.PrimaryBoss.EntityId,
                    DataId = world.PrimaryBoss.DataId,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = -1,
                    ReasonCode = "batraal_invincible"
                });
            }
        }
    }
}
