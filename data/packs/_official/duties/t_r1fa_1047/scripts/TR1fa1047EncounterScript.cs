using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TR1fa1047;

/// <summary>
/// Encounter script for The Howling Eye (4p MSQ) / t_r1fa_1047 (Territory 1047 / CFC 58).
/// Verified against CN Lumina (contiguous 4p block 656..667), flow.json (Circle((0,0), 21f)),
/// planmap.lgb (LVD_maprange_01 r=24.9), and preserved BMR CFC 58 semantics.
/// Strictly isolated from 8p t06garudah (0xF2u, 1379..1390) and ex2garuda (0xF5u, 1549..1777).
/// </summary>
public sealed class TR1fa1047EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_r1fa_1047";
    public const uint MapTerritoryId = 1047u;

    // Grounded in flow.json boss_1 and planmap.lgb LVD_maprange_01 cylinder (0.04, -0.31) r=24.9
    public static readonly Vector2 ArenaCenterXZ = Vector2.Zero;
    public const float ArenaRadiusYalms = 21f;

    // Verified 4p MSQ OIDs (metadata.json primaryActorOid=239; excludes 8p 0xF2u and ex2 0xF5u)
    public const uint OidGaruda = 0xEFu;       // 239
    public const uint OidMonolith = 0xEDu;     // 237
    public const uint OidRazorPlume = 0xEEu;   // 238
    public const uint OidSatinPlume = 0x2B0u;  // 688
    public const uint OidEyeHelper = 0x622u;   // 1570

    // Lumina-verified 4p MSQ Garuda ActionIds (656..667)
    public const uint AidFrictionAlt = 656u;   // 0x290 instant Circle ER=5
    public const uint AidDownburst = 657u;     // 0x291 instant Cone ER=10 cleave
    public const uint AidFriction = 658u;      // 0x292 instant Circle ER=7 (Wicked Wheel)
    public const uint AidSlipstream = 659u;    // 0x293 2.5s Cone ER=10 Omen=0
    public const uint AidMistralCone = 660u;   // 0x294 4.0s Cone ER=30 Omen=0
    public const uint AidMistralShriek = 661u; // 0x295 4.0s Circle ER=23 Omen=0
    public const uint AidAerialBlast = 662u;   // 0x296 4.0s CT=6 ER=50 transition
    public const uint AidEyeOfTheStorm = 664u; // 0x298 3.0s Donut ER=25 Omen=22
    public const uint AidFeatherlance = 665u;  // 0x299 instant Circle ER=8 plume burst
    public const uint AidThermalTumult = 666u; // 0x29A instant Circle ER=6 plume hit
    public const uint AidMistralLoS = 667u;    // 0x29B 4.0s CT=5 ER=30 LoS behind monoliths

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TR1fa1047EncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Explicit durations & SourceActor origins aligned to CN Lumina (656..667)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMistralShriek, HazardShape.Circle, 24.7f, 0f, 0f,
            originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMistralCone, HazardShape.Cone, 31.7f, 1.047f, 0f,
            originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new LineOfSightAoeComponent(
            this, AidMistralLoS, 31.7f, [OidMonolith],
            mode: LineOfSightMode.Radial, safeInsideHitbox: true, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSlipstream, HazardShape.Cone, 11.7f, 0.785f, 0f,
            originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));

        // Downburst frontal cleave scoped strictly to 4p Garuda boss OID (0xEFu)
        ActivatePersistentComponent(new CleaveComponent(
            this, AidDownburst, HazardShape.Cone, 11.7f, 1.047f,
            activeOnlyDuringCast: false, enemyOids: [OidGaruda], originAtTarget: false));

        ActivatePersistentComponent(new AddsPriorityComponent(
            this, [OidRazorPlume, OidSatinPlume], priority: 20, reasonCode: "razor_plume"));
        ActivatePersistentComponent(new FrictionMonolithProtectionComponent(this));
        ActivatePersistentComponent(new EyeOfTheStormComponent(this));
        ActivatePersistentComponent(new PlumeBurstOwnershipComponent(this));
    }

    /// <summary>Keep distance from monoliths briefly during the Friction protection window (never perpetual hard circles).</summary>
    private sealed class FrictionMonolithProtectionComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float ProtectionRadius = 5f;
        private const float ProtectionWindowSec = 4f;
        private float _protectionUntilSec;

        public override void Reset() => _protectionUntilSec = 0f;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFrictionAlt);
            sink.RegisterOwnedActionId(AidFriction);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidFriction or AidFrictionAlt)
                _protectionUntilSec = MathF.Max(_protectionUntilSec, (cast.EndSec > nowSec ? cast.EndSec : nowSec + ProtectionWindowSec) + 0.5f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidFriction or AidFrictionAlt)
                _protectionUntilSec = MathF.Max(_protectionUntilSec, nowSec + ProtectionWindowSec);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_protectionUntilSec > 0f && world.NowSec > _protectionUntilSec)
                _protectionUntilSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_protectionUntilSec <= 0f || world.NowSec > _protectionUntilSec)
                return;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != OidMonolith || actor.IsDead)
                    continue;
                var id = AidFriction ^ unchecked((uint)actor.EntityId);
                sink.SubmitHazard(HazardSpec.Circle(
                    actor.PosXZ,
                    ProtectionRadius,
                    world.NowSec,
                    _protectionUntilSec,
                    HazardCertainty.DeterministicStatic,
                    actor.EntityId,
                    id,
                    dangerWeight: 1.5f,
                    actionId: AidFriction));
            }
        }
    }

    /// <summary>Track Eye of the Storm donut (12-25y) spawned after Aerial Blast.</summary>
    private sealed class EyeOfTheStormComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _active;

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAerialBlast);
            sink.RegisterOwnedActionId(AidEyeOfTheStorm);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAerialBlast)
                _active = true;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAerialBlast)
                _active = true;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != OidEyeHelper)
                    continue;
                var endSec = actor.IsCasting && actor.CastActionId == AidEyeOfTheStorm && actor.CastRemainingSec > 0f
                    ? world.NowSec + actor.CastRemainingSec
                    : world.NowSec + 3.0f;
                var id = AidEyeOfTheStorm ^ unchecked((uint)actor.EntityId);
                sink.SubmitHazard(HazardSpec.Donut(
                    actor.PosXZ,
                    12f,
                    25f,
                    MathF.Max(world.NowSec, endSec - 0.35f),
                    endSec,
                    HazardCertainty.DeterministicStatic,
                    actor.EntityId,
                    id,
                    actionId: AidEyeOfTheStorm));
            }
        }
    }

    /// <summary>Registers verified 4p plume burst pulses (663u with clean Omen 23 left to AutoHazardSensor).</summary>
    private sealed class PlumeBurstOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFeatherlance);
            sink.RegisterOwnedActionId(AidThermalTumult);
        }
    }
}
