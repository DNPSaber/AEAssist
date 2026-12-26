using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex6golbez;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 950 for duty 'ex6golbez' (Territory 1141).
/// Backfilled with full Ex6Golbez mechanics (GaleSphere, PhasesOfTheBlade/Shadow, BlackFang,
/// FlamesOfEventide, VoidMeteor, DoubleMeteor, DragonsDescent, Towers, Cauterize, VoidStardust, Eventide).
/// </summary>
public sealed class Ex6golbezEncounterScript : EcsEncounterModule
{
    public const string Key = "ex6golbez";
    public const uint MapTerritoryId = 1141u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex6golbezEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex6Golbez/Ex6Golbez.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f));
        b.Oid(0x3F57u, 10, isBoss: true);

        // Existing verified SimpleAOEs
        b.SimpleAoe(33898u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33894u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33889u, HazardShape.Rect, 15f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34541u, HazardShape.Donut, 22f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34540u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // PhasesOfTheBlade / PhasesOfTheShadow (22y 180-deg cones -> halfAngle pi/2 = 1.571)
        b.SimpleAoe(34523u, HazardShape.Cone, 22f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(34546u, HazardShape.Cone, 22f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34535u, HazardShape.Cone, 22f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(34543u, HazardShape.Cone, 22f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // GaleSphere 4-wave rect AOEs (30x5 -> halfWidth 2.5)
        b.SimpleAoe(33880u, HazardShape.Rect, 30f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(33881u, HazardShape.Rect, 30f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(33882u, HazardShape.Rect, 30f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(33883u, HazardShape.Rect, 30f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // GaleSphere prepare tells (N/E/W/S ghost telegraph)
        b.Action(33871u, 100);
        b.Action(33872u, 101);
        b.Action(33873u, 102);
        b.Action(33874u, 103);

        // VoidStardust exaflare AOEs (6y circle)
        b.SimpleAoe(33958u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33960u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.9f);
        b.SimpleAoe(33962u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // BlackFang raidwide sequence (normal & enrage)
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34586u, statusId: 0u, severity: 4, hintCode: "black_fang_1");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34512u, statusId: 0u, severity: 4, hintCode: "black_fang_2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33908u, statusId: 0u, severity: 4, hintCode: "black_fang_3");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34587u, statusId: 0u, severity: 5, hintCode: "black_fang_enrage_1");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 34715u, statusId: 0u, severity: 5, hintCode: "black_fang_enrage_2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33980u, statusId: 0u, severity: 5, hintCode: "black_fang_enrage_3");

        // Azdaja's Shadow pattern tells & Eventide fall/triad tells
        b.Action(33912u, 104);
        b.Action(33913u, 105);
        b.Action(33920u, 106);
        b.Action(33925u, 107);

        // FlamesOfEventide tankbuster swap status (SID 3573)
        b.CombatHint(CombatHintKind.TankSwap, actionId: 33915u, statusId: 3573u, severity: 5, hintCode: "flames_of_eventide_swap");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Existing verified components
        ActivatePersistentComponent(new StackWithCastComponent(this, 33890u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33885u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33884u, 3f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33942u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33940u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33963u, 3f, isDonutStack: false, donutInnerRadiusYalms: 0f));

        // VoidMeteor multi-hit tankbuster bait (6y circle, icon 344 -> 33969)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 33969u, iconId: 344u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));

        // FlamesOfEventide cleave tankbuster (50x6 -> halfWidth 3, AID 33915)
        ActivatePersistentComponent(new CleaveComponent(this, 33915u, HazardShape.Rect, 50f, 3f, activeOnlyDuringCast: true));

        // DoubleMeteor flare spreads (15y falloff, icon 473 -> 33975 tank / 34700 dps)
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 473u, 15f, durationSec: 11.1f, clearActionId: 33975u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 473u, 15f, durationSec: 11.1f, clearActionId: 34700u));

        // DragonsDescent knockback from marked player (icon 474, AID 33944, 13y ignoreImmunity)
        ActivatePersistentComponent(new DragonsDescentKnockbackComponent(this));

        // DoubleMeteor towers (2-man 33949, 3-man 33950, 4y radius)
        ActivatePersistentComponent(new TowerComponent(this, 33949u, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 2));
        ActivatePersistentComponent(new TowerComponent(this, 33950u, defaultRadiusYalms: 4f, defaultMinSoakers: 3, defaultMaxSoakers: 3));

        // Cauterize bait line from ShadowDragon (tether 17 -> 33954, 50x12 -> halfWidth 6)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 6f, actionId: 33954u, iconId: 0u, tetherId: 17u, isTankBuster: false, defaultDurationSec: 5f));
    }

    private sealed class DragonsDescentKnockbackComponent : EncounterComponent
    {
        private bool _active;
        private ulong _sourceId;
        private float _startSec;
        private float _endSec;

        public DragonsDescentKnockbackComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(474u);
            sink.RegisterOwnedActionId(33944u);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != 474u || targetEntityId == 0UL)
                return;
            _active = true;
            _sourceId = targetEntityId;
            _startSec = nowSec;
            _endSec = nowSec + 8.2f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 33944u)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _sourceId == 0UL || _sourceId == world.Player.EntityId)
                return;
            if (!world.TryFindActor(_sourceId, out var src) || src.IsDead)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = src.PosXZ,
                DistanceYalms = 13f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }
}
