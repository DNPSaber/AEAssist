using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D11dzemaelDarkhold;

/// <summary>
/// Encounter script for reworked Dzemael Darkhold ('d11dzemael_darkhold', Territory 1330 / CFC 13, Duty Support).
/// Verified against CN Lumina (45567..45583, Status 4410), T1330 planmap.lgb, and read-only flow.json.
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

        // Verified against metadata.json (48, 78, r=19.5), planmap.lgb MR 4238991, and flow.json boss_1 (46.36, 75.00, r=19.5).
        public D111AllSeeingEyeModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(new Vector2(48f, 78f), 19.5f, 0f, DoorCutouts))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D11DzemaelDarkhold/D111AllSeeingEye.cs
            // 45568u: Lumina CT=2, ER=10, cast=8.0s, ta=true (fixes default 4.0s truncation).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45568u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
            // 45570u: Lumina CT=12, ER=55, XA=10, cast=3.0s, ta=false.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45570u, HazardShape.Rect, 55f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 45569u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D112TaulurdModule : EncounterModule
    {
        // Verified against flow.json boss_2_d112taulurd (DataId 19083) and planmap.lgb MR 4239003.
        public D112TaulurdModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-96.214f, -30.25f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D11DzemaelDarkhold/D112Taulurd.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45575u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45572u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45571u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }

    private sealed class D113BatraalModule : EncounterModule
    {
        // Verified against flow.json boss_3_d113batraal (DataId 19085) and planmap.lgb MR 4239009.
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
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45583u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45582u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            // 45579u: Lumina CT=2, ER=12, cast=5.0s, ta=false (fixes default 4.0s truncation).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45579u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f));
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

                // Use PriorityTargetKind.Forbidden so Batraal is placed in sink.ForbiddenTargets (not FocusAdd).
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = world.PrimaryBoss.EntityId,
                    DataId = world.PrimaryBoss.DataId,
                    Kind = PriorityTargetKind.Forbidden,
                    Priority = 100,
                    ReasonCode = "batraal_invincible"
                });
            }
        }
    }
}
