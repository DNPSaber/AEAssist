using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D08stigma;

/// <summary>
/// Encounter script for duty 'd08stigma' (The Stigma Dreamscape, Territory 986, CFC 784).
/// Verified against CN Lumina (T986), planmap.lgb LVD_maprange_02, and 3 live FFLogs v2
/// difficulty=10 clears (kTwrDbMd7AYfcC8R#51, h24z7W3Q1RA86kHg#51, A4Xk76PdYyn3NjQZ#51).
/// </summary>
public sealed class D08stigmaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d08stigma";
    public const uint MapTerritoryId = 986u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D08stigmaEncounterScript()
    {
        RegisterBoss(new D081ProtoOmegaModule(), [0x3417u]);
        RegisterBoss(new D082ArchLambdaModule(), [0x3416u]);
        RegisterBoss(new D083Stigma4Module(), [0x3428u]);
    }

    private sealed class D081ProtoOmegaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D081ProtoOmegaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-144f, -136f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_02 8946542 (-144,-136) hw=25 hl=25 and FFLogs envelopes.
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-144f, -136f), 20f, 20f));
            b.Oid(0x3417u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and SourceActor origins (all CT=13 ER=60 Omen=107, ta=false).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25376u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25377u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25379u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.5f));

            // FFLogs verified: icon 218u fires at 0.0s delta with 25387u (5.0s tankbuster).
            ActivatePersistentComponent(new BaitAwayComponent(
                this, HazardShape.Circle, 5f, 0f,
                actionId: 25387u, iconId: 218u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 25385u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 13336u, dropActionId: 0u));
            // FFLogs verified: icon 663u fires at 0.0s delta with 25386u (5.0s stack + knockback).
            ActivatePersistentComponent(new KnockbackComponent(this, 25386u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new StackWithCastComponent(
                this, 25386u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f,
                suppressHeadmarkerId: 663u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new GuidedMissileOwnershipComponent(this));
        }
    }

    /// <summary>
    /// Owns Mark II guided missile (13336) tether 17u and instant detonation 25383u
    /// to prevent bogus generic 2y tether capsule walls while VoidzoneComponent tracks the entity.
    /// </summary>
    private sealed class GuidedMissileOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(17u);
            sink.RegisterOwnedActionId(25383u);
        }
    }

    private sealed class D082ArchLambdaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D082ArchLambdaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_02 8946543 (0,0) hw=20 hl=20 and FFLogs (0,-19.5)..(12.7,18).
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
            b.Oid(0x3416u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and SourceActor origins.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25519u, HazardShape.Cone, 40f, 1.571f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25521u, HazardShape.Rect, 41f, 4f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25518u, HazardShape.Rect, 20f, 4f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 1.5f));
            // FFLogs verified: icon 218u fires at 0.0s delta with 25525u tankbuster.
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25525u, HeadmarkerId = 218u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 25524u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
            ActivatePersistentComponent(new SniperWaveOwnershipComponent(this));
        }
    }

    /// <summary>
    /// Owns FFLogs-verified Arch-Lambda sniper sequence headmarkers 79..82u (1-2-3-4 limit markers)
    /// and instant sniper wave actions 25520u / 25522u to prevent bogus generic 5y circles on all 4 players.
    /// </summary>
    private sealed class SniperWaveOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(79u);
            sink.RegisterOwnedHeadmarkerId(80u);
            sink.RegisterOwnedHeadmarkerId(81u);
            sink.RegisterOwnedHeadmarkerId(82u);
            sink.RegisterOwnedActionId(25520u);
            sink.RegisterOwnedActionId(25522u);
        }
    }

    private sealed class D083Stigma4Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D083Stigma4Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 2.5f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: planmap.lgb LVD_maprange_02 8946546 (0,0) hw=25 hl=25, door (0,20.95), FFLogs boss (0,-13).
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 2.5f), 20f, 20f));
            b.Oid(0x3428u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25654u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25647u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25644u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25648u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina verified durations and SourceActor origins (fixing 2.0s-6.0s default 4.0s truncations).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25645u, HazardShape.Rect, 20f, 2.5f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25642u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25643u, HazardShape.Cone, 60f, 1.571f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 26873u, HazardShape.Circle, 7f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25646u, HazardShape.Cone, 40f, 1.047f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25652u, HazardShape.Circle, 16f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 10.0f));
            // Keep conservative inner radius 7f pending live hit confirmation (Omen 302 gl_sircle_6010ax).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 25650u, HazardShape.Donut, 60f, 7f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 10.0f));

            ActivatePersistentComponent(new ForcedMarchComponent(
                this, 1958u, backwardStatusId: 1959u, leftStatusId: 1960u, rightStatusId: 1961u, marchDistanceYalms: 12f));
        }
    }
}
