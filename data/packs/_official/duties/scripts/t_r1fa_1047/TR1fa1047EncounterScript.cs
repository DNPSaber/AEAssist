using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TR1fa1047;

/// <summary>
/// Generated from BossModReborn CFC 58 for duty 't_r1fa_1047' (Territory 1047).
/// </summary>
public sealed class TR1fa1047EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_r1fa_1047";
    public const uint MapTerritoryId = 1047u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TR1fa1047EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: RealmReborn/Trial/T03GarudaN/T03GarudaN.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 661u, HazardShape.Circle, 24.7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 660u, HazardShape.Cone, 31.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new LineOfSightAoeComponent(this, 667u, 31.7f, [0xEDu], mode: LineOfSightMode.Radial, safeInsideHitbox: true));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 659u, HazardShape.Cone, 11.7f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CleaveComponent(this, 657u, HazardShape.Cone, 11.7f, 1.047f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0xEEu, 0x2B0u], priority: 20, reasonCode: "razor_plume"));
        ActivatePersistentComponent(new FrictionMonolithProtectionComponent(this));
        ActivatePersistentComponent(new EyeOfTheStormComponent(this));
    }

    /// <summary>Keep distance from monoliths briefly during the Friction protection window (never perpetual hard circles).</summary>
    private sealed class FrictionMonolithProtectionComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint FrictionAltActionId = 656u;
        private const uint FrictionActionId = 658u;
        private const uint MonolithDataId = 0xEDu;
        private const float ProtectionRadius = 5f;
        private const float ProtectionWindowSec = 4f;
        private float _protectionUntilSec;

        public override void Reset() => _protectionUntilSec = 0f;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(FrictionAltActionId);
            sink.RegisterOwnedActionId(FrictionActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is FrictionActionId or FrictionAltActionId)
                _protectionUntilSec = MathF.Max(_protectionUntilSec, (cast.EndSec > nowSec ? cast.EndSec : nowSec + ProtectionWindowSec) + 0.5f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is FrictionActionId or FrictionAltActionId)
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
                if (actor.DataId != MonolithDataId || actor.IsDead)
                    continue;
                var id = FrictionActionId ^ unchecked((uint)actor.EntityId);
                sink.SubmitHazard(HazardSpec.Circle(
                    actor.PosXZ,
                    ProtectionRadius,
                    world.NowSec,
                    _protectionUntilSec,
                    HazardCertainty.DeterministicStatic,
                    actor.EntityId,
                    id,
                    dangerWeight: 1.5f,
                    actionId: FrictionActionId));
            }
        }
    }

    /// <summary>Track Eye of the Storm donut (12-25y) spawned after Aerial Blast.</summary>
    private sealed class EyeOfTheStormComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint AerialBlastActionId = 662u;
        private const uint EyeOfTheStormActionId = 664u;
        private const uint EyeHelperDataId = 0x622u;
        private bool _active;

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AerialBlastActionId);
            sink.RegisterOwnedActionId(EyeOfTheStormActionId);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AerialBlastActionId)
                _active = true;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AerialBlastActionId)
                _active = true;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != EyeHelperDataId)
                    continue;
                var endSec = actor.IsCasting && actor.CastActionId == EyeOfTheStormActionId && actor.CastRemainingSec > 0f
                    ? world.NowSec + actor.CastRemainingSec
                    : world.NowSec + 3.0f;
                var id = EyeOfTheStormActionId ^ unchecked((uint)actor.EntityId);
                sink.SubmitHazard(HazardSpec.Donut(
                    actor.PosXZ,
                    12f,
                    25f,
                    MathF.Max(world.NowSec, endSec - 0.35f),
                    endSec,
                    HazardCertainty.DeterministicStatic,
                    actor.EntityId,
                    id,
                    actionId: EyeOfTheStormActionId));
            }
        }
    }
}
