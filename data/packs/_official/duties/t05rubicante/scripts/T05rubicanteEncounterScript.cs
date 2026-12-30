using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05rubicante;

/// <summary>
/// Encounter script for Mount Ordeals Normal (t05rubicante, Territory 1095, CFC 886).
/// Verified against Lumina Action sheet (no independent FFLogs Zone) and cross-checked against Extreme blacklist.
/// </summary>
public sealed class T05rubicanteEncounterScript : EcsEncounterModule
{
    public const string Key = "t05rubicante";
    public const uint MapTerritoryId = 1095u;

    // Verified Normal actor data IDs (Extreme variants excluded).
    private const uint OidRubicante = 0x3AEEu;          // 15086: Primary boss
    private const uint OidAdd1 = 0x3D88u;               // Adds phase target
    private const uint OidAdd2 = 0x3D89u;
    private const uint OidAdd3 = 0x3D8Au;
    private const uint OidAdd4 = 0x3D8Bu;

    // Verified Normal action IDs (Extreme-exclusive range excluded).
    private const uint AidOrdealOfPurgationCast = 31940u; // 10.0s boss cast shell
    private const uint AidPurgationRect = 31942u;         // 2.0s rect 20x20 (XA=40, Omen 449)
    private const uint AidArchInfernoOuter1 = 31945u;     // 6.0s circle ER=10 (Omen 1)
    private const uint AidArchInfernoOuter2 = 31946u;     // 5.0s circle ER=10 (Omen 1)
    private const uint AidConflagrationRect = 31947u;     // 5.0s rect 40x5 (XA=10, Omen 33)
    private const uint AidRadialFlagrationCast = 31948u;  // 5.0s boss cast shell
    private const uint AidRadialFlagrationCone = 31949u;  // 6.0s cone ER=21 (Omen 452)
    private const uint AidSpikeOfFlameInstant = 31950u;   // Instant helper action
    private const uint AidSpikeOfFlameAoe = 31951u;       // 4.0s circle ER=5 (Omen 1)
    private const uint AidBlazingRaptureCast = 31953u;    // 4.0s boss cast shell
    private const uint AidBlazingRaptureLong = 31954u;    // 13.7s raidwide (ER=60)
    private const uint AidBlazingRaptureShort = 31955u;   // 9.7s raidwide (ER=60)
    private const uint AidGhastlyFlameRaidwide = 31956u;  // 4.0s raidwide (ER=60)
    private const uint AidGhastlyTorchSpread = 31957u;    // 5.0s spread ER=3
    private const uint AidGhastlyWindCone = 31958u;       // 5.0s cone ER=40 (Omen 3)
    private const uint AidFiresOfWrathCast = 31959u;      // 4.0s cast shell
    private const uint AidFiresOfWrathAoe = 31960u;       // 4.0s circle ER=5 (Omen 1)
    private const uint AidFlamespireCast = 31961u;        // 4.0s boss cast shell
    private const uint AidFlamespireSpread = 31962u;      // 5.0s spread ER=5
    private const uint AidFlamerakeCast = 31965u;         // 6.0s boss cast shell
    private const uint AidFlamerakeHelper = 31966u;       // 0.5s helper shell
    private const uint AidFlamerakeRect1 = 31967u;        // 1.8s rect 40x6 (XA=12, Omen 2)
    private const uint AidFlamerakeRect2 = 31968u;        // 2.8s rect 8x20 (XA=40, Omen 2)
    private const uint AidFlamerakeRect3 = 31969u;        // 3.8s rect 8x20 (XA=40, Omen 2)
    private const uint AidSweepingImmolation1 = 31970u;   // 5.0s 180-deg cone ER=20 (Omen 107)
    private const uint AidSweepingImmolation2 = 31971u;   // 5.0s 180-deg cone ER=20 (Omen 107)
    private const uint AidTotalImmolationSpread = 31972u; // 5.5s spread ER=5
    private const uint AidTotalImmolationStack = 31973u;  // 5.5s stack ER=6
    private const uint AidShatteringHeatCast = 31974u;    // 5.0s boss cast shell
    private const uint AidShatteringHeatInstant = 31976u; // Instant CT=12 rect 40x3 (Omen 0)
    private const uint AidShatteringHeatDash = 31977u;    // 3.0s rect 60x3 (XA=6, Omen 151)
    private const uint AidInfernoRaidwide = 31978u;       // 5.0s raidwide (ER=60)
    private const uint AidSearingSpread = 31979u;         // 5.0s spread ER=4
    private const uint AidDualfireCast = 32149u;          // 5.0s tankbuster cast shell
    private const uint AidDualfireCone = 32150u;          // Instant 60y tankbuster cone (HM 230)

