using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex3endsinger;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 846 for duty 'ex3endsinger' (Territory 998).
/// Backfilled with full Ex3Endsinger mechanics (Planets, Elenchos, TwinsongAporrhoia,
/// DespairUnforgotten, Endsong, Hubris, Eironeia, Telomania, Elegeia).
/// </summary>
public sealed class Ex3endsingerEncounterScript : EcsEncounterModule
{
    public const string Key = "ex3endsinger";
    public const uint MapTerritoryId = 998u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex3endsingerEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex3Endsinger/Ex3Endsinger.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x38BFu, 10, isBoss: true);

        // Raidwides & Enrage
        b.CombatHint(CombatHintKind.Raidwide, actionId: 28663u, statusId: 0u, severity: 3, hintCode: "elegeia");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 29381u, statusId: 0u, severity: 4, hintCode: "telomania_last");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 28722u, statusId: 0u, severity: 5, hintCode: "enrage_aoe");

        // Planets (Elegeia / Fatalism): fiery 30y circle, azure KB 25y, head 20y 180-deg cone
        b.SimpleAoe(28666u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28675u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28668u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Planet visual tells
        b.Action(28664u, 100); // FieryStarVisual
        b.Action(28665u, 101); // AzureStarVisual
        b.Action(28670u, 102); // FatalismFieryStar1
        b.Action(28671u, 103); // FatalismFieryStar2
        b.Action(28672u, 104); // FatalismAzureStar1
        b.Action(28673u, 105); // FatalismAzureStar2

        // Elenchos: center 40x14 (halfWidth 7), sides 40x13x40 (halfWidth 6.5, back 40)
        b.SimpleAoe(28706u, HazardShape.Rect, 40f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28705u, HazardShape.Rect, 40f, 6.5f, 40f, AoeOriginSource.CastLocation, isCharge: false);

        // Twinsong Aporrhoia: center cone 20y 180-deg, NecroticFluid 15y circle, WaveOfNausea 5-15y donut
        b.SimpleAoe(28678u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28689u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28681u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(28682u, HazardShape.Donut, 15f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.Action(28680u, 106); // AporrhoiaUnforgotten

        // Status facts for Twinsong / DespairUnforgotten rewind and echoes
        b.Status(2056u, 110); // RewindTwinsong
        b.Status(2397u, 111); // RewindDespair
        b.Status(2989u, 112); // EchoesOfNausea (donut)
        b.Status(2990u, 113); // EchoesOfBefoulment (spread)
        b.Status(2991u, 114); // EchoesOfFuture (flare)
        b.Status(2992u, 115); // EchoesOfBenevolence (stack)
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Hubris tankbuster (6y circle bait) & Eironeia healer stack (6y circle)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 28717u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new StackWithCastComponent(this, 28720u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));

        // Azure planet knockbacks (25y radial)
        ActivatePersistentComponent(new KnockbackComponent(this, 28667u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 28677u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        // Endsong tethered small heads (15y circle)
        ActivatePersistentComponent(new EndsongTetherComponent(this, 181u, 15f));
        ActivatePersistentComponent(new EndsongTetherComponent(this, 189u, 15f));
    }

    private sealed class EndsongTetherComponent : EncounterComponent
    {
        private const uint AidEndsongAoe = 28700u;

        private readonly uint _tetherId;
        private readonly float _radiusYalms;
        private readonly ulong[] _sources = new ulong[12];
        private readonly float[] _expireAtSec = new float[12];
        private int _count;

        public EndsongTetherComponent(EncounterModule module, uint tetherId, float radiusYalms) : base(module)
        {
            _tetherId = tetherId;
            _radiusYalms = radiusYalms;
        }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(_tetherId);
            sink.RegisterOwnedActionId(AidEndsongAoe);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != _tetherId || source.EntityId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_sources[i] == source.EntityId)
                {
                    _expireAtSec[i] = 0f;
                    return;
                }
            }
            if (_count < _sources.Length)
            {
                _sources[_count] = source.EntityId;
                _expireAtSec[_count] = 0f;
                _count++;
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != _tetherId)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_sources[i] == source.EntityId && _expireAtSec[i] <= 0f)
                    _expireAtSec[i] = nowSec + 0.5f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEndsongAoe)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_sources[i] == caster.EntityId)
                {
                    _count--;
                    _sources[i] = _sources[_count];
                    _expireAtSec[i] = _expireAtSec[_count];
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_expireAtSec[i] > 0f && world.NowSec > _expireAtSec[i])
                {
                    _count--;
                    _sources[i] = _sources[_count];
                    _expireAtSec[i] = _expireAtSec[_count];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                if (!world.TryFindActor(_sources[i], out var src) || src.IsDead)
                    continue;
                var endSec = _expireAtSec[i] > 0f ? MathF.Max(world.NowSec + 0.05f, _expireAtSec[i]) : world.NowSec + 2f;
                sink.SubmitHazard(HazardSpec.Circle(src.PosXZ, _radiusYalms, world.NowSec, endSec, id: _tetherId ^ unchecked((uint)src.EntityId), actionId: AidEndsongAoe));
            }
        }
    }
}
