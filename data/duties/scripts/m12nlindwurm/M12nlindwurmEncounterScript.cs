using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M12nlindwurm;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1074 for duty 'm12nlindwurm' (Territory 1326).
/// </summary>
public sealed class M12nlindwurmEncounterScript : EcsEncounterModule
{
    public const string Key = "m12nlindwurm";
    public const uint MapTerritoryId = 1326u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M12nlindwurmEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 15f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M12NLindwurm/M12NLindwurm.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 15f, 0f));
        b.Oid(0x4AF7u, 10, isBoss: true);
        b.Status(2056u, 200);
        b.Status(2518u, 201);
        b.Status(4751u, 202);
        // BloodshedLeft/Right telegraphs and SerpentineScourge resolve (30x20 rect)
        b.Action(46181u, 100, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation);
        b.Action(46182u, 101, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation);
        b.SimpleAoe(47547u, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // Burst blob explosions (radius 12), Skinsplitter prep, Constrictor/CruelCoil (radius 13)
        b.SimpleAoe(46191u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.Action(46195u, 102, HazardShape.Donut, 13f, 0f, 0f, AoeOriginSource.SourceActor);
        b.SimpleAoe(46198u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46199u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // DirectedGrotesquerie HemorrhagicProjection cone (range 60, 30 deg)
        b.SimpleAoe(46213u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48095u, HazardShape.Rect, 30f, 17.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48090u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48091u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48092u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48093u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(48094u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46202u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46203u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46207u, HazardShape.Rect, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46205u, HazardShape.Rect, 15f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46189u, HazardShape.Cone, 35f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 48096u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 48097u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46228u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 93u, 46212u, 6f, durationSec: 5f));
        ActivatePersistentComponent(new CellExplosionSpreadComponent(this));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 376u, 5f, durationSec: 5f, clearActionId: 46208u));
        ActivatePersistentComponent(new ForcedMarchComponent(this, 4747u, backwardStatusId: 4748u, leftStatusId: 0u, rightStatusId: 0u, marchDistanceYalms: 15f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 46227u, iconId: 344u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47552u, ResolveActionId = 47557u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47549u, ResolveActionId = 47557u, Severity = 3, HintCode = "raidwide" },
        ]));
        ActivatePersistentComponent(new OwnedHeadmarkersComponent(this));
    }

    /// <summary>Tracks headmarker 139 once and clears cleanly on either 46211 (instant) or 48371 (cast) resolve.</summary>
    private sealed class CellExplosionSpreadComponent : EncounterComponent
    {
        private const uint IconSpread = 139u;
        private const uint AidResolveInstant = 46211u;
        private const uint AidResolveCast = 48371u;
        private readonly SpreadFromIconComponent _inner;

        public CellExplosionSpreadComponent(EncounterModule module) : base(module)
        {
            _inner = new SpreadFromIconComponent(module, IconSpread, 6f, durationSec: 5.1f, clearActionId: AidResolveInstant);
        }

        public override void Reset() => _inner.Reset();

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            _inner.RegisterOwnedIds(sink);
            sink.RegisterOwnedActionId(AidResolveCast);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec) =>
            _inner.OnEventIcon(in actor, iconId, targetEntityId, nowSec);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidResolveInstant || cast.ActionId == AidResolveCast)
                _inner.Reset();
        }

        public override void Update(in EncounterWorldView world) => _inner.Update(in world);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
    }

    /// <summary>Claims ForcedMarch wave marker (654) and DirectedGrotesquerie facing marker (354) so AutoHazardSensor does not emit fake 5y circles.</summary>
    private sealed class OwnedHeadmarkersComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(654u);
            sink.RegisterOwnedHeadmarkerId(354u);
        }
    }
}