    // Deliberately NOT owned so AutoHazardSensor keeps tracking valid telegraphs:
    // 31941u (CT=13, ER=40, Omen 267), 31943u (CT=2, ER=5, Omen 92), 31944u (instant), 31963u (instant ER=2).

    // Verified headmarker retained from BMR-derived Normal script (pending live log confirmation).
    private const uint IconDualfire = 230u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T05rubicanteEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T05Rubicante/T05Rubicante.cs + Lumina Action verification
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(OidRubicante, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidInfernoRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGhastlyFlameRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBlazingRaptureLong, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBlazingRaptureShort, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidDualfireCast, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new RubicanteOwnershipComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSweepingImmolation1, HazardShape.Cone, 20f, 1.571f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSweepingImmolation2, HazardShape.Cone, 20f, 1.571f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidShatteringHeatDash, HazardShape.Rect, 60f, 3f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidFlamerakeRect2, HazardShape.Rect, 8f, 20f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.8f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidFlamerakeRect3, HazardShape.Rect, 8f, 20f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.8f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidFlamerakeRect1, HazardShape.Rect, 40f, 6f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 1.8f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidGhastlyWindCone, HazardShape.Cone, 40f, 0.524f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidFiresOfWrathAoe, HazardShape.Circle, 5f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRadialFlagrationCone, HazardShape.Cone, 21f, 0.262f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidConflagrationRect, HazardShape.Rect, 40f, 5f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSpikeOfFlameAoe, HazardShape.Circle, 5f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidArchInfernoOuter1, HazardShape.Circle, 10f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidArchInfernoOuter2, HazardShape.Circle, 10f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidPurgationRect, HazardShape.Rect, 20f, 20f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.0f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidTotalImmolationStack, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.5f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidTotalImmolationSpread, 5f, defaultDurationSec: 5.5f));
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Cone, 60f, 1.047f, actionId: AidDualfireCone, iconId: IconDualfire,
            tetherId: 0u, isTankBuster: true, defaultDurationSec: 6.5f));
        ActivatePersistentComponent(new ShatteringHeatProteanComponent(this));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidFlamespireSpread, 5f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidGhastlyTorchSpread, 3f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new AddsPriorityComponent(
            this, [OidAdd1, OidAdd2, OidAdd3, OidAdd4], priority: 10));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidSearingSpread, 4f, defaultDurationSec: 5.0f));
    }

    private sealed class RubicanteOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Lumina-verified Normal cast shells and instant resolve IDs.
            sink.RegisterOwnedActionId(AidOrdealOfPurgationCast);
            sink.RegisterOwnedActionId(AidRadialFlagrationCast);
            sink.RegisterOwnedActionId(AidSpikeOfFlameInstant);
            sink.RegisterOwnedActionId(AidBlazingRaptureCast);
            sink.RegisterOwnedActionId(AidFiresOfWrathCast);
            sink.RegisterOwnedActionId(AidFlamespireCast);
            sink.RegisterOwnedActionId(AidFlamerakeCast);
            sink.RegisterOwnedActionId(AidFlamerakeHelper);
        }
    }

    /// <summary>
    /// Tracks Shattering Heat (31974 cast -> 8 clones at center firing 31976 40x6y protean lines toward each player).
    /// </summary>
    private sealed class ShatteringHeatProteanComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _active;
        private Vector2 _originXZ;
        private float _endSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _originXZ = Vector2.Zero;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShatteringHeatCast);
            sink.RegisterOwnedActionId(AidShatteringHeatInstant);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidShatteringHeatCast)
                return;
            _active = true;
            _originXZ = caster.PosXZ;
            _endSec = cast.EndSec > nowSec ? cast.EndSec + 0.35f : nowSec + 5.1f;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidShatteringHeatCast)
                _active = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidShatteringHeatInstant)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var endSec = MathF.Max(world.NowSec + 0.1f, _endSec);
            var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                if (m.EntityId == 0UL || m.IsDead || m.EntityId == world.Player.EntityId)
                    continue;
                var facing = MechanicsMath.FacingBetween(_originXZ, m.PosXZ);
                sink.SubmitHazard(HazardSpec.Rect(
                    originXZ: _originXZ,
                    facingRad: facing,
                    lengthYalms: 40f,
                    halfWidthYalms: 3f,
                    startSec: startSec,
                    endSec: endSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: m.EntityId,
                    id: AidShatteringHeatInstant ^ unchecked((uint)(i + 1)),
                    dangerWeight: 2.5f,
                    actionId: AidShatteringHeatInstant));
            }
        }
    }
}
