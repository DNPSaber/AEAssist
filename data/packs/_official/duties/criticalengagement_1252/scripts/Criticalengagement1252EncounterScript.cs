using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1252;

/// <summary>
/// Hand-ported from BossModReborn CFC 1018 / Foray OC South for duty 'criticalengagement_1252' (Territory 1252).
/// </summary>
public sealed partial class Criticalengagement1252EncounterScript : MultiBossEncounterScript
{
    public const string Key = "criticalengagement_1252";
    public const uint MapTerritoryId = 1252u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Criticalengagement1252EncounterScript()
    {
        RegisterBoss(new CE113ScourgeOfMindModule(), [0x46B5u]);
        RegisterBoss(new CE101BlackRegimentModule(), [0x46A7u, 0x46A5u, 0x46A8u, 0x46A6u, 0x46A9u]);
        RegisterBoss(new CE107UnbridledModule(), [0x4703u]);
        RegisterBoss(new CE105CrawlingDeathModule(), [0x46C4u]);
        RegisterBoss(new CE108CalamityBoundModule(), [0x46C9u]);
        RegisterBoss(new CE106TrialByClawModule(), [0x4715u]);
        RegisterBoss(new CE102FromTimesBygoneModule(), [0x469Bu]);
        RegisterBoss(new CE109CompanyOfStoneModule(), [0x471Eu, 0x4720u, 0x471Fu]);
        RegisterBoss(new CE111SharkAttackModule(), [0x4704u]);
        RegisterBoss(new CE114OnTheHuntModule(), [0x46DCu]);
        RegisterBoss(new CE103WithExtremePrejudiceModule(), [0x46E1u]);
        RegisterBoss(new CE104NoiseComplaintModule(), [0x469Eu]);
        RegisterBoss(new CE115CursedConcernModule(), [0x46E7u]);
        RegisterBoss(new CE112EternalWatchModule(), [0x46CCu]);
        RegisterBoss(new CE110FlameOfDuskModule(), [0x46D1u]);
        RegisterBoss(new RoughWatersModule(), [0x4718u]);
        RegisterBoss(new GoldenGuardianModule(), [0x471Au]);
        RegisterBoss(new KingOfTheCrescentModule(), [0x46D7u]);
        RegisterBoss(new TheWingedTerrorModule(), [0x46C1u]);
        RegisterBoss(new AnUnendingDutyModule(), [0x4735u]);
        RegisterBoss(new BrainDrainModule(), [0x4737u]);
        RegisterBoss(new ADelicateBalanceModule(), [0x46B8u]);
        RegisterBoss(new MadMudarchModule(), [0x46BDu]);
        RegisterBoss(new APryingEyeModule(), [0x47DCu]);
        RegisterBoss(new FatalAllureModule(), [0x47DFu]);
        RegisterBoss(new ServingDarknessModule(), [0x4772u]);
        RegisterBoss(new FTB0SanguineRecluseModule(), [0x482Eu]);
        RegisterBoss(new FTB1DemonTabletModule(), [0x470Au]);
        RegisterBoss(new FTB2DeadStarsModule(), [0x4786u, 0x4787u, 0x4788u, 0x478Bu, 0x478Cu, 0x4816u, 0x4817u, 0x4814u, 0x4815u, 0x478Du]);
        RegisterBoss(new FTB3MarbleDragonModule(), [0x3974u]);
        RegisterBoss(new FTB4MagitaurModule(), [0x46E3u]);
    }

    private static Vector2 OcDir(float rad) => new(MathF.Sin(rad), MathF.Cos(rad));

    private static float OcAngleFromDir(Vector2 dir) => MathF.Atan2(dir.X, dir.Y);

    private static bool OcPointInRect(Vector2 point, Vector2 origin, Vector2 dir, float lenFront, float lenBack, float halfWidth)
    {
        var rel = point - origin;
        var ortho = new Vector2(dir.Y, -dir.X);
        var fwd = Vector2.Dot(rel, dir);
        var side = Vector2.Dot(rel, ortho);
        return fwd >= -lenBack && fwd <= lenFront && MathF.Abs(side) <= halfWidth;
    }

