using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TW1d51048;

/// <summary>
/// Generated from BossModReborn CFC 830 for duty 't_w1d5_1048' (Territory 1048).
/// </summary>
public sealed class TW1d51048EncounterScript : MultiBossEncounterScript
{
    public const string Key = "t_w1d5_1048";
    public const uint MapTerritoryId = 1048u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public TW1d51048EncounterScript()
    {
        RegisterBoss(new T04PortaDecumana1Module(), [0x38FBu]);
        RegisterBoss(new T04PortaDecumana2Module(), [0x3900u]);
    }

    private sealed class T04PortaDecumana1Module : EncounterModule
    {
        public T04PortaDecumana1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(-772f, -600f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Trial/T04PortaDecumana/T04PortaDecumana1.cs
            ActivatePersistentComponent(new KnockbackComponent(this, 29003u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            // Explicit Lumina durations and SourceActor origins (all ta=false).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28983u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28997u, HazardShape.Circle, 23f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28980u, HazardShape.Donut, 25f, 12.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29001u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29000u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28981u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28999u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x38FEu], priority: 25, reasonCode: "granite_gaol"));
            ActivatePersistentComponent(new BossInvulnGuardComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 28999u, StatusId = 0u, Severity = 3, HintCode = "geocrush_falloff" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29003u, StatusId = 0u, Severity = 3, HintCode = "vulcan_burst_kb" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29002u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 28996u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 28998u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Flags Ultima Weapon as lower priority while Invincibility (325) or Vortex Barrier (3012) is active.</summary>
        private sealed class BossInvulnGuardComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!world.HasPrimaryBoss)
                    return;
                var bossId = world.PrimaryBoss.EntityId;
                if (world.HasStatus(bossId, 325u) || world.HasStatus(bossId, 3012u))
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Dispel,
                        SourceEntityId = bossId,
                        TargetEntityId = bossId,
                        ActionOrStatusId = 3012u,
                        TriggerAtSec = world.NowSec + 1f,
                        Severity = 2,
                        HintCode = "boss_invuln"
                    });
                }
            }
        }
    }

    private sealed class T04PortaDecumana2Module : EncounterModule
    {
        public T04PortaDecumana2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(-704f, 480f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Trial/T04PortaDecumana/T04PortaDecumana2.cs
            // Explicit Lumina durations and SourceActor origins (all ta=false).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29021u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f, gateWhileCastingActionIds: [29019u]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29020u, HazardShape.Rect, 40f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29019u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 29015u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new AetheroplasmSoakComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 29014u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 62u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 29012u, 6f, suppressHeadmarkerId: 140u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29008u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29009u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29010u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.2f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 29023u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29021u, StatusId = 0u, Severity = 3, HintCode = "explosion_falloff" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29022u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 29024u, StatusId = 0u, Severity = 5, HintCode = "ultima_enrage" },
            ]));
        }

        /// <summary>Guides players to soak rotating Aetheroplasm orbs after Aetheric Boom.</summary>
        private sealed class AetheroplasmSoakComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OrbDataId = 0x3902u;
            private const uint AethericBoomActionId = 29015u;
            private const uint AetheroplasmSoakActionId = 29016u;
            private const float AllyClaimRadiusSq = 2.5f * 2.5f;
            private bool _boomActive;
            private float _boomEndSec;

            public override void Reset() => _boomActive = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AethericBoomActionId);
                sink.RegisterOwnedActionId(AetheroplasmSoakActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AethericBoomActionId)
                    return;
                _boomActive = true;
                _boomEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AethericBoomActionId)
                    _boomActive = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_boomActive && world.NowSec > _boomEndSec + 0.25f)
                    _boomActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_boomActive)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Raidwide,
                        ActionOrStatusId = AethericBoomActionId,
                        TriggerAtSec = _boomEndSec,
                        Severity = 4,
                        HintCode = "soak_orbs_kb"
                    });
                }

                var playerPos = world.Player.PosXZ;
                var selfId = world.Player.EntityId;
                var hasAnyOrb = false;
                var hasUnclaimedOrb = false;
                var bestAnyDistSq = float.PositiveInfinity;
                var bestUnclaimedDistSq = float.PositiveInfinity;
                Vector2 bestAnyPos = default;
                Vector2 bestUnclaimedPos = default;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var orb = ref world.Actors[i];
                    if (orb.DataId != OrbDataId || orb.IsDead || MathF.Abs(orb.FacingRad) <= 0.0175f)
                        continue;

                    hasAnyOrb = true;
                    var orbPos = orb.PosXZ;
                    var distSq = Vector2.DistanceSquared(playerPos, orbPos);
                    if (distSq < bestAnyDistSq)
                    {
                        bestAnyDistSq = distSq;
                        bestAnyPos = orbPos;
                    }

                    var allyNearOrb = false;
                    for (var p = 0; p < world.Party.Length; p++)
                    {
                        ref readonly var ally = ref world.Party[p];
                        if (ally.EntityId == 0UL || ally.EntityId == selfId || ally.IsDead)
                            continue;
                        if (Vector2.DistanceSquared(ally.PosXZ, orbPos) <= AllyClaimRadiusSq)
                        {
                            allyNearOrb = true;
                            break;
                        }
                    }

                    if (!allyNearOrb && distSq < bestUnclaimedDistSq)
                    {
                        hasUnclaimedOrb = true;
                        bestUnclaimedDistSq = distSq;
                        bestUnclaimedPos = orbPos;
                    }
                }

                if (!hasAnyOrb)
                    return;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AetheroplasmSoakActionId,
                    TriggerAtSec = world.NowSec + 1f,
                    Severity = 2,
                    HintCode = "aetheroplasm_soak"
                });

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = hasUnclaimedOrb ? bestUnclaimedPos : bestAnyPos,
                    RadiusYalms = 0.5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 6f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 4f,
                    IsMandatory = true
                });
            }
        }
    }
}
