using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Pilgrimstraverse1286;

/// <summary>
/// Generated from BossModReborn CFC 1037 for duty 'pilgrimstraverse_1286' (Territory 1286).
/// </summary>
public sealed class Pilgrimstraverse1286EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "pilgrimstraverse_1286";
    public const uint MapTerritoryId = 1286u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Pilgrimstraverse1286EncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(-600f, -300f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/DeepDungeon/PilgrimsTraverse/DD60AncestralMaliktender.cs
        var stoneMarch = ActivatePersistentComponent(new OneTwoStoneMarchComponent(this));
        ActivatePersistentComponent(new SpinningNeedlesComponent(this, stoneMarch));
        ActivatePersistentComponent(new SpineshotComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44859u, HazardShape.Rect, 30f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44858u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private sealed class SpineshotComponent : EncounterComponent
    {
        private const uint AidVisual = 44866u;
        private const uint AidSpineshot = 44872u;
        private const float ConeHalfAngleRad = MathF.PI / 6f;

        private bool _active;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _startSec;
        private float _endSec;

        public SpineshotComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidVisual);
            sink.RegisterOwnedActionId(AidSpineshot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidVisual)
                return;

            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSpineshot)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitHazard(HazardSpec.Cone(_originXZ, _facingRad, 60f, ConeHalfAngleRad, _startSec, _endSec, id: AidSpineshot, actionId: AidSpineshot));
            sink.SubmitHazard(HazardSpec.Cone(_originXZ, _facingRad + MathF.PI, 60f, ConeHalfAngleRad, _startSec, _endSec, id: AidSpineshot ^ 1u));
        }
    }

    private sealed class OneTwoStoneMarchComponent : EncounterComponent
    {
        private const uint OidSabotenderAmir = 0x49DFu;
        private const uint AidOneStoneMarch = 44862u;
        private const uint AidTwoStoneMarch = 44863u;
        private const uint AidSmallVisual = 44864u;
        private const uint AidBigVisual = 44865u;
        private const uint AidSmall2 = 44860u;
        private const uint AidBig2 = 44861u;
        private const int MaxEntries = 8;
        private static readonly Vector2 ArenaCenter = new(-600f, -300f);

        private struct CasterRecord
        {
            public ulong EntityId;
            public uint DataId;
            public Vector2 PosXZ;
            public float FacingRad;
        }

        private struct AoeEntry
        {
            public ulong CasterId;
            public bool IsSmall;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly CasterRecord[] _casters = new CasterRecord[MaxEntries];
        private readonly AoeEntry[] _aoes = new AoeEntry[MaxEntries];
        private int _casterCount;
        private int _aoeCount;
        private int _distance;
        private sbyte _cwState; // 0 = unknown, 1 = CW, -1 = CCW
        private float _activationSec;

        public bool HasActiveAoes => _aoeCount > 0;

        public OneTwoStoneMarchComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casters, 0, _casterCount);
            Array.Clear(_aoes, 0, _aoeCount);
            _casterCount = 0;
            _aoeCount = 0;
            _distance = 0;
            _cwState = 0;
            _activationSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSmall2);
            sink.RegisterOwnedActionId(AidBig2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidOneStoneMarch:
                    _distance = 1;
                    break;
                case AidTwoStoneMarch:
                    _distance = 2;
                    break;
                case AidSmallVisual:
                case AidBigVisual:
                    if (_casterCount < MaxEntries)
                    {
                        _casters[_casterCount++] = new CasterRecord
                        {
                            EntityId = caster.EntityId,
                            DataId = caster.DataId,
                            PosXZ = caster.PosXZ,
                            FacingRad = caster.FacingRad
                        };
                        InitIfReady(nowSec);
                    }
                    break;
                case AidSmall2:
                case AidBig2:
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = 0; i < _aoeCount; i++)
                    {
                        if (_aoes[i].CasterId == caster.EntityId)
                        {
                            _aoes[i].OriginXZ = pos;
                            _aoes[i].FacingRad = cast.RotationRad;
                            return;
                        }
                    }
                    break;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x00)
                return;

            switch (mapEffect.State)
            {
                case 0x00020001u:
                    _cwState = 1;
                    break;
                case 0x00200010u:
                    _cwState = -1;
                    break;
                default:
                    return;
            }

            _activationSec = mapEffect.ObservedAtSec + 16.2f;
            InitIfReady(mapEffect.ObservedAtSec);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBig2)
            {
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_aoeCount > 0 && world.NowSec > _activationSec + 3f)
            {
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var e = ref _aoes[i];
                var len = e.IsSmall ? 10f : 30f;
                var hw = e.IsSmall ? 5f : 15f;
                var id = (e.IsSmall ? AidSmall2 : AidBig2) ^ unchecked((uint)e.CasterId);
                sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, len, hw, e.StartSec, e.EndSec, id: id));
            }
        }

        private void InitIfReady(float nowSec)
        {
            if (_casterCount != 8 || _cwState == 0)
                return;

            var isCw = _cwState > 0;
            _aoeCount = 0;
            for (var i = 0; i < 8; i++)
            {
                ref readonly var c = ref _casters[i];
                var predicted = PredictFinalCenterDiscrete(c.PosXZ, isCw, _distance, ArenaCenter);
                var isSmall = c.DataId == OidSabotenderAmir;
                var finalPos = predicted + new Vector2(0f, isSmall ? -5f : -15f);
                _aoes[_aoeCount++] = new AoeEntry
                {
                    CasterId = c.EntityId,
                    IsSmall = isSmall,
                    OriginXZ = finalPos,
                    FacingRad = c.FacingRad,
                    StartSec = nowSec,
                    EndSec = _activationSec
                };
            }
            _casterCount = 0;
            _cwState = 0;
        }

        private static Vector2 PredictFinalCenterDiscrete(Vector2 casterPos, bool isCw, int distance, Vector2 arenaCenter)
        {
            const float tileWidth = 10f;
            var sx = (int)MathF.Round(2f * (casterPos.X - arenaCenter.X) / tileWidth);
            var sz = (int)MathF.Round(2f * (casterPos.Y - arenaCenter.Y) / tileWidth);
            var inner = Math.Abs(sx) == 1 && Math.Abs(sz) == 1;
            var n = inner ? 4 : 12;
            var k = inner ? InnerIndexCw(sx, sz) : OuterIndexCw(sx, sz);
            var k2 = Mod(k + (isCw ? distance : -distance), n);
            var (sx2, sz2) = inner ? InnerCoordCw(k2) : OuterCoordCw(k2);
            const float tileHalfWidth = 5f;
            return new Vector2(arenaCenter.X + (sx2 * tileHalfWidth), arenaCenter.Y + (sz2 * tileHalfWidth));
        }

        private static int Mod(int x, int m) => ((x % m) + m) % m;

        private static int InnerIndexCw(int sx, int sz) => (sx, sz) switch
        {
            (-1, -1) => 0,
            (1, -1) => 1,
            (1, 1) => 2,
            (-1, 1) => 3,
            _ => 0
        };

        private static (int sx, int sz) InnerCoordCw(int idx) => Mod(idx, 4) switch
        {
            0 => (-1, -1),
            1 => (1, -1),
            2 => (1, 1),
            _ => (-1, 1)
        };

        private static int OuterIndexCw(int sx, int sz) => (sx, sz) switch
        {
            (-3, -3) => 0,
            (-1, -3) => 1,
            (1, -3) => 2,
            (3, -3) => 3,
            (3, -1) => 4,
            (3, 1) => 5,
            (3, 3) => 6,
            (1, 3) => 7,
            (-1, 3) => 8,
            (-3, 3) => 9,
            (-3, 1) => 10,
            (-3, -1) => 11,
            _ => 0
        };

        private static (int sx, int sz) OuterCoordCw(int idx) => Mod(idx, 12) switch
        {
            0 => (-3, -3),
            1 => (-1, -3),
            2 => (1, -3),
            3 => (3, -3),
            4 => (3, -1),
            5 => (3, 1),
            6 => (3, 3),
            7 => (1, 3),
            8 => (-1, 3),
            9 => (-3, 3),
            10 => (-3, 1),
            _ => (-3, -1)
        };
    }

    private sealed class SpinningNeedlesComponent : EncounterComponent
    {
        private const uint AidVisualCcw = 44867u;
        private const uint AidVisualCw = 44868u;
        private const uint AidSpinningNeedles = 44909u;
        private const float ConeHalfAngleRad = MathF.PI / 6f;
        private const float StepAngleRad = MathF.PI / 3f;
        private const float IntervalSec = 1.1f;
        private static readonly Vector2 ArenaCenter = new(-600f, -300f);

        private struct Seq
        {
            public bool Active;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float IncrementRad;
            public float NextHitSec;
            public int Remaining;
        }

        private readonly OneTwoStoneMarchComponent _stoneMarch;
        private readonly Seq[] _seqs = new Seq[2];

        public SpinningNeedlesComponent(EncounterModule module, OneTwoStoneMarchComponent stoneMarch) : base(module)
        {
            _stoneMarch = stoneMarch;
        }

        public override void Reset()
        {
            _seqs[0] = default;
            _seqs[1] = default;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSpinningNeedles);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var inc = cast.ActionId switch
            {
                AidVisualCw => -StepAngleRad,
                AidVisualCcw => StepAngleRad,
                _ => 0f
            };
            if (inc == 0f)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var firstHit = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.5f;
            _seqs[0] = new Seq { Active = true, OriginXZ = origin, FacingRad = cast.RotationRad, IncrementRad = inc, NextHitSec = firstHit, Remaining = 10 };
            _seqs[1] = new Seq { Active = true, OriginXZ = origin, FacingRad = cast.RotationRad + MathF.PI, IncrementRad = inc, NextHitSec = firstHit, Remaining = 10 };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSpinningNeedles)
                return;

            for (var i = 0; i < 2; i++)
            {
                if (!_seqs[i].Active)
                    continue;
                if (MathF.Abs(MechanicsMath.AngleDelta(_seqs[i].FacingRad, cast.RotationRad)) > 0.2f)
                    continue;
                _seqs[i].Remaining--;
                if (_seqs[i].Remaining <= 0)
                {
                    _seqs[i].Active = false;
                }
                else
                {
                    _seqs[i].FacingRad = MechanicsMath.NormalizeSignedAngle(_seqs[i].FacingRad + _seqs[i].IncrementRad);
                    _seqs[i].NextHitSec = nowSec + IntervalSec;
                }
                return;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < 2; i++)
            {
                if (_seqs[i].Active && world.NowSec > _seqs[i].NextHitSec + (IntervalSec * 2f))
                    _seqs[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_stoneMarch.HasActiveAoes)
                return;

            var anyActive = false;
            var nextAct = float.MaxValue;
            for (var i = 0; i < 2; i++)
            {
                if (!_seqs[i].Active)
                    continue;
                anyActive = true;
                if (_seqs[i].NextHitSec < nextAct)
                    nextAct = _seqs[i].NextHitSec;

                var angVel = _seqs[i].IncrementRad / IntervalSec;
                sink.SubmitHazard(HazardSpec.Cone(
                    _seqs[i].OriginXZ, _seqs[i].FacingRad, 60f, ConeHalfAngleRad,
                    world.NowSec, _seqs[i].NextHitSec, id: AidSpinningNeedles ^ (uint)i,
                    actionId: AidSpinningNeedles,
                    dangerWeight: 2f, isRotating: true, angularVelocityRadPerSec: angVel, motionRefSec: world.NowSec));
            }

            if (anyActive)
            {
                // Stay close to boss hitbox to rotate safely out of SpinningNeedles cones.
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = ArenaCenter,
                    RadiusYalms = 4f,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = nextAct,
                    DeadbandYalms = 1f,
                    IsMandatory = false
                });
            }
        }
    }
}
