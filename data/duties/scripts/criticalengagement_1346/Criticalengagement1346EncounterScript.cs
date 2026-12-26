using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1346;

/// <summary>
/// Hand-ported Occult Crescent North Horn encounter script for duty 'criticalengagement_1346' (Territory 1346).
/// Covers 15 Critical Engagements, 4 Forked Tower Magic Normal bosses, 4 Extreme bosses, and 13 FATEs (36 modules total).
/// </summary>
public sealed partial class Criticalengagement1346EncounterScript : MultiBossEncounterScript
{
    public const string Key = "criticalengagement_1346";
    public const uint MapTerritoryId = 1346u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Criticalengagement1346EncounterScript()
    {
        RegisterBoss(new CE212ManyMouthstoFeedModule(), [0x4BCAu]);
        RegisterBoss(new CE207DoubleTroubleModule(), [0x4BB8u]);
        RegisterBoss(new CE213QuarriedAwayModule(), [0x4BBEu]);
        RegisterBoss(new CE209ForbiddenFoliosModule(), [0x4BD3u]);
        RegisterBoss(new CE205CursedResurgenceModule(), [0x4C46u]);
        RegisterBoss(new CE210ImbalancedDietModule(), [0x4C4Bu]);
        RegisterBoss(new CE215WebofTerrorModule(), [0x4DFAu]);
        RegisterBoss(new CE201ABeastUnleashedModule(), [0x4C4Fu]);
        RegisterBoss(new CE206DarkArtistryModule(), [0x4BC1u]);
        RegisterBoss(new CE208FamiliarTacticsModule(), [0x4BD9u]);
        RegisterBoss(new CE204AppallingBehaviorModule(), [0x4D8Fu]);
        RegisterBoss(new CE214TinyTerrorModule(), [0x4C6Du]);
        RegisterBoss(new CE211LostontheWindModule(), [0x4BE1u]);
        RegisterBoss(new CE203AheadoftheCompetitionModule(), [0x4BC5u]);
        RegisterBoss(new CE202AcceptNoImitatorsModule(), [0x4C77u]);
        RegisterBoss(new FTMN1TwoHeadedAevisModule(), [0x4C12u, 0x4C13u]);
        RegisterBoss(new FTMN3NecrophobiaModule(), [0x4BE5u]);
        RegisterBoss(new FTMN4IndexModule(), [0x4B5Fu]);
        RegisterBoss(new FTMN2SwordDancerModule(), [0x4D76u]);
        RegisterBoss(new FTME1TwoHeadedAevisModule(), [0x4C19u, 0x4C1Au]);
        RegisterBoss(new FTME2SwordDancerModule(), [0x4D7Eu]);
        RegisterBoss(new FTME3NecrophobiaModule(), [0x4BE7u]);
        RegisterBoss(new FTME4IndexModule(), [0x4B67u]);
        RegisterBoss(new DaylightPotteryModule(), [0x4D8Bu]);
        RegisterBoss(new InAPotOfBotherModule(), [0x4D8Eu]);
        RegisterBoss(new RagingThrallModule(), [0x4C26u]);
        RegisterBoss(new EyeToEyeModule(), [0x4BA7u]);
        RegisterBoss(new RegnantChimeraModule(), [0x4C7Du]);
        RegisterBoss(new WavedAwayModule(), [0x4B1Fu]);
        RegisterBoss(new AllureOfTheOccultModule(), [0x4D56u]);
        RegisterBoss(new InconstantGardenerModule(), [0x4C41u]);
        RegisterBoss(new TerritorialDisputeModule(), [0x4D5Eu]);
        RegisterBoss(new ARottenAffairModule(), [0x4D61u]);
        RegisterBoss(new GaleForceEncounterModule(), [0x4BECu]);
        RegisterBoss(new DemiMedusaModule(), [0x4C6Au]);
        RegisterBoss(new ThunderregnumModule(), [0x4D63u]);
    }

    private struct TimedHazard
    {
        public ulong OwnerId;
        public uint Id;
        public Vector2 OriginXZ;
        public float FacingRad;
        public float Param1;
        public float Param2;
        public float ActivationSec;
    }

    private static void RemoveFirst(TimedHazard[] items, ref int count)
    {
        if (count <= 0)
            return;
        var last = count - 1;
        for (var i = 0; i < last; i++)
            items[i] = items[i + 1];
        count = last;
    }

    private static void RemoveAt(TimedHazard[] items, ref int count, int index)
    {
        var last = count - 1;
        for (var i = index; i < last; i++)
            items[i] = items[i + 1];
        count = last;
    }

    private static void SortByActivation(TimedHazard[] items, int count)
    {
        for (var i = 1; i < count; i++)
        {
            var key = items[i];
            var j = i - 1;
            while (j >= 0 && items[j].ActivationSec > key.ActivationSec)
            {
                items[j + 1] = items[j];
                j--;
            }
            items[j + 1] = key;
        }
    }

