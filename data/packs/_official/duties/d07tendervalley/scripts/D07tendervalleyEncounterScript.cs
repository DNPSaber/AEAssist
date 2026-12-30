using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07tendervalley;

/// <summary>
/// Encounter script for duty 'd07tendervalley' (Tender Valley, Territory 1203, CFC 834).
/// Verified against CN Lumina (T1203), planmap.lgb / bg.lgb geometry, and 3 live FFLogs v2
/// difficulty=10 clears (jdxA96tKCvQ3fw7J#9, 4rHyK7tCZkBW9Jbf#12, XnVtPjfZFvdmpYqc#8).
/// </summary>
public sealed class D07tendervalleyEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07tendervalley";
    public const uint MapTerritoryId = 1203u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07tendervalleyEncounterScript()
    {
        RegisterBoss(new D074GreatestSerpentOfTuralModule(), [0x4164u]);
        RegisterBoss(new D073YokHuyAttestantModule(), [0x4253u]);
        RegisterBoss(new D072AnthraciteModule(), [0x41BEu]);
        RegisterBoss(new D071BarreltenderModule(), [0x4234u]);
    }

    private sealed class D074GreatestSerpentOfTuralModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D074GreatestSerpentOfTuralModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-130f, -554f), 14.5f, 14.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: bg.lgb x6d4_a3_flo50.mdl center=(-130,-554) hw=15 hl=15, 0.5y wall inset.
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-130f, -554f), 14.5f, 14.5f));
            b.Oid(0x4164u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36748u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36745u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36756u, statusId: 0u, severity: 3, hintCode: "raidwide");
            // 36744u is the verified 4.5s cast shell preceding 36757u tankbuster resolution.
            b.CombatHint(CombatHintKind.TankBuster, actionId: 36744u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Lesser Serpent (0x41DE) directional rect (CT=12 ER=52 XA=5 -> hw=2.5, cast=7.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36750u, HazardShape.Rect, 52f, 2.5f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            // Lesser Serpent (0x41DE) self-centered circle (CT=2 ER=9, cast=7.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36749u, HazardShape.Circle, 9f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            // Targeted puddle AoE (CT=2 ER=6, cast=6.0s, targetArea=true).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36754u, HazardShape.Circle, 6f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f, maxCasts: 10));

            ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 36755u));
            ActivatePersistentComponent(new KnockbackComponent(this, 36756u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2013832u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2013831u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2013830u, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 543u, 39981u, 4f, durationSec: 4.6f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 542u, 39982u, 5f, durationSec: 4.6f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 39983u, 6f, durationSec: 4.6f));
            // Verified in FFLogs: icon 341u fires 5.4s before 36757u cast across all 3 clears.
            ActivatePersistentComponent(new BaitAwayComponent(
                this, HazardShape.Circle, 3f, 0f,
                actionId: 36757u, iconId: 341u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 6.0f));
        }
    }

    private sealed class D073YokHuyAttestantModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        // Verified: planmap.lgb LVD_gimmick_03 (-130,-475.5) hw=20 hl=24 intersected with
        // FFLogs Blackened Statue (0x4254) walls at X=-147.5/-112.5 (+/-17.5y) and Z=[-494,-456.5].
        public D073YokHuyAttestantModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-130f, -475.5f), 17.5f, 24f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-130f, -475.5f), 17.5f, 24f));
            b.Oid(0x4253u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 38540u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Yok Huy Altar (0x448D) self-centered circle (CT=2 ER=8, cast=3.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 39221u, HazardShape.Circle, 8f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            // Targeted boulder drop circle (CT=2 ER=6, cast=3.0s, targetArea=true).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 38539u, HazardShape.Circle, 6f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            // Own tether 37u (0x4254->0x4253) and instant statue laser IDs without fabricating rock positions.
            ActivatePersistentComponent(new StatueLaserOwnershipComponent(this));
        }
    }

    /// <summary>
    /// Claims ownership of Blackened Statue (0x4254) tether 37u and instant statue laser actions
    /// (38538u shell, 39823/39824/39825u CT=12 XA=8 ER=12/22/35) to prevent bogus generic tether walls.
    /// Rock-blocker lane lengths are not fabricated pending live combat-log-v1 EventObj confirmation.
    /// </summary>
    private sealed class StatueLaserOwnershipComponent : EncounterComponent
    {
        public const uint TetherStatueLaser = 37u;
        public const uint AidRageWaveShell = 38538u;
        public const uint AidRageWaveShort = 39823u;
        public const uint AidRageWaveMid = 39824u;
        public const uint AidRageWaveLong = 39825u;

        public StatueLaserOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherStatueLaser);
            sink.RegisterOwnedActionId(AidRageWaveShell);
            sink.RegisterOwnedActionId(AidRageWaveShort);
            sink.RegisterOwnedActionId(AidRageWaveMid);
            sink.RegisterOwnedActionId(AidRageWaveLong);
        }
    }

    private sealed class D072AnthraciteModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072AnthraciteModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-130f, -51f), 18f, 18f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: bg.lgb x6d4_a2_flo51.mdl center=(-130,-51) hw=20.25 hl=20.3 and pipe origins at X=-148.
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-130f, -51f), 18f, 18f));
            b.Oid(0x41BEu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36557u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 38468u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Pipe laser rects (CT=12 ER=40 XA=6 -> hw=3.0, cast=11.5s / 8.5s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36545u, HazardShape.Rect, 40f, 3f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 11.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36551u, HazardShape.Rect, 40f, 3f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));
            // Grey bomb explosions (CT=2 ER=10, targetArea=true, cast=11.5s / 8.5s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36401u, HazardShape.Circle, 10f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 11.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36402u, HazardShape.Circle, 10f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));

            ActivatePersistentComponent(new StackWithCastComponent(
                this, 36555u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 6.0f));
            // Verified in FFLogs XnVtPjfZFvdmpYqc#8: icon 311u fires simultaneously with 36553u (5.7s cast).
            ActivatePersistentComponent(new SpreadFromCastComponent(
                this, 36553u, 6f, suppressHeadmarkerId: 311u, defaultDurationSec: 6.0f));
        }
    }

    private sealed class D071BarreltenderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071BarreltenderModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-65f, 470f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: bg.lgb x6d4_a1_flo50.mdl center=(-65,470) and LVD_gimmick_00 door at (-65.25,494.5).
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-65f, 470f), 24.5f, 24.5f));
            b.Oid(0x4234u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 37392u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 39242u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Prickly Left/Right cones (CT=13 ER=36, Omen 578 330deg -> halfAngle=2.88 rad, cast=7.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 39154u, HazardShape.Cone, 36f, 2.88f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 39155u, HazardShape.Cone, 36f, 2.88f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            // Heavyweight Needles cones (CT=13 ER=36, Omen 561 50deg -> halfAngle=0.436 rad, cast=6.5s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 37386u, HazardShape.Cone, 36f, 0.436f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.5f));

            // Verified in FFLogs across all 3 clears: icon 161u fires simultaneously with 37391u (4.7s cast).
            ActivatePersistentComponent(new StackWithCastComponent(
                this, 37391u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f,
                suppressHeadmarkerId: 161u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new KnockbackComponent(
                this, 37390u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }
}
