using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1107;

/// <summary>
/// Generated from BossModReborn CFC 905 for duty 'eurekaorthos_1107' (Territory 1107).
/// </summary>
public sealed class Eurekaorthos1107EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "eurekaorthos_1107";
    public const uint MapTerritoryId = 1107u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Eurekaorthos1107EncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 20f, 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD90Administrator.cs
        var combo = ActivatePersistentComponent(new AetheroChemicalLaserComboComponent(this));
        ActivatePersistentComponent(new GatedLaserLineComponent(this, combo));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31461u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32832u, HazardShape.Cone, 50f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32833u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31456u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }

    private sealed class AetheroChemicalLaserComboComponent : EncounterComponent
    {
        private const uint OidEggInterceptor = 0x3D24u;
        private const uint OidSquareInterceptor = 0x3D25u;
        private const uint OidOrbInterceptor = 0x3D26u;
        private const uint AidCone = 31451u;
        private const uint AidLine = 31452u;
        private const uint AidDonut = 31453u;
        private const uint AidCrossLaser = 31448u;
        private const uint AidPeripheralLasers = 31447u;
        private const uint Icon1 = 390u;
        private const uint Icon2 = 391u;
        private const uint Icon3 = 392u;
        private const int MaxEntries = 12;

        private enum ShapeKind : byte { Cone = 0, Donut8 = 1, Rect = 2, Cross = 3, Donut5 = 4 }

        private struct Entry
        {
            public uint HazardId;
            public ShapeKind Kind;
            public Vector2 OriginXZ;
            public float FacingRad;
            public uint ActionId;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public bool HasActiveCombo => _count > 0;

        public AetheroChemicalLaserComboComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCone);
            sink.RegisterOwnedActionId(AidDonut);
            sink.RegisterOwnedActionId(AidCrossLaser);
            sink.RegisterOwnedActionId(AidPeripheralLasers);
            sink.RegisterOwnedHeadmarkerId(Icon1);
            sink.RegisterOwnedHeadmarkerId(Icon2);
            sink.RegisterOwnedHeadmarkerId(Icon3);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var kind = actor.DataId switch
            {
                OidEggInterceptor => ShapeKind.Cone,
                OidOrbInterceptor => ShapeKind.Donut8,
                OidSquareInterceptor => ShapeKind.Rect,
                _ => (ShapeKind)255
            };
            if ((byte)kind == 255)
                return;

            var delay = iconId switch
            {
                Icon1 => 7f,
                Icon2 => 10.5f,
                Icon3 => 14f,
                _ => 0f
            };
            if (delay <= 0f)
                return;

            var pos = new Vector2(MathF.Round(actor.PosXZ.X * 2f) * 0.5f, MathF.Round(actor.PosXZ.Y * 2f) * 0.5f);
            var rot = kind == ShapeKind.Donut8 ? 0f : actor.FacingRad;
            InsertSorted(new Entry
            {
                HazardId = AidLine ^ (_nextSeq++ * 2654435761u),
                ActionId = kind switch
                {
                    ShapeKind.Cone => AidCone,
                    ShapeKind.Donut8 => AidDonut,
                    _ => AidLine
                },
                Kind = kind,
                OriginXZ = pos,
                FacingRad = rot,
                StartSec = nowSec,
                EndSec = nowSec + delay
            });
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var kind = cast.ActionId switch
            {
                AidPeripheralLasers => ShapeKind.Donut5,
                AidCrossLaser => ShapeKind.Cross,
                _ => (ShapeKind)255
            };
            if ((byte)kind == 255)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            InsertSorted(new Entry
            {
                HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u),
                ActionId = cast.ActionId,
                Kind = kind,
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = endSec
            });
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;

            switch (cast.ActionId)
            {
                case AidCone:
                case AidLine:
                case AidDonut:
                case AidPeripheralLasers:
                case AidCrossLaser:
                    RemoveAt(0);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var act0 = _entries[0].EndSec;
            var deadline1 = act0 + 1f;
            var deadline2 = act0 + 5f;
            var isNotLastSet = _entries[_count - 1].EndSec > deadline1;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.EndSec > deadline2)
                    break;

                var weight = e.EndSec < deadline1 ? (isNotLastSet ? 2.5f : 1.5f) : 0.7f;
                var spec = e.Kind switch
                {
                    ShapeKind.Cone => HazardSpec.Cone(e.OriginXZ, e.FacingRad, 50f, 1.0471976f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: e.ActionId),
                    ShapeKind.Donut8 => HazardSpec.Donut(e.OriginXZ, 8f, 60f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: e.ActionId),
                    ShapeKind.Donut5 => HazardSpec.Donut(e.OriginXZ, 5f, 60f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: e.ActionId),
                    ShapeKind.Cross => HazardSpec.Cross(e.OriginXZ, e.FacingRad, 60f, 5f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: e.ActionId),
                    _ => HazardSpec.Rect(e.OriginXZ, e.FacingRad, 40f, 2.5f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: e.ActionId)
                };
                sink.SubmitHazard(in spec);
            }
        }

        private void InsertSorted(in Entry entry)
        {
            if (_count >= MaxEntries)
                return;
            var idx = _count;
            while (idx > 0 && _entries[idx - 1].EndSec > entry.EndSec)
            {
                _entries[idx] = _entries[idx - 1];
                idx--;
            }
            _entries[idx] = entry;
            _count++;
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    private sealed class GatedLaserLineComponent : EncounterComponent
    {
        private readonly AetheroChemicalLaserComboComponent _combo;
        private readonly SimpleAoeComponent _inner;

        public GatedLaserLineComponent(EncounterModule module, AetheroChemicalLaserComboComponent combo) : base(module)
        {
            _combo = combo;
            _inner = new SimpleAoeComponent(module, 31452u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false);
        }

        public override void Reset() => _inner.Reset();
        public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
        public override void Update(in EncounterWorldView world) => _inner.Update(in world);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_combo.HasActiveCombo)
                _inner.Emit(in world, sink);
        }
    }
}