    private static HazardSpec DonutSectorHazard(
        Vector2 originXZ,
        float facingRad,
        float innerRadiusYalms,
        float outerRadiusYalms,
        float halfAngleRad,
        float startSec,
        float endSec,
        uint id = 0u,
        float dangerWeight = 1f) =>
        new()
        {
            Id = id,
            Shape = HazardShape.DonutSector,
            Certainty = HazardCertainty.DeterministicStatic,
            OriginXZ = originXZ,
            FacingRad = facingRad,
            Param1 = MathF.Max(0f, outerRadiusYalms),
            Param2 = MathF.Max(0f, innerRadiusYalms),
            Param3 = Math.Clamp(halfAngleRad, 0f, MathF.PI),
            TargetPartyMask = PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = dangerWeight
        };

    private static HazardSpec CapsuleHazard(
        Vector2 startXZ,
        Vector2 endXZ,
        float radiusYalms,
        float startSec,
        float endSec,
        uint id = 0u,
        float dangerWeight = 1f) =>
        new()
        {
            Id = id,
            Shape = HazardShape.Capsule,
            Certainty = HazardCertainty.DeterministicStatic,
            OriginXZ = startXZ,
            SecondaryXZ = endXZ,
            Param1 = MathF.Max(0.1f, radiusYalms),
            TargetPartyMask = PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = dangerWeight
        };

    private static HazardSpec ArcCapsuleHazard(
        Vector2 orbitCenter,
        Vector2 startXZ,
        float radiusYalms,
        float angularLengthRad,
        float startSec,
        float endSec,
        uint id = 0u,
        float dangerWeight = 1f)
    {
        var r0 = startXZ - orbitCenter;
        var dist = r0.Length();
        var endXZ = dist > 0.05f
            ? orbitCenter + MechanicsMath.DirectionFromFacing(MechanicsMath.FacingFromDirection(r0) + angularLengthRad) * dist
            : startXZ;
        return CapsuleHazard(startXZ, endXZ, radiusYalms, startSec, endSec, id, dangerWeight);
    }

    private static Vector2 RotateAround(Vector2 center, Vector2 point, float angleRad)
    {
        var rel = point - center;
        var (s, c) = MathF.SinCos(angleRad);
        return center + new Vector2(c * rel.X - s * rel.Y, s * rel.X + c * rel.Y);
    }

    private static Vector2 ClampToSquare(Vector2 point, Vector2 center, float halfExtent)
    {
        var d = point - center;
        return center + new Vector2(Math.Clamp(d.X, -halfExtent, halfExtent), Math.Clamp(d.Y, -halfExtent, halfExtent));
    }