    private static float OcRoundRad(float rad, float stepDeg)
    {
        var deg = rad * (180f / MathF.PI);
        return MathF.Round(deg / stepDeg) * stepDeg * (MathF.PI / 180f);
    }

    // -------------------------------------------------------------------------
    // FATE: RoughWaters (0x4718)
    // -------------------------------------------------------------------------
    private sealed class RoughWatersModule : EncounterModule
    {
        public RoughWatersModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/RoughWaters.cs
            var encroaching = ActivatePersistentComponent(new ConcentricAoeComponent(
                this,
                [41777u, 41775u],
                [10f, 0f],
                [40f, 10f],
                intervalSec: 2f));
            ActivatePersistentComponent(new ConcentricAoeComponent(
                this,
                [41774u, 41778u],
                [0f, 10f],
                [10f, 40f],
                intervalSec: 2f));
            ActivatePersistentComponent(new RoughWatersTidelineComponent(this, encroaching));
            ActivatePersistentComponent(new RoughWatersTwinTentacleComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41784u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41786u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class RoughWatersTidelineComponent : EncounterComponent
    {
        private struct RectEntry
        {
            public Vector2 Origin;
            public float FacingRad;
            public float HalfWidth;
            public float ActivationSec;
        }

        private readonly ConcentricAoeComponent _encroaching;
        private readonly RectEntry[] _aoes = new RectEntry[9];
        private int _count;

        public RoughWatersTidelineComponent(EncounterModule module, ConcentricAoeComponent encroaching)
            : base(module)
        {
            _encroaching = encroaching;
        }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(41771u);
            sink.RegisterOwnedActionId(41772u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 41771u)
                return;

            _count = 0;
            var rot = cast.RotationRad;
            var pos = caster.PosXZ;
            var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            var loc = cast.HasLocation ? cast.LocationXZ : pos;
            _aoes[_count++] = new RectEntry { Origin = loc, FacingRad = rot, HalfWidth = 5f, ActivationSec = act };

            var dir1 = OcDir(OcRoundRad(rot + MathF.PI, 1f));
            var dir2 = OcDir(OcRoundRad(rot, 1f));
            var dirOrtho = OcDir(OcRoundRad(rot + MathF.PI * 1.5f, 1f));

            for (var i = 0; i < 4; i++)
            {
                var stepAct = act + 2f + 2f * i;
                var adj = (7.5f + 5f * i) * dirOrtho;
                _aoes[_count++] = new RectEntry
                {
                    Origin = pos - 25f * dir1 + adj,
                    FacingRad = rot + MathF.PI,
                    HalfWidth = 2.5f,
                    ActivationSec = stepAct
                };
                _aoes[_count++] = new RectEntry
                {
                    Origin = pos - 25f * dir2 - adj,
                    FacingRad = rot,
                    HalfWidth = 2.5f,
                    ActivationSec = stepAct
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0 || (cast.ActionId != 41771u && cast.ActionId != 41772u))
                return;

            _count--;
            for (var i = 0; i < _count; i++)
                _aoes[i] = _aoes[i + 1];
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var max = _count == 9
                ? (_encroaching.CurrentStepIndex == 0 ? 1 : 3)
                : (_count > 3 ? 4 : _count);
            for (var i = 0; i < max; i++)
            {
                var a = _aoes[i];
                var isRisky = (max == 4 && i < 2) || (max == 3 && i == 0) || (max == 2 && i < 2);
                if (!isRisky)
                    continue;
                sink.SubmitHazard(HazardSpec.Rect(a.Origin, a.FacingRad, 50f, a.HalfWidth, world.NowSec, a.ActivationSec, id: 417710u + (uint)i, actionId: 41771u));
            }
        }
    }

    private sealed class RoughWatersTwinTentacleComponent : EncounterComponent
    {
        private Vector2 _origin0;
        private float _rot0;
        private float _act0;
        private Vector2 _origin1;
        private float _rot1;
        private float _act1;
        private int _count;

        public RoughWatersTwinTentacleComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(41779u);
            sink.RegisterOwnedActionId(41780u);
            sink.RegisterOwnedActionId(41781u);
            sink.RegisterOwnedActionId(41782u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 41779u && cast.ActionId != 41781u)
                return;

            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var rot = cast.RotationRad;
            var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            _origin0 = loc;
            _rot0 = rot;
            _act0 = act;
            _origin1 = loc - 5f * OcDir(rot);
            _rot1 = rot + MathF.PI;
            _act1 = act + 2.1f;
            _count = 2;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;
            var id = cast.ActionId;
            if (id != 41779u && id != 41780u && id != 41781u && id != 41782u)
                return;

            if (_count == 2)
            {
                _origin0 = _origin1 - 5f * OcDir(_rot1);
                _rot0 = _rot1;
                _act0 = _act1;
                _count = 1;
            }
            else
            {
                _count = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            sink.SubmitHazard(HazardSpec.Cone(_origin0, _rot0, 60f, MathF.PI * 0.5f, world.NowSec, _act0, id: 417790u, actionId: 41779u));
            if (_count > 1)
                sink.SubmitHazard(HazardSpec.Cone(_origin1, _rot1, 60f, MathF.PI * 0.5f, world.NowSec, _act1, id: 417791u, actionId: 41779u));
        }
    }

    // -------------------------------------------------------------------------
    // FATE: GoldenGuardian (0x471A)
    // -------------------------------------------------------------------------
    private sealed class GoldenGuardianModule : EncounterModule
    {
        public GoldenGuardianModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/GoldenGuardian.cs
            ActivatePersistentComponent(new GoldenGuardianErosiveEyeComponent(this));
            ActivatePersistentComponent(new ConcentricAoeComponent(
                this,
                [41797u, 41801u],
                [0f, 10f],
                [10f, 40f],
                intervalSec: 2f));
            ActivatePersistentComponent(new ConcentricAoeComponent(
                this,
                [41800u, 41798u],
                [10f, 0f],
                [40f, 10f],
                intervalSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41805u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41790u, HazardShape.Rect, 45f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41803u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41809u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class GoldenGuardianErosiveEyeComponent : EncounterComponent
    {
        private struct EyeEntry
        {
            public Vector2 Origin;
            public float StartSec;
            public float EndSec;
            public bool Inverted;
        }

        private readonly EyeEntry[] _eyes = new EyeEntry[4];
        private int _count;

        public GoldenGuardianErosiveEyeComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(41792u);
            sink.RegisterOwnedActionId(41793u);
            sink.RegisterOwnedActionId(41794u);
            sink.RegisterOwnedActionId(41795u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            var isNormal = id == 41792u || id == 41793u;
            var isInverted = id == 41794u || id == 41795u;
            if ((!isNormal && !isInverted) || _count >= _eyes.Length)
                return;

            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + (id == 41793u || id == 41795u ? 8f : 5f);
            _eyes[_count++] = new EyeEntry
            {
                Origin = loc,
                StartSec = nowSec,
                EndSec = end,
                Inverted = isInverted
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (_count == 0 || (id != 41792u && id != 41793u && id != 41794u && id != 41795u))
                return;

            _count--;
            for (var i = 0; i < _count; i++)
                _eyes[i] = _eyes[i + 1];
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var eye = _eyes[0];
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Gaze,
                OriginXZ = eye.Origin,
                StartSec = eye.StartSec,
                EndSec = eye.EndSec,
                ExtraParam = eye.Inverted ? 1 : 0,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    // -------------------------------------------------------------------------
    // FATE: KingOfTheCrescent (0x46D7)
    // -------------------------------------------------------------------------
    private sealed class KingOfTheCrescentModule : EncounterModule
    {
        public KingOfTheCrescentModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/KingOfTheCrescent.cs
            ActivatePersistentComponent(new KingOfTheCrescentAirburstComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41387u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41388u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41390u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41391u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class KingOfTheCrescentAirburstComponent : EncounterComponent
    {
        private struct SphereEntry
        {
            public ulong EntityId;
            public Vector2 Origin;
            public float StartSec;
            public float EndSec;
        }

        private readonly SphereEntry[] _spheres = new SphereEntry[16];
        private int _count;

        public KingOfTheCrescentAirburstComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(41386u);

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != 0x46D8u || _count >= _spheres.Length)
                return;

            _spheres[_count++] = new SphereEntry
            {
                EntityId = actor.EntityId,
                Origin = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 9.8f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 41386u)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_spheres[i].EntityId == caster.EntityId)
                {
                    _count--;
                    _spheres[i] = _spheres[_count];
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                var s = _spheres[i];
                sink.SubmitHazard(HazardSpec.Circle(s.Origin, 11f, s.StartSec, s.EndSec, ownerEntityId: s.EntityId, id: 413860u + (uint)i, actionId: 41386u));
            }
        }
    }

    // -------------------------------------------------------------------------
    // FATE: TheWingedTerror (0x46C1)
    // -------------------------------------------------------------------------
    private sealed class TheWingedTerrorModule : EncounterModule
    {
        public TheWingedTerrorModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/TheWingedTerror.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41273u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41274u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    // -------------------------------------------------------------------------
    // FATE: AnUnendingDuty (0x4735)
    // -------------------------------------------------------------------------
    private sealed class AnUnendingDutyModule : EncounterModule
    {
        public AnUnendingDutyModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/AnUnendingDuty.cs
            ActivatePersistentComponent(new ConcentricAoeComponent(
                this,
                [41984u, 41985u, 41986u],
                [0f, 10f, 20f],
                [10f, 20f, 30f],
                intervalSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41976u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41981u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41978u, HazardShape.Cone, 70f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41982u, HazardShape.Cone, 70f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41974u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41980u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41988u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41972u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41992u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    // -------------------------------------------------------------------------
    // FATE: BrainDrain (0x4737)
    // -------------------------------------------------------------------------
    private sealed class BrainDrainModule : EncounterModule
    {
        public BrainDrainModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/BrainDrain.cs
            ActivatePersistentComponent(new BrainDrainTripleFlightCycloneComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42000u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42001u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new Gaze(this, 42003u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42004u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42018u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42007u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class BrainDrainTripleFlightCycloneComponent : EncounterComponent
    {
        private struct StepEntry
        {
            public byte ShapeKind; // 0 = circle(10), 1 = donut(10-20), 2 = rect(40,5,40)
            public Vector2 Origin;
            public float Rot;
            public float EndSec;
        }

        private readonly StepEntry[] _steps = new StepEntry[3];
        private int _count;

        public BrainDrainTripleFlightCycloneComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(42012u);
            sink.RegisterOwnedActionId(42013u);
            sink.RegisterOwnedActionId(42011u);
            sink.RegisterOwnedActionId(42009u);
            sink.RegisterOwnedActionId(42014u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id != 42012u && id != 42009u)
                return;

            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var rot = cast.RotationRad;
            var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            _count = 3;
            if (id == 42012u)
            {
                _steps[0] = new StepEntry { ShapeKind = 1, Origin = loc, Rot = rot, EndSec = act };
                _steps[1] = new StepEntry { ShapeKind = 0, Origin = loc, Rot = rot, EndSec = act + 2.1f };
            }
            else
            {
                _steps[0] = new StepEntry { ShapeKind = 0, Origin = loc, Rot = rot, EndSec = act };
                _steps[1] = new StepEntry { ShapeKind = 1, Origin = loc, Rot = rot, EndSec = act + 2.1f };
            }
            _steps[2] = new StepEntry { ShapeKind = 2, Origin = loc, Rot = rot, EndSec = act + 2.1f };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (_count == 0 || (id != 42012u && id != 42011u && id != 42009u && id != 42013u && id != 42014u))
                return;

            _count--;
            for (var i = 0; i < _count; i++)
                _steps[i] = _steps[i + 1];
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var s = _steps[0];
            var hazard = s.ShapeKind switch
            {
                0 => HazardSpec.Circle(s.Origin, 10f, world.NowSec, s.EndSec, id: 420120u, actionId: 42012u),
                1 => HazardSpec.Donut(s.Origin, 10f, 20f, world.NowSec, s.EndSec, id: 420120u, actionId: 42012u),
                _ => HazardSpec.Rect(s.Origin, s.Rot, 40f, 5f, world.NowSec, s.EndSec, backLengthYalms: 40f, id: 420120u, actionId: 42012u)
            };
            sink.SubmitHazard(in hazard);
        }
    }

    // -------------------------------------------------------------------------
    // FATE: ADelicateBalance (0x46B8)
    // -------------------------------------------------------------------------
    private sealed class ADelicateBalanceModule : EncounterModule
    {
        public ADelicateBalanceModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/ADelicateBalance.cs
            ActivatePersistentComponent(new ADelicateBalancePriorityComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42160u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30344u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30346u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30341u, HazardShape.Rect, 25f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30340u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30351u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30353u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class ADelicateBalancePriorityComponent : EncounterComponent
    {
        public ADelicateBalancePriorityComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (world.HasPrimaryBoss && world.PrimaryBoss.IsAlive)
            {
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = world.PrimaryBoss.EntityId,
                    DataId = 0x46B8u,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 10,
                    ReasonCode = "delicate_balance_boss"
                });
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsAlive || !a.IsHostile || a.DataId == 0x46B8u || a.InCombat)
                    continue;
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = a.EntityId,
                    DataId = a.DataId,
                    Kind = PriorityTargetKind.Forbidden,
                    Priority = 100,
                    ReasonCode = "delicate_balance_ooc"
                });
            }
        }
    }

    // -------------------------------------------------------------------------
    // FATE: MadMudarch / SwornToSoil (0x46BD)
    // -------------------------------------------------------------------------
    private sealed class MadMudarchModule : EncounterModule
    {
        public MadMudarchModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/SwornToSoil.cs
            ActivatePersistentComponent(new MadMudarchRuptureComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29810u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29825u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29807u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29827u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29826u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class MadMudarchRuptureComponent : EncounterComponent
    {
        private struct MudEntry
        {
            public ulong EntityId;
            public Vector2 Origin;
            public float StartSec;
            public float EndSec;
        }

        private readonly MudEntry[] _muds = new MudEntry[8];
        private int _count;

        public MadMudarchRuptureComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(29808u);

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != 4221u || status.ExtraParam != 0x02 || _count >= _muds.Length)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_muds[i].EntityId == actor.EntityId)
                    return;
            }

            _muds[_count++] = new MudEntry
            {
                EntityId = actor.EntityId,
                Origin = actor.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 7.1f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 29808u)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_muds[i].EntityId == caster.EntityId)
                {
                    _count--;
                    _muds[i] = _muds[_count];
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                var m = _muds[i];
                sink.SubmitHazard(HazardSpec.Circle(m.Origin, 16f, m.StartSec, m.EndSec, ownerEntityId: m.EntityId, id: 298080u + (uint)i, actionId: 29808u));
            }
        }
    }

    // -------------------------------------------------------------------------
    // FATE: APryingEye (0x47DC)
    // -------------------------------------------------------------------------
    private sealed class APryingEyeModule : EncounterModule
    {
        public APryingEyeModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/APryingEye.cs
            ActivatePersistentComponent(new APryingEyeSearchComponent(this));
            ActivatePersistentComponent(new Gaze(this, 43043u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43045u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43268u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43044u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class APryingEyeSearchComponent : EncounterComponent
    {
        public APryingEyeSearchComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(43039u);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var act = world.NowSec + 1.1f;
            uint idx = 0u;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsAlive || (a.DataId != 0x47DDu && a.DataId != 0x4818u))
                    continue;

                // Safety margin cone (9y, 120 deg) plus strict Mark of Death cone (6y, 90 deg)
                sink.SubmitHazard(HazardSpec.Cone(a.PosXZ, a.FacingRad, 9f, MathF.PI / 3f, world.NowSec, act,
                    HazardCertainty.DeterministicStatic, ownerEntityId: a.EntityId, id: 430390u + idx * 2u, dangerWeight: 0.7f, actionId: 43039u));
                sink.SubmitHazard(HazardSpec.Cone(a.PosXZ, a.FacingRad, 6f, MathF.PI * 0.25f, world.NowSec, act,
                    HazardCertainty.DeterministicStatic, ownerEntityId: a.EntityId, id: 430391u + idx * 2u, dangerWeight: 1.5f, actionId: 43039u));
                idx++;
            }
        }
    }

    // -------------------------------------------------------------------------
    // FATE: FatalAllure (0x47DF)
    // -------------------------------------------------------------------------
    private sealed class FatalAllureModule : EncounterModule
    {
        public FatalAllureModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/FatalAllure.cs
            ActivatePersistentComponent(new FatalAllurePriorityComponent(this));
            ActivatePersistentComponent(new FatalAllureDarkMistComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43049u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43269u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43046u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class FatalAllurePriorityComponent : EncounterComponent
    {
        public FatalAllurePriorityComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsAlive || !a.IsHostile)
                    continue;
                if (a.DataId == 0x47E0u)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = 0x47E0u,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 20,
                        ReasonCode = "fatal_allure_servant"
                    });
                }
                else if (a.DataId == 0x47DFu)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = 0x47DFu,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "fatal_allure_boss"
                    });
                }
                else if (!a.InCombat)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 100,
                        ReasonCode = "fatal_allure_ooc"
                    });
                }
            }
        }
    }

    private sealed class FatalAllureDarkMistComponent : EncounterComponent
    {
        private bool _active;
        private bool _done;
        private float _doneAtSec;
        private Vector2 _origin;
        private float _startSec;
        private float _endSec;

        public FatalAllureDarkMistComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _done = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(43048u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 43048u)
                return;

            _active = true;
            _done = false;
            _origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 43049u && _active)
            {
                _done = true;
                _doneAtSec = nowSec;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active || !_done)
                return;
            // Guard against delayed effect-result status application (0.7s+ observed in BMR)
            if (world.NowSec - _doneAtSec < 0.8f || world.HasStatus(world.Player.EntityId, 991u))
                return;
            _active = false;
            _done = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var end = _endSec > world.NowSec ? _endSec : world.NowSec + 0.5f;
            sink.SubmitHazard(HazardSpec.Circle(_origin, 25f, _startSec, end, id: 430480u, actionId: 43048u));
        }
    }

    // -------------------------------------------------------------------------
    // FATE: ServingDarkness (0x4772)
    // -------------------------------------------------------------------------
    private sealed class ServingDarknessModule : EncounterModule
    {
        public ServingDarknessModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/ServingDarkness.cs
            ActivatePersistentComponent(new ServingDarknessMenaceChargeComponent(this));
            ActivatePersistentComponent(new ServingDarknessSweepingFollowComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42183u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42178u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42179u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42177u, HazardShape.Cone, 60f, 1.134f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42181u, HazardShape.Cone, 60f, 1.134f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42175u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 42185u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class ServingDarknessMenaceChargeComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _origin;
        private float _startSec;
        private float _endSec;

        public ServingDarknessMenaceChargeComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(42180u);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 42179u)
                return;

            _active = true;
            _origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            _endSec = baseEnd + 5.2f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 42180u)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitHazard(HazardSpec.Circle(_origin, 20f, _startSec, _endSec, id: 421800u, actionId: 42180u));
        }
    }

    private sealed class ServingDarknessSweepingFollowComponent : EncounterComponent
    {
        public ServingDarknessSweepingFollowComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.HasPrimaryBoss || !world.PrimaryBoss.IsCasting || world.PrimaryBoss.CastActionId != 42178u)
                return;

            var target = world.PrimaryBoss.HasCastLocation ? world.PrimaryBoss.CastLocationXZ : world.PrimaryBoss.PosXZ;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = target,
                RadiusYalms = 5f,
                Weight = 5f,
                StartSec = world.NowSec,
                EndSec = world.NowSec + MathF.Max(0.5f, world.PrimaryBoss.CastRemainingSec),
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }
}
