using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D25stonevigilhard;

/// <summary>
/// Encounter script for 'd25stonevigilhard' (Stone Vigil Hard, Territory 365, CFC 25).
/// Strictly isolated from normal Stone Vigil (d10stone_vigil, Territory 1042, CFC 11).
/// </summary>
public sealed class D25stonevigilhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d25stonevigilhard";
    public const uint MapTerritoryId = 365u;

    // Boss & add DataIds (BMR D25StoneVigilHard, CFC 25).
    public const uint OidGorynich = 0xBB6u;
    public const uint OidVigilHeir = 0xBB7u;

    public const uint OidCucaFera = 0xBB8u;
    public const uint OidCucaAdd1 = 0xBB9u;
    public const uint OidCucaAdd2 = 0xBBAu;
    public const uint OidBertha = 0xC1Bu;

    public const uint OidGiruveganaus = 0xBBFu;
    public const uint OidGiruveganausClone = 0xBC0u;

    // Boss 1 (Gorynich) ActionIds.
    public const uint AidRake = 2293u;
    public const uint AidTheLionsBreath = 2294u;
    public const uint AidSwinge = 2295u;
    public const uint AidAgonyAoe = 2297u;

    // Boss 2 (Cuca Fera) ActionIds & StatusIds.
    public const uint AidHardStomp = 2299u;
    public const uint AidDiamondback = 2300u;
    public const uint AidWhipstream = 2302u;
    public const uint AidWhipstreamEnd = 2303u;
    public const uint AidCannonballRicochet = 2304u;
    public const uint AidElectricVelitation = 2305u;
    public const uint AidTailChase = 2306u;
    public const uint SidInvincibility = 325u;
    public const uint SidDiamondback = 529u;

    // Boss 3 (Giruveganaus) ActionIds.
    public const uint AidRipperClaw = 2310u;
    public const uint AidFireball = 2311u;
    public const uint AidHeatBreath = 2312u;
    public const uint AidTailSmash = 2313u;
    public const uint AidWildCharge = 2314u;
    public const uint AidBloodboil = 2315u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D25stonevigilhardEncounterScript()
    {
        RegisterBoss(new D251GorynichModule(), [OidGorynich]);
        RegisterBoss(new D252CucaFeraModule(), [OidCucaFera]);
        RegisterBoss(new D253GiruveganausModule(), [OidGiruveganaus]);
    }

    private sealed class D251GorynichModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(-86.5f, -11.5f), new(-44.5f, -11.5f), new(-44.5f, 14.5f),
            new(-37.5f, 16.5f), new(-37.5f, 29f), new(-41.5f, 34f),
            new(-80f, 34.5f), new(-83f, 33.5f), new(-86.5f, 28.5f)
        ];

        public D251GorynichModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([ArenaVertices])))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D25StoneVigilHard/D251Gorynich.cs cross-checked with CN Lumina and planmap.lgb MR 4559078.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidAgonyAoe, HazardShape.Circle, 15f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidSwinge, HazardShape.Cone, 45.3f, 0.524f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTheLionsBreath, HazardShape.Cone, 11.3f, 1.047f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidRake, StatusId = 0u, Severity = 4, HintCode = "tankbuster" }
            ]));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidVigilHeir], priority: 10));
        }
    }

    private sealed class D252CucaFeraModule : EncounterModule
    {
        public D252CucaFeraModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0.15f, -248.25f), 22.5f, 22.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D25StoneVigilHard/D252CucaFera.cs cross-checked with CN Lumina and planmap.lgb MR 4559094.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTailChase, HazardShape.Circle, 4f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidElectricVelitation, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = AidDiamondback, StatusId = 0u, Severity = 3, HintCode = "mitigation" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidHardStomp, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidCucaAdd1, OidCucaAdd2], priority: 10));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, SidInvincibility, "invincible_status"));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, SidDiamondback, "diamondback"));
            ActivatePersistentComponent(new CucaFeraWhipstreamAndRicochetComponent(this));
        }

        /// <summary>
        /// Tracks Whipstream (2302/2303) via Cuca Fera ModelState 4/8, Cannonball Ricochet (2304) around Bertha cannons
        /// while Diamondback (529) or Invincibility (325) is active, and manually registers Mitigation ActionId 2300.
        /// </summary>
        private sealed class CucaFeraWhipstreamAndRicochetComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _whipActive;
            private ulong _whipBossId;
            private Vector2 _whipPos;
            private float _whipEndSec;

            public override void Reset()
            {
                _whipActive = false;
                _whipBossId = 0UL;
                _whipPos = Vector2.Zero;
                _whipEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDiamondback);
                sink.RegisterOwnedActionId(AidWhipstream);
                sink.RegisterOwnedActionId(AidWhipstreamEnd);
                sink.RegisterOwnedActionId(AidCannonballRicochet);
            }

            public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
            {
                if (actor.DataId != OidCucaFera)
                    return;

                if (newState is 4 or 8)
                {
                    if (!_whipActive)
                    {
                        _whipActive = true;
                        _whipBossId = actor.EntityId;
                        _whipPos = actor.PosXZ;
                        _whipEndSec = nowSec + (newState == 4 ? 3.0f : 0.1f);
                    }
                }
                else
                {
                    _whipActive = false;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWhipstreamEnd)
                    _whipActive = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_whipActive && world.TryFindActor(_whipBossId, out var boss))
                    _whipPos = boss.PosXZ;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_whipActive)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        _whipPos,
                        8f,
                        world.NowSec,
                        MathF.Max(world.NowSec + 0.1f, _whipEndSec),
                        ownerEntityId: _whipBossId,
                        id: AidWhipstream,
                        actionId: AidWhipstream));
                }

                var reflecting = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId == OidCucaFera
                        && !actor.IsDead
                        && (world.HasStatus(actor.EntityId, SidDiamondback) || world.HasStatus(actor.EntityId, SidInvincibility)))
                    {
                        reflecting = true;
                        break;
                    }
                }

                if (!reflecting)
                    return;

                Span<Vector2> seen = stackalloc Vector2[4];
                var seenCount = 0;
                for (var i = 0; i < world.Actors.Length && seenCount < 4; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != OidBertha || actor.IsDead)
                        continue;

                    var duplicate = false;
                    for (var j = 0; j < seenCount; j++)
                    {
                        if (Vector2.DistanceSquared(seen[j], actor.PosXZ) < 1f)
                        {
                            duplicate = true;
                            break;
                        }
                    }

                    if (duplicate)
                        continue;

                    seen[seenCount] = actor.PosXZ;
                    sink.SubmitHazard(HazardSpec.Circle(
                        actor.PosXZ,
                        5f,
                        world.NowSec,
                        world.NowSec + 1.0f,
                        ownerEntityId: actor.EntityId,
                        id: AidCannonballRicochet + (uint)seenCount,
                        actionId: AidCannonballRicochet));
                    seenCount++;
                }
            }
        }
    }

    private sealed class D253GiruveganausModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(-144f, -79f), new(-112f, -79f), new(-105f, -72f), new(-105f, -39.5f),
            new(-112f, -32.5f), new(-144f, -32.5f), new(-151f, -40f), new(-151f, -72f)
        ];

        public D253GiruveganausModule()
            : base(ArenaBoundsSpec.ConvexPolygon(ArenaVertices))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D25StoneVigilHard/D253Giruveganaus.cs cross-checked with CN Lumina and planmap.lgb MR 4721273.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidWildCharge, HazardShape.Rect, 20f, 4f, originSource: AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTailSmash, HazardShape.Cone, 15.4f, 0.785f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
            // CN Lumina Action 2311 reports cast100ms=35 (3.5s); BMR comment notes 3.2s.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidFireball, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidRipperClaw, HazardShape.Cone, 8.4f, 0.785f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.2f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = AidBloodboil, StatusId = 0u, Severity = 3, HintCode = "mitigation" }
            ]));
            ActivatePersistentComponent(new CleaveComponent(this, AidHeatBreath, HazardShape.Cone, 11.4f, 0.785f, activeOnlyDuringCast: false, enemyOids: [OidGiruveganaus, OidGiruveganausClone], originAtTarget: false));
            ActivatePersistentComponent(new GiruveganausMitigationOwnershipComponent(this));
        }

        /// <summary>Manually registers Mitigation ActionId Bloodboil (2315).</summary>
        private sealed class GiruveganausMitigationOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidBloodboil);
        }
    }
}
