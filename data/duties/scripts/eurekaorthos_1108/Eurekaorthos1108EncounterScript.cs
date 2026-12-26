using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1108;

/// <summary>
/// Generated from BossModReborn CFC 906 for duty 'eurekaorthos_1108' (Territory 1108).
/// </summary>
public sealed class Eurekaorthos1108EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "eurekaorthos_1108";
    public const uint MapTerritoryId = 1108u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Eurekaorthos1108EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-600f, -300f), 19.5f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD99Excalibur.cs
        ActivatePersistentComponent(new ThermalDivideSidesComponent(this));
        ActivatePersistentComponent(new SteelstrikeComponent(this));
        ActivatePersistentComponent(new IceBloomCrossComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31327u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31328u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31344u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31346u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31347u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32701u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31342u, HazardShape.Cone, 80f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31341u, HazardShape.DonutSector, 22f, 17f, MathF.PI * 0.5f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31340u, HazardShape.DonutSector, 12f, 7f, MathF.PI * 0.5f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31339u, HazardShape.DonutSector, 7f, 2f, MathF.PI * 0.5f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class IceBloomCrossComponent : EncounterComponent
    {
        private const uint AidIceShoot = 31346u;
        private const uint AidIceBloomCross = 31348u;
        private const int MaxEntries = 12;

        private struct CrossEntry
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly CrossEntry[] _entries = new CrossEntry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public IceBloomCrossComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidIceBloomCross);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidIceShoot || _count + 2 > MaxEntries)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 5.2f;
            _entries[_count++] = new CrossEntry
            {
                HazardId = AidIceBloomCross ^ (_nextSeq++ * 2654435761u),
                OriginXZ = pos,
                FacingRad = MathF.PI * 0.25f,
                StartSec = nowSec,
                EndSec = endSec
            };
            _entries[_count++] = new CrossEntry
            {
                HazardId = AidIceBloomCross ^ (_nextSeq++ * 2654435761u),
                OriginXZ = pos,
                FacingRad = 0f,
                StartSec = nowSec,
                EndSec = endSec
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count > 0 && cast.ActionId == AidIceBloomCross)
                RemoveAt(0);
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
            var max = _count > 6 ? 6 : _count;
            for (var i = 0; i < max; i++)
            {
                ref readonly var e = ref _entries[i];
                sink.SubmitHazard(HazardSpec.Cross(e.OriginXZ, e.FacingRad, 40f, 2.5f, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidIceBloomCross));
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    private sealed class ThermalDivideSidesComponent : EncounterComponent
    {
        private const uint AidVisual1 = 31349u; // ice left, fire right
        private const uint AidVisual2 = 31350u; // fire left, ice right
        private const uint AidThermalDivide2 = 31351u;
        private const uint SidSoulOfFire = 3410u;
        private const uint SidSoulOfIce = 3411u;
        private static readonly Vector2 ArenaCenter = new(-600f, -300f);

        private bool _active;
        private bool _fireLeftIceRight;
        private float _rotationRad;
        private Vector2 _offsetXZ;
        private float _startSec;
        private float _endSec;

        public ThermalDivideSidesComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidThermalDivide2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidVisual1 or AidVisual2)
            {
                _active = true;
                _fireLeftIceRight = cast.ActionId == AidVisual2;
                _rotationRad = cast.RotationRad;
                _offsetXZ = 4f * MechanicsMath.DirectionFromFacing(_rotationRad + (MathF.PI * 0.5f));
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1.9f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidThermalDivide2)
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

            var hasFire = world.HasStatus(world.Player.EntityId, SidSoulOfFire);
            var hasIce = world.HasStatus(world.Player.EntityId, SidSoulOfIce);
            var condition = _fireLeftIceRight ? hasFire : hasIce;
            var check = condition ? 1f : -1f;
            var dangerOrigin = condition ? (ArenaCenter + _offsetXZ) : (ArenaCenter - _offsetXZ);
            var dangerFacing = _rotationRad + (check * MathF.PI * 0.5f);

            sink.SubmitHazard(HazardSpec.Cone(dangerOrigin, dangerFacing, 40f, MathF.PI * 0.5f, _startSec, _endSec, id: AidThermalDivide2, actionId: AidThermalDivide2, dangerWeight: 2.5f));
        }
    }

    private sealed class SteelstrikeComponent : EncounterComponent
    {
        private const uint AidCaliburni = 31333u;
        private const uint AidSteelstrike1 = 31334u;
        private const uint AidSteelstrike2 = 31335u;
        private const uint AidSteelFlame = 31336u;
        private const uint AidSteelFrost = 31337u;
        private const uint AidThermalDivide1 = 32701u;
        private const uint AidParadoxumVisual = 31353u;
        private const uint AidFlameforge = 31329u;
        private const uint AidFrostforge = 31330u;
        private const uint AidFlamesRevelation = 31331u;
        private const uint AidFrostRevelation = 31332u;
        private const uint SidCaliburnusElement = 2552u;
        private const uint SidSoulOfFire = 3410u;
        private const uint SidSoulOfIce = 3411u;
        private const ushort ExtraFire = 0x219;
        private const float DegToRad = MathF.PI / 180f;
        private const int MaxBlades = 20;
        private static readonly Vector2 ArenaCenter = new(-600f, -300f);

        private struct Blade
        {
            public uint HazardId;
            public float FacingRad;
            public float BackLength;
            public float StartSec;
            public float EndSec;
            public sbyte Element; // 0 = unknown, 1 = fire, -1 = ice
        }

        private readonly Blade[] _blades = new Blade[MaxBlades];
        private readonly float[] _savedAngles = new float[MaxBlades];
        private int _bladeCount;
        private int _angleCount;
        private int _numCaliburni;
        private sbyte _nextRaidwide; // 0 = none, 1 = fire, -1 = ice
        private uint _nextSeq = 1u;

        public SteelstrikeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_blades, 0, _bladeCount);
            _bladeCount = 0;
            _angleCount = 0;
            _numCaliburni = 0;
            _nextRaidwide = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSteelstrike1);
            sink.RegisterOwnedActionId(AidSteelstrike2);
            sink.RegisterOwnedActionId(AidSteelFlame);
            sink.RegisterOwnedActionId(AidSteelFrost);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidCaliburni:
                    AddCaliburniBlades(cast.RotationRad, nowSec);
                    _numCaliburni++;
                    break;
                case AidThermalDivide1:
                case AidParadoxumVisual:
                    var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 3.4f;
                    for (var i = 0; i < _angleCount && _bladeCount < MaxBlades; i++)
                    {
                        _blades[_bladeCount++] = new Blade
                        {
                            HazardId = AidSteelstrike2 ^ (_nextSeq++ * 2654435761u),
                            FacingRad = _savedAngles[i],
                            BackLength = 20f,
                            StartSec = nowSec,
                            EndSec = endSec,
                            Element = 0
                        };
                    }
                    break;
                case AidFlameforge:
                    _nextRaidwide = 1;
                    break;
                case AidFrostforge:
                    _nextRaidwide = -1;
                    break;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidCaliburnusElement)
                return;

            var elem = (sbyte)(status.ExtraParam == ExtraFire ? 1 : -1);
            for (var i = 0; i < _bladeCount; i++)
            {
                if (MathF.Abs(MechanicsMath.AngleDelta(_blades[i].FacingRad, actor.FacingRad)) <= DegToRad)
                {
                    _blades[i].Element = elem;
                    break;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSteelstrike1:
                    _bladeCount = 0;
                    break;
                case AidSteelstrike2:
                case AidSteelFlame:
                case AidSteelFrost:
                    _bladeCount = 0;
                    _angleCount = 0;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidFlamesRevelation or AidFrostRevelation)
                _nextRaidwide = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_bladeCount == 0)
                return;

            sbyte wantedElement = 0;
            if (_nextRaidwide != 0)
            {
                var hasFire = world.HasStatus(world.Player.EntityId, SidSoulOfFire);
                var hasIce = world.HasStatus(world.Player.EntityId, SidSoulOfIce);
                if (hasIce && _nextRaidwide == -1)
                    wantedElement = 1;
                else if (hasFire && _nextRaidwide == 1)
                    wantedElement = -1;
            }

            var safeIdx0 = -1;
            var safeIdx1 = -1;
            if (wantedElement != 0)
            {
                var minAngle = float.PositiveInfinity;
                var maxAngle = float.NegativeInfinity;
                for (var i = 0; i < _bladeCount; i++)
                {
                    if (_blades[i].Element != wantedElement)
                        continue;
                    var a = _blades[i].FacingRad;
                    if (a < minAngle) { minAngle = a; safeIdx0 = i; }
                    if (a > maxAngle) { maxAngle = a; safeIdx1 = i; }
                }
            }

            for (var i = 0; i < _bladeCount; i++)
            {
                if (i == safeIdx0 || i == safeIdx1)
                {
                    var safePos = ArenaCenter + (MechanicsMath.DirectionFromFacing(_blades[i].FacingRad) * 8f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = safePos,
                        RadiusYalms = 2f,
                        Weight = 5f,
                        StartSec = _blades[i].StartSec,
                        EndSec = _blades[i].EndSec,
                        DeadbandYalms = 0.8f,
                        IsMandatory = false
                    });
                    continue;
                }

                ref readonly var b = ref _blades[i];
                sink.SubmitHazard(HazardSpec.Rect(ArenaCenter, b.FacingRad, 20f, 2f, b.StartSec, b.EndSec, b.BackLength, id: b.HazardId, actionId: b.Element == 1 ? AidSteelFlame : (b.Element == -1 ? AidSteelFrost : AidSteelstrike1)));
            }
        }

        private void AddCaliburniBlades(float rotationRad, float nowSec)
        {
            var numAoes = _numCaliburni == 0 ? 10 : 5;
            var startAngle = (_numCaliburni == 0 ? -45f : -20f) * DegToRad;
            var step = 10f * DegToRad;
            var endSec = nowSec + 7f;

            for (var i = 0; i < numAoes; i++)
            {
                var baseRot = rotationRad + startAngle + (i * step);
                if (_numCaliburni == 0)
                {
                    AddSingle(baseRot, nowSec, endSec);
                }
                else
                {
                    AddSingle(baseRot, nowSec, endSec);
                    AddSingle(baseRot + (120f * DegToRad), nowSec, endSec);
                    AddSingle(baseRot + (240f * DegToRad), nowSec, endSec);
                }
            }
        }

        private void AddSingle(float rot, float startSec, float endSec)
        {
            if (_bladeCount >= MaxBlades || _angleCount >= MaxBlades)
                return;

            _blades[_bladeCount++] = new Blade
            {
                HazardId = AidSteelstrike1 ^ (_nextSeq++ * 2654435761u),
                FacingRad = rot,
                BackLength = 0f,
                StartSec = startSec,
                EndSec = endSec,
                Element = 0
            };
            _savedAngles[_angleCount++] = rot;
        }
    }
}