    private sealed class DaylightPotteryModule : EncounterModule
    {
        public DaylightPotteryModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/DaylightPottery.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50225u, HazardShape.Rect, 25f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50226u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class InAPotOfBotherModule : EncounterModule
    {
        public InAPotOfBotherModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/InAPotOfBother.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50223u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 50221u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 50222u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50221u, HazardShape.Rect, 15f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50222u, HazardShape.Rect, 15f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class RagingThrallModule : EncounterModule
    {
        public RagingThrallModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/RagingThrall.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47611u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48373u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47606u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class EyeToEyeModule : EncounterModule
    {
        public EyeToEyeModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/EyeToEye.cs
            ActivatePersistentComponent(new Gaze(this, 47152u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47149u, HazardShape.Cone, 40f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47151u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new Gaze(this, 47148u, invertLookAt: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47147u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class WavedAwayModule : EncounterModule
    {
        public WavedAwayModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/WavedAway.cs
            ActivatePersistentComponent(new StormWaveComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47385u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, dangerWeight: 1.3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47383u, HazardShape.Rect, 25f, 25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47386u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class StormWaveComponent : EncounterComponent
        {
            private const uint StartId = 47387u;
            private const uint NextId = 47388u;
            private readonly TimedHazard[] _cardinal = new TimedHazard[12];
            private int _cardinalCount;
            private readonly TimedHazard[] _intercard = new TimedHazard[12];
            private int _intercardCount;

            public StormWaveComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _cardinalCount = 0;
                _intercardCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(StartId);
                sink.RegisterOwnedActionId(NextId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != StartId)
                    return;
                var rot = cast.RotationRad;
                var isCard = IsCardinal(rot);
                var arr = isCard ? _cardinal : _intercard;
                ref var cnt = ref (isCard ? ref _cardinalCount : ref _intercardCount);
                if (cnt + 9 > arr.Length)
                    return;

                var pos = caster.PosXZ;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                var loc = cast.HasLocation ? cast.LocationXZ : pos;
                arr[cnt++] = new TimedHazard { OriginXZ = loc, FacingRad = rot, Param1 = 5f, ActivationSec = act, Id = StartId };

                var rot180 = MechanicsMath.NormalizeSignedAngle(rot + MathF.PI);
                var dir1 = MechanicsMath.DirectionFromFacing(rot180);
                var dir2 = MechanicsMath.DirectionFromFacing(rot);
                var dirOrtho = MechanicsMath.DirectionFromFacing(rot180 + 1.5707964f);
                for (var i = 0; i < 4; i++)
                {
                    var t = act + 2f + 2f * i;
                    var off = dirOrtho * (7.5f + 5f * i);
                    arr[cnt++] = new TimedHazard { OriginXZ = pos - 25f * dir1 + off, FacingRad = rot180, Param1 = 2.5f, ActivationSec = t, Id = NextId + (uint)(i * 2) };
                    arr[cnt++] = new TimedHazard { OriginXZ = pos - 25f * dir2 - off, FacingRad = rot, Param1 = 2.5f, ActivationSec = t, Id = NextId + (uint)(i * 2 + 1) };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (StartId or NextId))
                    return;
                if (IsCardinal(cast.RotationRad))
                {
                    if (_cardinalCount > 0)
                        RemoveFirst(_cardinal, ref _cardinalCount);
                }
                else
                {
                    if (_intercardCount > 0)
                        RemoveFirst(_intercard, ref _intercardCount);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                EmitLane(_cardinal, _cardinalCount, world.NowSec, sink, 0u);
                EmitLane(_intercard, _intercardCount, world.NowSec, sink, 100u);
            }

            private static void EmitLane(TimedHazard[] lane, int count, float nowSec, IMechanicSink sink, uint idBias)
            {
                if (count == 0)
                    return;
                var max = count == 9 ? 3 : count > 3 ? 4 : count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref lane[i];
                    var risky = (max == 4 && i < 2) || (max == 3 && i == 0) || (max == 2 && i < 2) || max == 1;
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 50f, a.Param1, nowSec, a.ActivationSec, id: a.Id + idBias, actionId: a.Id == StartId ? StartId : NextId, dangerWeight: risky ? 1.2f : 0.4f);
                    sink.SubmitHazard(in spec);
                }
            }

            private static bool IsCardinal(float rotRad)
            {
                ReadOnlySpan<float> cardinals = [0f, 1.5707964f, MathF.PI, -1.5707964f];
                for (var i = 0; i < 4; i++)
                {
                    if (MathF.Abs(MechanicsMath.AngleDelta(rotRad, cardinals[i])) <= 0.02f)
                        return true;
                }
                return false;
            }
        }
    }

    private sealed class AllureOfTheOccultModule : EncounterModule
    {
        public AllureOfTheOccultModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/AllureOfTheOccult.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48950u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48945u, HazardShape.Cross, 30f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48946u, HazardShape.Cross, 30f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48947u, HazardShape.Cross, 30f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48944u, HazardShape.Cone, 25f, 1.134464f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48952u, HazardShape.Cone, 25f, 1.134464f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class TerritorialDisputeModule : EncounterModule
    {
        public TerritorialDisputeModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/TerritorialDispute.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49757u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49756u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49761u, HazardShape.Cone, 40f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49759u, HazardShape.Rect, 80f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49765u, HazardShape.Cone, 50f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49770u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class ARottenAffairModule : EncounterModule
    {
        public ARottenAffairModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/ARottenAffair.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50121u, HazardShape.Donut, 25f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50120u, HazardShape.Donut, 25f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50118u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50119u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49912u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49913u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49908u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50072u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49907u, HazardShape.Cone, 40f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50071u, HazardShape.Cone, 40f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49915u, HazardShape.Cone, 50f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class GaleForceEncounterModule : EncounterModule
    {
        public GaleForceEncounterModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/GaleForceEncounter.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47588u, HazardShape.Cone, 40f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47583u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [47587u, 47586u, 47585u], [0f, 10f, 20f], [10f, 20f, 30f], intervalSec: 2f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [47594u, 47593u, 47592u], [0f, 10f, 20f], [10f, 20f, 30f], intervalSec: 2f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [47597u, 47596u, 47595u], [0f, 10f, 20f], [10f, 20f, 30f], intervalSec: 2f));
        }
    }

    private sealed class DemiMedusaModule : EncounterModule
    {
        public DemiMedusaModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/ScaleModel.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50598u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48256u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48254u, HazardShape.Cone, 25f, 1.5707964f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48252u, HazardShape.Cone, 60f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48253u, HazardShape.Cone, 60f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class ThunderregnumModule : EncounterModule
    {
        public ThunderregnumModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/Thunderregnum.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49502u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49919u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49920u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49921u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49922u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49923u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49924u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49925u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49926u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49501u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49500u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49494u, HazardShape.Cone, 40f, 1.5707964f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49495u, HazardShape.Cone, 40f, 1.5707964f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }
}
