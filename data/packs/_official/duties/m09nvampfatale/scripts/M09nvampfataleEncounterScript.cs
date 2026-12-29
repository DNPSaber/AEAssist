using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M09nvampfatale;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1068 for duty 'm09nvampfatale' (Territory 1320).
/// </summary>
public sealed class M09nvampfataleEncounterScript : EcsEncounterModule
{
    public const string Key = "m09nvampfatale";
    public const uint MapTerritoryId = 1320u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M09nvampfataleEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M09NVampFatale/M09NVampFatale.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x4ADCu, 10, isBoss: true);
        b.SimpleAoe(45897u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45894u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45877u, HazardShape.Rect, 10f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45901u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45899u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45892u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45886u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 45885u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45888u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45889u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45921u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StageFloor(this));
        ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 19174u, dropActionId: 0u, moveHintLength: 7f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 19173u, dropActionId: 0u, moveHintLength: 2f));
        ActivatePersistentComponent(new TowerComponent(this, 45883u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 45896u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 45925u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45878u, HazardShape.Rect, 32f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45879u, HazardShape.Rect, 32f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45880u, HazardShape.Rect, 32f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 45923u, 5f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 45916u, 15f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 45915u, 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45910u, HazardShape.Cone, 64f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1, riskyWithSecondsLeft: 2f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45911u, HazardShape.Cone, 64f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1, riskyWithSecondsLeft: 2f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45906u, HazardShape.Cone, 64f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1, riskyWithSecondsLeft: 2f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45907u, HazardShape.Cone, 64f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1, riskyWithSecondsLeft: 2f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45912u, HazardShape.Cone, 64f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1, riskyWithSecondsLeft: 2f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45913u, HazardShape.Cone, 64f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1, riskyWithSecondsLeft: 2f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45908u, HazardShape.Cone, 64f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1, riskyWithSecondsLeft: 2f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 45909u, HazardShape.Cone, 64f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 1, riskyWithSecondsLeft: 2f));
    }

    private sealed class StageFloor(EncounterModule module) : EncounterComponent(module)
    {
        private const uint Screech = 45875u;
        private const uint Wake = 45877u;
        private const ushort Floor = 1;
        private float _sidesAt;
        private int _lostRows = -1;

        public override void Reset()
        {
            _sidesAt = 0f;
            _lostRows = -1;
            Module.ClearArenaModifier(Floor);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Screech);
            sink.RegisterOwnedActionId(Wake);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Screech)
                _sidesAt = nowSec + 5.8f;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Screech)
                _sidesAt = 0f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Wake && _lostRows is >= 0 and < 3)
                SetStrip(_lostRows + 1);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is not (0 or 0x10))
                return;
            if (mapEffect.State == 0x00080004u)
                Reset();
            else if (mapEffect.State == 0x00020001u)
            {
                _sidesAt = 0f;
                if (mapEffect.Index == 0)
                    SetStrip(0);
                else
                {
                    _lostRows = -1;
                    Module.SetArenaModifier(Floor, 10, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
                }
            }
        }

        private void SetStrip(int lostRows)
        {
            _lostRows = lostRows;
            var shift = 5f * lostRows;
            var bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f + shift), 10f, 20f - shift);
            Module.SetArenaModifier(Floor, 10, ArenaModifierOp.ReplaceOuter, in bounds);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_sidesAt <= world.NowSec)
                return;
            var start = MathF.Max(world.NowSec, _sidesAt - 0.35f);
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(85f, 80f), 0f, 50f, 5f, start, _sidesAt, id: 0x90001u, actionId: Screech));
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(115f, 80f), 0f, 50f, 5f, start, _sidesAt, id: 0x90002u, actionId: Screech));
        }
    }
}
