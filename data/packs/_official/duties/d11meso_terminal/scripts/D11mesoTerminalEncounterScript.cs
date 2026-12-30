using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D11mesoTerminal;

/// <summary>
/// Full BMR-parity encounter script for duty 'd11meso_terminal' (CFC 1028, Territory 1292).
/// </summary>
public sealed class D11mesoTerminalEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d11meso_terminal";
    public const uint MapTerritoryId = 1292u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D11mesoTerminalEncounterScript()
    {
        RegisterBoss(new D111ChirurgeonGeneralModule(), [0x488Fu]);
        RegisterBoss(new D112FourHeadsmenModule(), [0x4891u, 0x4892u, 0x4893u, 0x4890u]);
        RegisterBoss(new D113ImmortalRemainsModule(), [0x48BEu]);
    }

    private sealed class D111ChirurgeonGeneralModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private const ushort ModIdShrinkArena = 10;
        private const short ModPrioShrinkArena = 20;
        private static readonly Vector2 ArenaCenter = new(270f, 12f);

        public D111ChirurgeonGeneralModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 21.5f, 21.5f))
        {
            RegisterComponents();
        }

        internal void SetShrunkArena(in ArenaBoundsSpec bounds)
        {
            SetArenaModifier(ModIdShrinkArena, ModPrioShrinkArena, ArenaModifierOp.ReplaceOuter, in bounds);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, ModIdShrinkArena, ModPrioShrinkArena, ArenaModifierOp.ReplaceOuter, in bounds, float.NaN);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearShrunkArena()
        {
            ClearArenaModifier(ModIdShrinkArena);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(ModIdShrinkArena);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 21.5f, 21.5f));
            b.CombatHint(CombatHintKind.Cleanse, statusId: 2104u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 43799u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43797u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43798u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43807u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D11MesoTerminal/D111ChirurgeonGeneral.cs
            // CN Lumina + FFLogs: 43802u castSec=5.0, CT=12, ta=false (fixes legacy default 4.0s and CastLocation).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43802u, HazardShape.Rect, 40f, 32.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            var sterileSpheres = new SterileSphereComponent(this);
            ActivatePersistentComponent(new D111ArenaChangeComponent(this));
            ActivatePersistentComponent(sterileSpheres);
            ActivatePersistentComponent(new KnockbackComponent(this, 43807u, 24f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }

        private sealed class D111ArenaChangeComponent : EncounterComponent
        {
            private const uint AidMedicineField = 43798u;
            private readonly D111ChirurgeonGeneralModule _script;
            private bool _warningActive;
            private bool _shrunk;
            private float _warnStartSec;
            private float _warnEndSec;

            public D111ArenaChangeComponent(D111ChirurgeonGeneralModule module) : base(module)
            {
                _script = module;
            }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _warningActive = false;
                _shrunk = false;
                _warnStartSec = 0f;
                _warnEndSec = 0f;
                _script.ClearShrunkArena();
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMedicineField && !_shrunk)
                {
                    _warningActive = true;
                    _warnEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.8f;
                    _warnStartSec = MathF.Max(nowSec, _warnEndSec - 0.8f);
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x04 && mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    _warningActive = false;
                    var bounds = ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f);
                    _script.SetShrunkArena(in bounds);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive)
                    return;

                // Four edge strips representing the 21.5 -> 20.0 square border shrink.
                var n = HazardSpec.Rect(new Vector2(270f, -8.75f), 0f, 0.75f, 21.5f, _warnStartSec, _warnEndSec, backLengthYalms: 0.75f, id: 4379801u, actionId: AidMedicineField);
                var s = HazardSpec.Rect(new Vector2(270f, 32.75f), 0f, 0.75f, 21.5f, _warnStartSec, _warnEndSec, backLengthYalms: 0.75f, id: 4379802u, actionId: AidMedicineField);
                var w = HazardSpec.Rect(new Vector2(249.25f, 12f), 0f, 20f, 0.75f, _warnStartSec, _warnEndSec, backLengthYalms: 20f, id: 4379803u, actionId: AidMedicineField);
                var e = HazardSpec.Rect(new Vector2(290.75f, 12f), 0f, 20f, 0.75f, _warnStartSec, _warnEndSec, backLengthYalms: 20f, id: 4379804u, actionId: AidMedicineField);
                sink.SubmitHazard(in n);
                sink.SubmitHazard(in s);
                sink.SubmitHazard(in w);
                sink.SubmitHazard(in e);
            }
        }

        private sealed class SterileSphereComponent : EncounterComponent
        {
            private const uint AidSterileSphereBig = 43805u;
            private const uint AidSterileSphereSmall = 43806u;
            private const uint AidPungentAerosol = 43807u;
            private const int MaxSpheres = 8;

            private struct Sphere
            {
                public Vector2 PosXZ;
                public float Radius;
                public uint Id;
            }

            private readonly Sphere[] _spheres = new Sphere[MaxSpheres];
            private int _count;
            private bool _risky;
            private float _startSec;
            private float _endSec;
            private bool _kbActive;
            private float _kbEndSec;

            public SterileSphereComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _count = 0;
                _risky = false;
                _kbActive = false;
                _startSec = 0f;
                _endSec = 0f;
                _kbEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSterileSphereBig);
                sink.RegisterOwnedActionId(AidSterileSphereSmall);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State != 0x00020001u || _count >= MaxSpheres)
                    return;

                float radius;
                switch (mapEffect.Index)
                {
                    case 0x0B:
                    case 0x0C:
                    case 0x0D:
                    case 0x0E:
                        radius = 15f;
                        break;
                    case 0x0F:
                    case 0x10:
                    case 0x11:
                    case 0x12:
                        radius = 8f;
                        break;
                    default:
                        return;
                }

                Vector2 pos = mapEffect.Index switch
                {
                    0x0B or 0x0F => new Vector2(260f, 2f),
                    0x0C or 0x10 => new Vector2(280f, 2f),
                    0x0D or 0x11 => new Vector2(260f, 22f),
                    _ => new Vector2(280f, 22f),
                };

                _spheres[_count++] = new Sphere
                {
                    PosXZ = pos,
                    Radius = radius,
                    Id = AidSterileSphereSmall ^ ((uint)mapEffect.Index * 2654435761u)
                };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSterileSphereSmall)
                {
                    _risky = true;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
                    _startSec = MathF.Max(nowSec, _endSec - 0.35f);
                }
                else if (cast.ActionId == AidPungentAerosol)
                {
                    _kbActive = true;
                    _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSterileSphereSmall)
                {
                    _count = 0;
                    _risky = false;
                }
                else if (cast.ActionId == AidPungentAerosol)
                {
                    _kbActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                // Ensure spheres are exposed during PungentAerosol so knockback landing avoids them.
                float startSec;
                float endSec;
                float weight;
                if (_risky)
                {
                    startSec = _kbActive ? MathF.Min(_startSec, MathF.Max(world.NowSec, _kbEndSec - 0.35f)) : _startSec;
                    endSec = _kbActive ? MathF.Max(_endSec, _kbEndSec + 0.5f) : _endSec;
                    weight = 1f;
                }
                else if (_kbActive)
                {
                    startSec = MathF.Max(world.NowSec, _kbEndSec - 0.35f);
                    endSec = _kbEndSec + 0.5f;
                    weight = 1f;
                }
                else
                {
                    return;
                }

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var sp = ref _spheres[i];
                    var spec = HazardSpec.Circle(sp.PosXZ, sp.Radius, startSec, endSec, id: sp.Id, dangerWeight: weight, actionId: AidSterileSphereSmall);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D112FourHeadsmenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private const ushort ModIdCellBounds = 10;
        private const short ModPrioCellBounds = 20;
        private const float DegToRad = MathF.PI / 180f;

        private static readonly ArenaBoundsSpec DefaultArenaBounds = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(60f, -258f),
            29.5f,
            22f,
            [
                ArenaCutout.Rect(new Vector2(60f, -235.2f), 8f, 1.25f, 0f),
                ArenaCutout.Rect(new Vector2(29.3f, -258f), 8f, 1.25f, 89.98f * DegToRad)
            ]);

        public D112FourHeadsmenModule()
            : base(DefaultArenaBounds)
        {
            RegisterComponents();
        }

        internal void SetCellArenaBounds(in ArenaBoundsSpec bounds)
        {
            SetArenaModifier(ModIdCellBounds, ModPrioCellBounds, ArenaModifierOp.ReplaceOuter, in bounds);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, ModIdCellBounds, ModPrioCellBounds, ArenaModifierOp.ReplaceOuter, in bounds, float.NaN);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(DefaultArenaBounds);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 43589u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 44856u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Cleanse, statusId: 4594u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 43588u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43579u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D11MesoTerminal/D112FourHeadsmen.cs
            ActivatePersistentComponent(new CellAndPrisonsComponent(this));
            ActivatePersistentComponent(new DismembermentComboComponent(this));
            ActivatePersistentComponent(new RelentlessTormentComponent(this));
            ActivatePersistentComponent(new PealOfJudgmentComponent(this));
        }

        private sealed class CellAndPrisonsComponent : EncounterComponent
        {
            private const uint OidPaleHeadsman = 0x4891u;
            private const uint OidRavenousHeadsman = 0x4892u;
            private const uint OidPestilentHeadsman = 0x4893u;
            private const uint OidBloodyHeadsman = 0x4890u;
            private const uint OidHellmaker = 0x48D2u;

            private const uint SidCellBlockAlpha = 4542u;
            private const uint SidCellBlockBeta = 4543u;
            private const uint SidCellBlockGamma = 4544u;
            private const uint SidCellBlockDelta = 4545u;
            private const uint SidFugitiveFromJustice = 4550u;
            private const uint SidMechanic = 2552u;
            private const uint SidBind = 3457u;

            private const uint TetherCellBlock = 249u;
            private const uint TetherChains = 341u;

            private const int MaxPrisons = 4;
            private const int MaxHellmakerAoes = 4;

            private struct Prison
            {
                public ulong OwnerId;
                public uint OwnerDataId;
                public Vector2 Center;
            }

            private readonly ulong[] _assignedBossEntityId = new ulong[8];
            private readonly uint[] _assignedBossDataId = new uint[8];
            private readonly Prison[] _prisons = new Prison[MaxPrisons];
            private int _prisonCount;
            private ulong _occupiedPrisonOwner;
            private readonly Vector2[] _hellmakerAoes = new Vector2[MaxHellmakerAoes];
            private int _hellmakerAoeCount;

            public CellAndPrisonsComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_assignedBossEntityId, 0, _assignedBossEntityId.Length);
                Array.Clear(_assignedBossDataId, 0, _assignedBossDataId.Length);
                Array.Clear(_assignedPlayerEntity, 0, _assignedPlayerEntity.Length);
                _prisonCount = 0;
                _occupiedPrisonOwner = 0UL;
                _hellmakerAoeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(43581u);
                sink.RegisterOwnedActionId(43582u);
                sink.RegisterOwnedTetherId(TetherCellBlock);
                sink.RegisterOwnedTetherId(TetherChains);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                Vector2 pos;
                switch (mapEffect.Index)
                {
                    case 0x19:
                        pos = new Vector2(42.5f, -258f);
                        break;
                    case 0x1A:
                        pos = new Vector2(77.5f, -258f);
                        break;
                    default:
                        return;
                }

                if (mapEffect.State == 0x00020001u)
                {
                    for (var i = 0; i < _hellmakerAoeCount; i++)
                    {
                        if ((_hellmakerAoes[i] - pos).LengthSquared() < 0.25f)
                            return;
                    }
                    if (_hellmakerAoeCount < MaxHellmakerAoes)
                        _hellmakerAoes[_hellmakerAoeCount++] = pos;
                }
                else if (mapEffect.State == 0x00200004u)
                {
                    for (var i = 0; i < _hellmakerAoeCount; i++)
                    {
                        if ((_hellmakerAoes[i] - pos).LengthSquared() < 0.25f)
                        {
                            _hellmakerAoes[i] = _hellmakerAoes[--_hellmakerAoeCount];
                            return;
                        }
                    }
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherCellBlock && tether.TetherId != TetherChains)
                    return;

                // Record mapping on all matching player slots in Update/Emit via stored target entity id.
                // Since we don't have Party lookup in OnTethered, store by simple hashing or use actor statuses fallback.
                // Use EncounterRunState? No, keep a tiny parallel array of (playerEntityId -> bossEntityId/dataId).
                RecordAssignmentByEntity(tether.TargetEntityId, source.EntityId, source.DataId);
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == 0u || tether.TetherId == TetherChains)
                {
                    if (tether.TargetEntityId != 0UL)
                        ClearAssignmentByEntity(tether.TargetEntityId);
                    else if (source.EntityId != 0UL)
                        ClearAssignmentBySourceOrEntity(source.EntityId);
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidMechanic && status.ExtraParam == 0x394)
                {
                    if (actor.DataId is not (OidBloodyHeadsman or OidPaleHeadsman or OidRavenousHeadsman or OidPestilentHeadsman))
                        return;
                    for (var i = 0; i < _prisonCount; i++)
                    {
                        if (_prisons[i].OwnerId == actor.EntityId)
                            return;
                    }
                    if (_prisonCount < MaxPrisons)
                    {
                        _prisons[_prisonCount++] = new Prison
                        {
                            OwnerId = actor.EntityId,
                            OwnerDataId = actor.DataId,
                            Center = RoundHalf(actor.PosXZ)
                        };
                    }
                    return;
                }

                uint bossDataId = status.StatusId switch
                {
                    SidCellBlockAlpha => OidBloodyHeadsman,
                    SidCellBlockBeta => OidPaleHeadsman,
                    SidCellBlockGamma => OidRavenousHeadsman,
                    SidCellBlockDelta => OidPestilentHeadsman,
                    _ => 0u
                };

                if (bossDataId != 0u)
                    RecordAssignmentByEntity(actor.EntityId, 0UL, bossDataId);
                else if (status.StatusId == SidFugitiveFromJustice)
                    ClearAssignmentByEntity(actor.EntityId);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                // Status removal can omit the parameter, and the headsman may have moved.
                if (status.StatusId != SidMechanic)
                    return;
                for (var i = 0; i < _prisonCount; i++)
                {
                    if (_prisons[i].OwnerId != actor.EntityId)
                        continue;
                    if (_occupiedPrisonOwner == actor.EntityId)
                        _occupiedPrisonOwner = 0UL;
                    _prisons[i] = _prisons[--_prisonCount];
                    return;
                }
            }

            private void RecordAssignmentByEntity(ulong playerEntityId, ulong bossEntityId, uint bossDataId)
            {
                if (playerEntityId == 0UL)
                    return;
                var freeIdx = -1;
                for (var i = 0; i < 8; i++)
                {
                    if (_assignedBossEntityId[i] == playerEntityId)
                    {
                        _assignedBossDataId[i] = bossDataId;
                        _assignedPlayerEntity[i] = bossEntityId;
                        return;
                    }
                    if (freeIdx < 0 && _assignedBossEntityId[i] == 0UL)
                        freeIdx = i;
                }
                if (freeIdx >= 0)
                {
                    _assignedBossEntityId[freeIdx] = playerEntityId;
                    _assignedBossDataId[freeIdx] = bossDataId;
                    _assignedPlayerEntity[freeIdx] = bossEntityId;
                }
            }

            private void ClearAssignmentByEntity(ulong playerEntityId)
            {
                for (var i = 0; i < 8; i++)
                {
                    if (_assignedBossEntityId[i] == playerEntityId)
                    {
                        _assignedBossEntityId[i] = 0UL;
                        _assignedBossDataId[i] = 0u;
                        _assignedPlayerEntity[i] = 0UL;
                        return;
                    }
                }
            }

            private void ClearAssignmentBySourceOrEntity(ulong entityId)
            {
                for (var i = 0; i < 8; i++)
                {
                    if (_assignedBossEntityId[i] == entityId || _assignedPlayerEntity[i] == entityId)
                    {
                        _assignedBossEntityId[i] = 0UL;
                        _assignedBossDataId[i] = 0u;
                        _assignedPlayerEntity[i] = 0UL;
                    }
                }
            }

            private readonly ulong[] _assignedPlayerEntity = new ulong[8];

            private bool TryGetLocalAssignment(ulong localPlayerId, out ulong bossEntityId, out uint bossDataId)
            {
                for (var i = 0; i < 8; i++)
                {
                    if (_assignedBossEntityId[i] == localPlayerId && localPlayerId != 0UL)
                    {
                        bossEntityId = _assignedPlayerEntity[i];
                        bossDataId = _assignedBossDataId[i];
                        return bossDataId != 0u || bossEntityId != 0UL;
                    }
                }
                bossEntityId = 0UL;
                bossDataId = 0u;
                return false;
            }

            public override void Update(in EncounterWorldView world)
            {
                var bounds = ResolveBounds(in world);
                ((D112FourHeadsmenModule)Module).SetCellArenaBounds(in bounds);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var hasAssigned = TryGetLocalAssignment(world.Player.EntityId, out var bossEntityId, out var bossDataId);

                if (!hasAssigned)
                {
                    // Hellmaker cell AOEs only apply when player is no longer chained.
                    for (var i = 0; i < _hellmakerAoeCount; i++)
                    {
                        var spec = HazardSpec.Rect(
                            _hellmakerAoes[i],
                            0f,
                            8f,
                            8f,
                            world.NowSec,
                            world.NowSec + 1.0f,
                            backLengthYalms: 8f,
                            id: 4359900u + (uint)i);
                        sink.SubmitHazard(in spec);
                    }
                }

                // Target priority: nearby alive Hellmaker first, otherwise assigned boss.
                var playerPos = world.Player.PosXZ;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (!actor.IsAlive || !actor.IsTargetable)
                        continue;

                    if (actor.DataId == OidHellmaker && (actor.PosXZ - playerPos).LengthSquared() < 324f)
                    {
                        var prio = new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 2,
                            ReasonCode = "hellmaker"
                        };
                        sink.SubmitPriorityTarget(in prio);
                    }
                    else if (hasAssigned && ((bossEntityId != 0UL && actor.EntityId == bossEntityId) || (bossDataId != 0u && actor.DataId == bossDataId)))
                    {
                        var prio = new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 1,
                            ReasonCode = "assigned_boss"
                        };
                        sink.SubmitPriorityTarget(in prio);
                    }
                }
            }

            private ArenaBoundsSpec ResolveBounds(in EncounterWorldView world)
            {
                if (world.Player.IsAlive && TryGetLocalAssignment(world.Player.EntityId, out var bossEntityId, out var bossDataId))
                {
                    for (var i = 0; i < _prisonCount; i++)
                    {
                        ref readonly var prison = ref _prisons[i];
                        if (bossEntityId != 0UL ? prison.OwnerId != bossEntityId : prison.OwnerDataId != bossDataId)
                            continue;

                        // Chains can cross another cell. Enforce the assigned cell only after landing.
                        var bounds = ArenaBoundsSpec.Circle(prison.Center, 7.8f);
                        if (_occupiedPrisonOwner != prison.OwnerId &&
                            (world.HasStatus(world.Player.EntityId, SidBind) || !bounds.ToArenaBounds().ContainsPlayer(world.Player.PosXZ)))
                            break;

                        _occupiedPrisonOwner = prison.OwnerId;
                        return bounds;
                    }
                }

                _occupiedPrisonOwner = 0UL;
                return DefaultArenaBounds;
            }

            private static Vector2 RoundHalf(Vector2 v) =>
                new(MathF.Round(v.X * 2f) * 0.5f, MathF.Round(v.Y * 2f) * 0.5f);
        }

        private sealed class DismembermentComboComponent : EncounterComponent
        {
            private const uint AidDismemberment = 43587u;
            private const uint AidExecutionWheel = 43596u;
            private const uint AidFlayingFlail = 43592u;
            private const uint AidChoppingBlock = 43595u;
            private const int MaxEntries = 64;

            private struct Entry
            {
                public ulong CasterId;
                public uint ActionId;
                public HazardShape Shape;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Param1;
                public float Param2;
                public float StartSec;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[MaxEntries];
            private int _count;

            public DismembermentComboComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDismemberment);
                sink.RegisterOwnedActionId(AidExecutionWheel);
                sink.RegisterOwnedActionId(AidFlayingFlail);
                sink.RegisterOwnedActionId(AidChoppingBlock);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count >= MaxEntries)
                {
                    for (var i = _count - 1; i >= 0; i--)
                    {
                        if (nowSec > _entries[i].EndSec + 0.5f)
                        {
                            var rem = _count - i - 1;
                            if (rem > 0)
                                Array.Copy(_entries, i + 1, _entries, i, rem);
                            _count--;
                        }
                    }
                    if (_count >= MaxEntries)
                        return;
                }

                HazardShape shape;
                float p1;
                float p2 = 0f;
                switch (cast.ActionId)
                {
                    case AidDismemberment:
                        shape = HazardShape.Rect;
                        p1 = 16f;
                        p2 = 2f;
                        break;
                    case AidExecutionWheel:
                        shape = HazardShape.Donut;
                        p1 = 9f;
                        p2 = 4f;
                        break;
                    case AidFlayingFlail:
                        shape = HazardShape.Circle;
                        p1 = 5f;
                        break;
                    case AidChoppingBlock:
                        shape = HazardShape.Circle;
                        p1 = 6f;
                        break;
                    default:
                        return;
                }

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                _entries[_count++] = new Entry
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    Shape = shape,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    Param1 = p1,
                    Param2 = p2,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == caster.EntityId && _entries[i].ActionId == cast.ActionId)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_entries, i + 1, _entries, i, rem);
                        _count--;
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var minEndSec = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EndSec >= world.NowSec - 0.1f && _entries[i].EndSec < minEndSec)
                        minEndSec = _entries[i].EndSec;
                }
                if (minEndSec == float.MaxValue)
                    return;

                var deadline = minEndSec + 2f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec < world.NowSec - 0.1f || e.EndSec >= deadline)
                        continue;

                    var id = e.ActionId ^ ((uint)(e.CasterId & 0xFFFFUL) << 8);
                    HazardSpec spec = e.Shape switch
                    {
                        HazardShape.Rect => HazardSpec.Rect(e.OriginXZ, e.FacingRad, e.Param1, e.Param2, e.StartSec, e.EndSec, id: id, actionId: e.ActionId),
                        HazardShape.Donut => HazardSpec.Donut(e.OriginXZ, e.Param2, e.Param1, e.StartSec, e.EndSec, id: id, actionId: e.ActionId),
                        _ => HazardSpec.Circle(e.OriginXZ, e.Param1, e.StartSec, e.EndSec, id: id, actionId: e.ActionId)
                    };
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class RelentlessTormentComponent : EncounterComponent
        {
            private const uint AidVisual = 43589u;
            private const uint AidHit = 43590u;

            private bool _active;
            private ulong _casterId;
            private ulong _targetId;
            private int _numCasts;

            public RelentlessTormentComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
                _targetId = 0UL;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidHit);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisual)
                {
                    _active = true;
                    _casterId = caster.EntityId;
                    _targetId = cast.TargetEntityId;
                    _numCasts = 0;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHit && _active)
                {
                    if (++_numCasts >= 3)
                    {
                        _active = false;
                        _numCasts = 0;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;

                if (world.TryFindActor(_targetId, out var target) && target.IsDead)
                {
                    _active = false;
                    return;
                }
                if (world.TryFindActor(_casterId, out var caster) && caster.IsDead)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var hint = new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    Severity = 4,
                    HintCode = "tankbuster_x3",
                    TargetEntityId = _targetId,
                    ActionOrStatusId = AidVisual
                };
                sink.SubmitCombatHint(in hint);
            }
        }

        private sealed class PealOfJudgmentComponent : EncounterComponent
        {
            private const uint OidSwordOfJustice = 0x4894u;
            private const uint OidPaleHeadsman = 0x4891u;
            private const uint OidRavenousHeadsman = 0x4892u;
            private const uint OidPestilentHeadsman = 0x4893u;
            private const uint OidBloodyHeadsman = 0x4890u;
            private const uint AidPealOfJudgment = 43594u;
            private const int MaxLines = 16;
            private const float LineTtlGraceSec = 2.5f;
            private const float SpawnActiveWindowSec = 6.5f;
            private const float CastActivityGraceSec = 2.0f;
            private static readonly Vector2 ArenaCenterXZ = new(60f, -258f);

            private struct Line
            {
                public Vector2 NextPos;
                public Vector2 Advance;
                public float RotationRad;
                public float NextHitSec;
                public int ExplosionsLeft;
                public uint Id;
            }

            private readonly Line[] _lines = new Line[MaxLines];
            private int _lineCount;
            private uint _nextId = 1u;
            private float _activeUntilSec;

            public PealOfJudgmentComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _lineCount = 0;
                _nextId = 1u;
                _activeUntilSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidPealOfJudgment);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidSwordOfJustice || _lineCount >= MaxLines)
                    return;

                if (!IsInsideArena(actor.PosXZ))
                    return;

                _activeUntilSec = MathF.Max(_activeUntilSec, nowSec + SpawnActiveWindowSec);
                var dir = MechanicsMath.DirectionFromFacing(actor.FacingRad);
                _lines[_lineCount++] = new Line
                {
                    NextPos = actor.PosXZ,
                    Advance = dir * 0.24118f,
                    RotationRad = actor.FacingRad,
                    NextHitSec = nowSec + 5.5f,
                    ExplosionsLeft = 51,
                    Id = AidPealOfJudgment ^ (_nextId++ * 2654435761u)
                };
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (_lineCount == 0)
                    return;

                if (actor.DataId != OidPaleHeadsman && actor.DataId != OidRavenousHeadsman &&
                    actor.DataId != OidPestilentHeadsman && actor.DataId != OidBloodyHeadsman)
                    return;

                var pos = actor.PosXZ;
                var isMid = pos.X is > 50f and < 70f;
                for (var i = _lineCount - 1; i >= 0; i--)
                {
                    ref readonly var l = ref _lines[i];
                    if ((l.NextPos - pos).LengthSquared() > 100f)
                        continue;

                    var deg = MathF.Abs(MechanicsMath.NormalizeSignedAngle(l.RotationRad)) * (180f / MathF.PI);
                    var matches = isMid ? MathF.Abs(deg - 90f) < 2f : (deg < 2f || deg > 178f);
                    if (matches)
                        RemoveLineAt(i);
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidSwordOfJustice)
                    return;

                var pos = actor.PosXZ;
                for (var i = 0; i < _lineCount; i++)
                {
                    if ((_lines[i].NextPos - pos).LengthSquared() <= 1f)
                    {
                        RemoveLineAt(i);
                        return;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPealOfJudgment)
                    return;

                _activeUntilSec = MathF.Max(_activeUntilSec, nowSec + CastActivityGraceSec);
                var pos = caster.PosXZ;
                for (var i = 0; i < _lineCount; i++)
                {
                    ref var l = ref _lines[i];
                    if ((l.NextPos - pos).LengthSquared() > 1f)
                        continue;

                    if (l.ExplosionsLeft == 50)
                        l.Advance = MechanicsMath.DirectionFromFacing(caster.FacingRad) * 0.3222f;

                    l.NextPos = pos + l.Advance;
                    l.NextHitSec = nowSec + 0.2f;
                    l.ExplosionsLeft--;
                    if (l.ExplosionsLeft <= 0 || cast.TargetEntityId != 0UL)
                        RemoveLineAt(i);
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _lineCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].NextHitSec + LineTtlGraceSec)
                        RemoveLineAt(i);
                }

                if (_lineCount == 0 && world.NowSec > _activeUntilSec)
                    _activeUntilSec = 0f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var playerPos = world.Player.PosXZ;
                const float maxRelevantDistSq = 256f;

                for (var i = 0; i < _lineCount; i++)
                {
                    ref readonly var l = ref _lines[i];
                    var steps = Math.Min(l.ExplosionsLeft, 12);
                    if (steps <= 0)
                        continue;

                    var sweepEnd = l.NextPos + (l.Advance * (steps - 1));
                    if ((l.NextPos - playerPos).LengthSquared() > maxRelevantDistSq &&
                        (sweepEnd - playerPos).LengthSquared() > maxRelevantDistSq)
                        continue;

                    var advLen = l.Advance.Length();
                    // Coalesce overlapping 2x2 sweep steps into at most 2 exact swept rects (near 0..3, lookahead 4..11).
                    var nearSteps = Math.Min(steps, 4);
                    var nearLen = 2f + ((nearSteps - 1) * advLen);
                    var nearStart = MathF.Max(world.NowSec, l.NextHitSec - 0.35f);
                    var nearEnd = l.NextHitSec + ((nearSteps - 1) * 0.2f);
                    var nearSpec = HazardSpec.Rect(l.NextPos, l.RotationRad, nearLen, 2f, nearStart, nearEnd, id: l.Id ^ 1u, actionId: AidPealOfJudgment);
                    sink.SubmitHazard(in nearSpec);

                    if (steps > 4)
                    {
                        var farCount = steps - 4;
                        var farOrigin = l.NextPos + (l.Advance * 4f);
                        var farLen = 2f + ((farCount - 1) * advLen);
                        var farStart = MathF.Max(world.NowSec, l.NextHitSec + 0.45f);
                        var farEnd = l.NextHitSec + ((steps - 1) * 0.2f);
                        var farSpec = HazardSpec.Rect(farOrigin, l.RotationRad, farLen, 2f, farStart, farEnd, id: l.Id ^ 2u, actionId: AidPealOfJudgment);
                        sink.SubmitHazard(in farSpec);
                    }
                }

                // Only emit SwordOfJustice obstacle rects while the mechanic is actively firing and within arena bounds.
                if (_lineCount == 0 && world.NowSec > _activeUntilSec)
                    return;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != OidSwordOfJustice || !actor.IsAlive || !IsInsideArena(actor.PosXZ))
                        continue;
                    if ((actor.PosXZ - playerPos).LengthSquared() > maxRelevantDistSq)
                        continue;

                    var obs = HazardSpec.Rect(
                        actor.PosXZ,
                        actor.FacingRad,
                        4f,
                        2f,
                        world.NowSec,
                        world.NowSec + 1.0f,
                        id: 43594000u ^ (uint)(actor.EntityId & 0xFFFFUL),
                        dangerWeight: 2f,
                        actionId: AidPealOfJudgment);
                    sink.SubmitHazard(in obs);
                }
            }

            private static bool IsInsideArena(Vector2 posXZ) =>
                MathF.Abs(posXZ.X - ArenaCenterXZ.X) <= 32f && MathF.Abs(posXZ.Y - ArenaCenterXZ.Y) <= 25f;

            private void RemoveLineAt(int index)
            {
                var rem = _lineCount - index - 1;
                if (rem > 0)
                    Array.Copy(_lines, index + 1, _lines, index, rem);
                _lineCount--;
            }
        }
    }

    private sealed class D113ImmortalRemainsModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        // Verified NOT a placeholder: flow.json boss_3_d113immortal_remains defines Rect((0, 320, 0), 20, 20)
        // inside planmap.lgb LVD_Boss3_Base #11812153 ((0, 320, 0), hw=45, hl=45) and LVD_Faith #11956409.
        private static readonly ArenaBoundsSpec BaseArenaBounds = ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f);

        public D113ImmortalRemainsModule()
            : base(BaseArenaBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(BaseArenaBounds);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 43824u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43825u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43819u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D11MesoTerminal/D113ImmortalRemains.cs
            // CN Lumina + FFLogs: 43818u castSec=5.0 CT=2 ta=true; 43810u castSec=5.0 CT=12 ta=false (fixes legacy 4.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43818u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43810u, HazardShape.Rect, 45f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new BombardmentComponent(this));
            ActivatePersistentComponent(new TurmoilComponent(this));
            ActivatePersistentComponent(new KeraunographyComponent(this));
            ActivatePersistentComponent(new KnockbackComponent(this, 43818u, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new LineStackComponent(this, 525u, 43822u, lengthYalms: 60f, halfWidthYalms: 3f, durationSec: 5.2f, castActionId: 0u));
        }

        private sealed class BombardmentComponent : EncounterComponent
        {
            private const uint OidPreservedTerror = 0x48C0u;
            private const uint AidBombardmentSmall = 43811u;
            private const uint AidBombardmentBig = 43812u;
            private const int MaxTerrors = 32;
            private const int MaxAoes = 32;

            private struct TerrorInfo
            {
                public ulong EntityId;
                public Vector2 PosXZ;
            }

            private struct BombAoe
            {
                public ulong CasterId;
                public uint ActionId;
                public bool IsBig;
                public Vector2 PosXZ;
                public float Radius;
                public float EndSec;
                public uint Id;
            }

            private readonly TerrorInfo[] _terrors = new TerrorInfo[MaxTerrors];
            private int _terrorCount;
            private readonly BombAoe[] _aoes = new BombAoe[MaxAoes];
            private int _aoeCount;
            private uint _nextId = 1u;

            public BombardmentComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _terrorCount = 0;
                _aoeCount = 0;
                _nextId = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBombardmentSmall);
                sink.RegisterOwnedActionId(AidBombardmentBig);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (actor.DataId != OidPreservedTerror)
                    return;

                if (timelineId == 0x11D3)
                {
                    for (var i = 0; i < _terrorCount; i++)
                    {
                        if (_terrors[i].EntityId == actor.EntityId)
                            return;
                    }
                    if (_terrorCount < MaxTerrors)
                        _terrors[_terrorCount++] = new TerrorInfo { EntityId = actor.EntityId, PosXZ = actor.PosXZ };
                }
                else
                {
                    RemoveTerror(actor.EntityId);
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidPreservedTerror)
                    RemoveTerror(actor.EntityId);
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidPreservedTerror)
                    RemoveTerror(actor.EntityId);
            }

            public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
            {
                if (_terrorCount <= 6 || yellId < 18705 || yellId > 18708 || _aoeCount >= MaxAoes)
                    return;

                var pos = actor.PosXZ;
                var big = false;
                for (var i = 0; i < _terrorCount; i++)
                {
                    if (_terrors[i].EntityId == actor.EntityId)
                        continue;
                    if ((_terrors[i].PosXZ - pos).LengthSquared() <= 25f)
                    {
                        big = true;
                        break;
                    }
                }

                var deg = MathF.Round(actor.FacingRad * (180f / MathF.PI));
                var roundedRad = deg * (MathF.PI / 180f);
                var loc = big ? pos + (MechanicsMath.DirectionFromFacing(roundedRad) * 3.5f) : pos;
                var endSec = nowSec + 9.9f;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].CasterId == 0UL && _aoes[i].EndSec > nowSec + 0.5f)
                    {
                        endSec = _aoes[i].EndSec;
                        break;
                    }
                }
                var actionId = big ? AidBombardmentBig : AidBombardmentSmall;
                _aoes[_aoeCount++] = new BombAoe
                {
                    CasterId = 0UL,
                    ActionId = actionId,
                    IsBig = big,
                    PosXZ = loc,
                    Radius = big ? 14f : 3f,
                    EndSec = endSec,
                    Id = actionId ^ (_nextId++ * 2654435761u)
                };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBombardmentSmall && cast.ActionId != AidBombardmentBig)
                    return;

                var isBig = cast.ActionId == AidBombardmentBig;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var radius = isBig ? 14f : 3f;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.2f;

                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].CasterId == caster.EntityId)
                    {
                        _aoes[i].ActionId = cast.ActionId;
                        _aoes[i].IsBig = isBig;
                        _aoes[i].PosXZ = pos;
                        _aoes[i].Radius = radius;
                        _aoes[i].EndSec = endSec;
                        return;
                    }
                }

                var bestIdx = -1;
                var bestDistSq = 4f;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].CasterId != 0UL || _aoes[i].IsBig != isBig)
                        continue;
                    var dSq = (_aoes[i].PosXZ - pos).LengthSquared();
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0)
                {
                    _aoes[bestIdx].CasterId = caster.EntityId;
                    _aoes[bestIdx].ActionId = cast.ActionId;
                    _aoes[bestIdx].PosXZ = pos;
                    _aoes[bestIdx].Radius = radius;
                    _aoes[bestIdx].EndSec = endSec;
                    return;
                }

                if (_aoeCount >= MaxAoes)
                    PruneExpired(nowSec);
                if (_aoeCount < MaxAoes)
                {
                    _aoes[_aoeCount++] = new BombAoe
                    {
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        IsBig = isBig,
                        PosXZ = pos,
                        Radius = radius,
                        EndSec = endSec,
                        Id = cast.ActionId ^ (_nextId++ * 2654435761u)
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBombardmentSmall && cast.ActionId != AidBombardmentBig)
                    return;

                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (_aoes[i].CasterId == caster.EntityId && _aoes[i].ActionId == cast.ActionId)
                    {
                        RemoveAoeAt(i);
                        return;
                    }
                }

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var bestIdx = -1;
                var bestDistSq = 4f;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].CasterId != 0UL || _aoes[i].ActionId != cast.ActionId)
                        continue;
                    var dSq = (_aoes[i].PosXZ - pos).LengthSquared();
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
                if (bestIdx >= 0)
                    RemoveAoeAt(bestIdx);
            }

            public override void Update(in EncounterWorldView world) => PruneExpired(world.NowSec);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    var spec = HazardSpec.Circle(a.PosXZ, a.Radius, startSec, a.EndSec, id: a.Id, actionId: a.ActionId);
                    sink.SubmitHazard(in spec);
                }
            }

            private void PruneExpired(float nowSec)
            {
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (nowSec > _aoes[i].EndSec + 1.5f)
                        RemoveAoeAt(i);
                }
            }

            private void RemoveAoeAt(int index)
            {
                _aoes[index] = _aoes[--_aoeCount];
            }

            private void RemoveTerror(ulong entityId)
            {
                for (var i = 0; i < _terrorCount; i++)
                {
                    if (_terrors[i].EntityId == entityId)
                    {
                        _terrors[i] = _terrors[--_terrorCount];
                        return;
                    }
                }
            }
        }

        private sealed class TurmoilComponent : EncounterComponent
        {
            private const uint AidVisualR = 43814u;
            private const uint AidVisualL = 43815u;
            private const uint AidTurmoil = 43816u;

            private bool _active;
            private Vector2 _originXZ;
            private float _endSec;

            public TurmoilComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidTurmoil);

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisualR)
                {
                    _active = true;
                    _originXZ = new Vector2(caster.PosXZ.X - 10f, caster.PosXZ.Y);
                    _endSec = nowSec + 4.4f;
                }
                else if (cast.ActionId == AidVisualL)
                {
                    _active = true;
                    _originXZ = new Vector2(caster.PosXZ.X + 10f, caster.PosXZ.Y);
                    _endSec = nowSec + 4.4f;
                }
                else if (cast.ActionId == AidTurmoil)
                {
                    _active = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
                var spec = HazardSpec.Rect(_originXZ, 0f, 40f, 10f, startSec, _endSec, id: AidTurmoil, actionId: AidTurmoil);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class KeraunographyComponent : EncounterComponent
        {
            private const uint AidVisual = 43813u;
            private const uint AidKeraunography = 45176u;
            private const int MaxAoes = 4;

            private struct RectAoe
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public uint Id;
            }

            private readonly RectAoe[] _aoes = new RectAoe[MaxAoes];
            private int _count;
            private uint _nextId = 1u;

            public KeraunographyComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _count = 0;
                _nextId = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidKeraunography);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisual && _count < MaxAoes)
                {
                    var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 3f;
                    _aoes[_count++] = new RectAoe
                    {
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = endSec,
                        Id = AidKeraunography ^ (_nextId++ * 2654435761u)
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidKeraunography)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 60f, 10f, startSec, a.EndSec, id: a.Id, actionId: AidKeraunography);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }
}
