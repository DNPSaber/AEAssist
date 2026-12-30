using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A3nlivingliquid;

/// <summary>
/// Encounter script for Alexander - The Arm of the Father (A3N, Territory 444 / CFC 114).
/// Verified against FFLogs v2 Zone 6 encounter 16 (diff 100) kills and CN Lumina geometry.
/// Strictly isolated from A3S (Savage) and TEA (Ultimate).
/// </summary>
public sealed class A3nlivingliquidEncounterScript : EcsEncounterModule
{
    public const string Key = "a3nlivingliquid";
    public const uint MapTerritoryId = 444u;

    // Playable octagon centered at (58, -63), corroborated by planmap.lgb LVD_maprange_01 cylinder (r=42.4)
    // and FFLogs v2 coordinate envelope X=[37.56, 82.41], Z=[-91.75, -34.26].
    public static readonly Vector2 ArenaCenterXZ = new(58f, -63f);

    // Verified A3N NPC DataIds (FFLogs Zone 6 enc 16 masterData + events)
    public const uint OidLivingLiquid = 0x132Du;    // 4909
    public const uint OidLiquidHand = 0x132Eu;      // 4910
    public const uint OidGearLubricant = 0x132Fu;   // 4911
    public const uint OidPistonLubricant = 0x1330u; // 4912
    public const uint OidHydrateCore = 0x1331u;     // 4913
    public const uint OidHelper = 0x1332u;          // 4914

    // Verified A3N ActionIds (FFLogs Zone 6 enc 16 + Lumina)
    public const uint AidFluidSwingP1 = 4846u;      // 0x12EE instant Cone ER=8 Omen=0
    public const uint AidSplash = 4847u;            // 0x12EF instant raidwide pulse
    public const uint AidProteanWaveBoss = 4848u;   // 0x12F0 3.0s Cone ER=36 Omen=80
    public const uint AidProteanWaveHelper = 4849u; // 0x12F1 3.0s Cone ER=39 Omen=80
    public const uint AidSluiceCastShell = 4850u;   // 0x12F2 3.0s CT=1 ER=0
    public const uint AidSluiceSpread = 4851u;      // 0x12F3 instant Circle ER=5 (HM 26 resolve)
    public const uint AidSluicePuddle = 4852u;      // 0x12F4 3.0s Circle ER=5 Omen=1
    public const uint AidFluidSwingP4 = 4853u;      // 0x12F5 instant Cone ER=8 Omen=0
    public const uint AidValve = 4854u;             // 0x12F6 instant CT=1 ER=0
    public const uint AidCascade = 4855u;           // 0x12F7 4.0s raidwide
    public const uint AidFerrofluidP4 = 4858u;      // 0x12FA 6.0s cast (with HM 48/49 + T38)
    public const uint AidFluidStrikeP2 = 4861u;     // 0x12FD instant Cone ER=10 Omen=0
    public const uint AidFluidStrikeSplit = 4862u;  // 0x12FE instant Cone ER=10 Omen=0 (4909 + 4910)
    public const uint AidWashAway = 4863u;          // 0x12FF 3.0s raidwide + radial knockback
    public const uint AidContamination = 4867u;     // 0x1303 instant CT=1 ER=0
    public const uint AidDrainage = 4868u;          // 0x1304 instant Circle ER=6 (T5 resolve)
    public const uint AidStrongContamination = 4869u; // 0x1305 instant raid pulse
    public const uint AidFerrofluidP3 = 4870u;      // 0x1306 6.0s cast (with HM 48/49 + T38)
    public const uint AidMagnetism = 4871u;         // 0x1307 instant attract start
    public const uint AidStrongMagnetism = 4872u;   // 0x1308 instant attract resolve
    public const uint AidRepel = 4873u;             // 0x1309 instant repel resolve
    public const uint AidGearBurst = 4874u;         // 0x130A instant Gear Lubricant burst
    public const uint AidPistonBurst = 4875u;       // 0x130B instant Piston Lubricant burst
    public const uint AidLubricate = 4878u;         // 0x130E 4.0s CT=1 ER=0

    // Verified A3N non-hazard helper/transition shells (Lumina CT=1 ER=0 + FFLogs)
    public const uint AidFormShellA = 3874u;        // 0x0F22
    public const uint AidFormShellB = 3876u;        // 0x0F24
    public const uint AidFormShellC = 3878u;        // 0x0F26
    public const uint AidCoreShellA = 3880u;        // 0x0F28
    public const uint AidLiquidShift = 3881u;       // 0x0F29
    public const uint AidCoreShellB = 4160u;        // 0x1040

    // Verified A3N Headmarker, Tether & Status IDs (FFLogs Zone 6 enc 16)
    public const uint IconSluice = 26u;             // 0x001A
    public const uint IconMagnetPlus = 48u;         // 0x0030
    public const uint IconMagnetMinus = 49u;        // 0x0031
    public const uint TetherDrainage = 5u;          // 0x0005
    public const uint TetherFerrofluid = 38u;       // 0x0026
    public const uint StatusMagnetPlus = 698u;      // 0x02BA
    public const uint StatusMagnetMinus = 699u;     // 0x02BB

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private static ArenaBoundsSpec BuildOctagonArena() =>
        ArenaBoundsSpec.ConvexPolygon([
            new Vector2(34.5f, -97f),
            new Vector2(81.5f, -97f),
            new Vector2(92f, -86.5f),
            new Vector2(92f, -39.5f),
            new Vector2(81.5f, -29f),
            new Vector2(34.5f, -29f),
            new Vector2(24f, -39.5f),
            new Vector2(24f, -86.5f)
        ]);

    public A3nlivingliquidEncounterScript()
        : base(BuildOctagonArena())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Verified octagon bounds + A3N NPCs (no A3S/TEA IDs)
        b.BaseArena(BuildOctagonArena());
        b.Oid(OidLivingLiquid, 10, isBoss: true);
        b.Oid(OidLiquidHand, 9, isBoss: true);
        b.Oid(OidHydrateCore, 4, isBoss: false);
        b.Oid(OidHelper, 1, isBoss: false);

        // Raidwides (4855 Cascade 4.0s, 4863 Wash Away 3.0s)
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCascade, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidWashAway, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent durations (fixes 4.0s blueprint default -> 3.0s Lumina/FFLogs cast)
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSluicePuddle, HazardShape.Circle, 5f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidProteanWaveBoss, HazardShape.Cone, 39.5f, 0.262f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidProteanWaveHelper, HazardShape.Cone, 39.5f, 0.262f,
            originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));

        // Sluice spread markers (HM 26 -> 4851 exactly +6.0s verified in FFLogs)
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconSluice, 5f, durationSec: 6.0f, clearActionId: AidSluiceSpread));

        // Untelegraphed frontal cleaves (Human P1/P4 + Hand P2/Split)
        ActivatePersistentComponent(new CleaveComponent(
            this, AidFluidSwingP1, HazardShape.Cone, 11.5f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidLivingLiquid]));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidFluidSwingP4, HazardShape.Cone, 11.5f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidLivingLiquid]));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidFluidStrikeP2, HazardShape.Cone, 13.5f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidLivingLiquid]));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidFluidStrikeSplit, HazardShape.Cone, 13.5f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidLivingLiquid, OidLiquidHand]));

        // Wash Away radial knockback (distance 24y conservative heuristic inside 34y octagon radius)
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidWashAway, distanceYalms: 24f, isRadial: true, ignoreImmunity: false, stopAtWall: false));

        // Drainage intercept tether (T5 -> 4868 ER=6 at +8.1s verified)
        ActivatePersistentComponent(new DrainageTetherComponent(this));

        // Ferrofluid polarity tethers (HM 48/49 + Status 698/699 + T38 -> 4858/4870 -> 4873/4871/4872)
        ActivatePersistentComponent(new FerrofluidComponent(this));

        // Tornado phase adds priority (Gear Lubricant & Piston Lubricant)
        ActivatePersistentComponent(new AddsPriorityComponent(
            this, [OidGearLubricant, OidPistonLubricant], priority: 10,
            kind: PriorityTargetKind.FocusAdd, reasonCode: "focus_lubricant"));

        // Verified non-hazard / unavoidable pulse / transition shells
        ActivatePersistentComponent(new A3nOwnershipComponent(this));
    }

    /// <summary>
    /// Handles Drainage tether (T5 -> 4868) regardless of source/target ordering.
    /// Places the 6y danger circle on the tethered player and guides tanks to intercept the midpoint.
    /// </summary>
    private sealed class DrainageTetherComponent : EncounterComponent
    {
        private const int MaxActive = 4;
        private const float DurationSec = 9.0f;
        private const float AoeRadiusYalms = 6.0f;
        private const float UntetherGraceSec = 0.5f;

        private struct Entry
        {
            public ulong BossId;
            public ulong PlayerId;
            public float StartSec;
            public float EndSec;
            public bool IsUntethered;
        }

        private readonly Entry[] _entries = new Entry[MaxActive];
        private int _count;

        public DrainageTetherComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherDrainage);
            sink.RegisterOwnedActionId(AidDrainage);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherDrainage || tether.TargetEntityId == 0UL)
                return;

            var sourceIsNpc = source.DataId == OidLivingLiquid || source.IsHostile;
            var bossId = sourceIsNpc ? source.EntityId : tether.TargetEntityId;
            var playerId = sourceIsNpc ? tether.TargetEntityId : source.EntityId;

            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].BossId == bossId)
                {
                    _entries[i].PlayerId = playerId;
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = nowSec + DurationSec;
                    _entries[i].IsUntethered = false;
                    return;
                }
            }

            if (_count < MaxActive)
            {
                _entries[_count++] = new Entry
                {
                    BossId = bossId,
                    PlayerId = playerId,
                    StartSec = nowSec,
                    EndSec = nowSec + DurationSec
                };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherDrainage)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                var match = _entries[i].BossId == source.EntityId
                    || _entries[i].PlayerId == source.EntityId
                    || _entries[i].BossId == tether.TargetEntityId
                    || _entries[i].PlayerId == tether.TargetEntityId;
                if (!match)
                    continue;

                var lingerEnd = nowSec + UntetherGraceSec;
                if (!_entries[i].IsUntethered || lingerEnd < _entries[i].EndSec)
                    _entries[i].EndSec = MathF.Min(_entries[i].StartSec + DurationSec, lingerEnd);
                _entries[i].IsUntethered = true;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDrainage)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (cast.TargetEntityId == 0UL || _entries[i].PlayerId == cast.TargetEntityId || _entries[i].BossId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].BossId == actor.EntityId || _entries[i].PlayerId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!world.TryFindActor(e.BossId, out var boss) || boss.IsDead
                    || !world.TryFindActor(e.PlayerId, out var player) || player.IsDead)
                    continue;

                var tbMask = world.TryFindPartySlot(e.PlayerId, out var slot)
                    ? PartyBitMask.FromSlot(slot)
                    : PartyBitMask.Empty;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = e.BossId,
                    TargetEntityId = e.PlayerId,
                    TargetPartyMask = tbMask,
                    ActionOrStatusId = AidDrainage,
                    TriggerAtSec = e.EndSec,
                    Severity = 4,
                    HintCode = "drainage_tether"
                });

                if (e.PlayerId != selfId)
                {
                    var hzStart = e.IsUntethered ? world.NowSec : MathF.Max(world.NowSec, e.EndSec - 0.35f);
                    var hz = HazardSpec.Circle(
                        player.PosXZ, AoeRadiusYalms, hzStart, e.EndSec,
                        ownerEntityId: e.PlayerId,
                        id: AidDrainage ^ unchecked((uint)e.PlayerId),
                        dangerWeight: 2f,
                        actionId: AidDrainage);
                    sink.SubmitHazard(in hz);

                    if (world.Player.Role == JobRole.Tank)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = Vector2.Lerp(boss.PosXZ, player.PosXZ, 0.5f),
                            RadiusYalms = 1.5f,
                            Weight = 6f,
                            StartSec = e.StartSec,
                            EndSec = e.EndSec,
                            DeadbandYalms = 1.0f,
                            IsMandatory = true
                        });
                    }
                }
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

    /// <summary>
    /// Handles Ferrofluid magnetic polarity tethers (HM 48/49, Status 698/699, Tether 38).
    /// Same polarity (Repel 4873) asks paired players to stand close;
    /// opposite polarity (Attract 4871/4872) asks paired players to move apart.
    /// </summary>
    private sealed class FerrofluidComponent : EncounterComponent
    {
        private const int MaxPolarities = 8;
        private const int MaxPairs = 4;
        private const float DefaultDurationSec = 6.5f;
        private const float SamePolarityMaxDistYalms = 6.0f;
        private const float OppositePolarityMinDistYalms = 12.0f;

        private struct PolarityEntry
        {
            public ulong EntityId;
            public sbyte Sign; // +1 for plus (HM 48 / Status 698), -1 for minus (HM 49 / Status 699)
            public float ExpirySec;
        }

        private struct PairEntry
        {
            public ulong FirstId;
            public ulong SecondId;
            public float StartSec;
            public float EndSec;
        }

        private readonly PolarityEntry[] _polarities = new PolarityEntry[MaxPolarities];
        private readonly PairEntry[] _pairs = new PairEntry[MaxPairs];
        private int _polarityCount;
        private int _pairCount;

        public FerrofluidComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_polarities, 0, _polarityCount);
            Array.Clear(_pairs, 0, _pairCount);
            _polarityCount = 0;
            _pairCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconMagnetPlus);
            sink.RegisterOwnedHeadmarkerId(IconMagnetMinus);
            sink.RegisterOwnedTetherId(TetherFerrofluid);
            sink.RegisterOwnedActionId(AidFerrofluidP4);
            sink.RegisterOwnedActionId(AidFerrofluidP3);
            sink.RegisterOwnedActionId(AidMagnetism);
            sink.RegisterOwnedActionId(AidStrongMagnetism);
            sink.RegisterOwnedActionId(AidRepel);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (targetEntityId == 0UL)
                return;
            if (iconId == IconMagnetPlus)
                SetPolarity(targetEntityId, 1, nowSec + DefaultDurationSec + 3.0f);
            else if (iconId == IconMagnetMinus)
                SetPolarity(targetEntityId, -1, nowSec + DefaultDurationSec + 3.0f);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == StatusMagnetPlus)
                SetPolarity(actor.EntityId, 1, nowSec + MathF.Max(DefaultDurationSec, status.RemainingSec));
            else if (status.StatusId == StatusMagnetMinus)
                SetPolarity(actor.EntityId, -1, nowSec + MathF.Max(DefaultDurationSec, status.RemainingSec));
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == StatusMagnetPlus || status.StatusId == StatusMagnetMinus)
                RemovePolarity(actor.EntityId);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherFerrofluid || tether.TargetEntityId == 0UL || source.EntityId == tether.TargetEntityId)
                return;

            for (var i = 0; i < _pairCount; i++)
            {
                var match = (_pairs[i].FirstId == source.EntityId && _pairs[i].SecondId == tether.TargetEntityId)
                    || (_pairs[i].FirstId == tether.TargetEntityId && _pairs[i].SecondId == source.EntityId);
                if (match)
                {
                    _pairs[i].StartSec = nowSec;
                    _pairs[i].EndSec = nowSec + DefaultDurationSec;
                    return;
                }
            }

            if (_pairCount < MaxPairs)
            {
                _pairs[_pairCount++] = new PairEntry
                {
                    FirstId = source.EntityId,
                    SecondId = tether.TargetEntityId,
                    StartSec = nowSec,
                    EndSec = nowSec + DefaultDurationSec
                };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherFerrofluid)
                return;

            for (var i = _pairCount - 1; i >= 0; i--)
            {
                var match = _pairs[i].FirstId == source.EntityId
                    || _pairs[i].SecondId == source.EntityId
                    || (tether.TargetEntityId != 0UL && (_pairs[i].FirstId == tether.TargetEntityId || _pairs[i].SecondId == tether.TargetEntityId));
                if (match)
                    RemovePairAt(i);
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFerrofluidP3 && cast.ActionId != AidFerrofluidP4)
                return;

            var castEnd = cast.EndSec > nowSec ? cast.EndSec + 0.6f : nowSec + DefaultDurationSec;
            for (var i = 0; i < _pairCount; i++)
            {
                if (castEnd > _pairs[i].EndSec)
                    _pairs[i].EndSec = castEnd;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            // Keep active across 4871 (initial Magnetism); clear on 4872 (Strong Magnetism) or 4873 (Repel)
            if (cast.ActionId == AidStrongMagnetism || cast.ActionId == AidRepel)
                Reset();
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            RemovePolarity(actor.EntityId);
            for (var i = _pairCount - 1; i >= 0; i--)
            {
                if (_pairs[i].FirstId == actor.EntityId || _pairs[i].SecondId == actor.EntityId)
                    RemovePairAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _pairCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _pairs[i].EndSec + 0.5f)
                    RemovePairAt(i);
            }
            for (var i = _polarityCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _polarities[i].ExpirySec)
                    RemovePolarityAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

            for (var i = 0; i < _pairCount; i++)
            {
                ref readonly var p = ref _pairs[i];
                if (selfId != p.FirstId && selfId != p.SecondId)
                    continue;

                var partnerId = selfId == p.FirstId ? p.SecondId : p.FirstId;
                if (!world.TryFindActor(partnerId, out var partner) || partner.IsDead)
                    continue;

                var selfSign = GetPolarity(selfId);
                var partnerSign = GetPolarity(partnerId);
                if (selfSign == 0 || partnerSign == 0)
                    continue;

                var samePolarity = selfSign == partnerSign;
                var actionId = samePolarity ? AidRepel : AidStrongMagnetism;
                if (samePolarity)
                {
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = 8700u ^ TetherFerrofluid,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = partnerId,
                        AnchorXZ = partner.PosXZ,
                        MinDistanceYalms = 0f,
                        MaxDistanceYalms = SamePolarityMaxDistYalms,
                        StartSec = p.StartSec,
                        EndSec = p.EndSec,
                        Weight = 8f,
                        ActionId = actionId,
                        IsContinuous = false
                    });
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = partner.PosXZ,
                        RadiusYalms = 5.0f,
                        TargetEntityId = partnerId,
                        TargetPartyMask = selfMask,
                        Weight = 8f,
                        StartSec = p.StartSec,
                        EndSec = p.EndSec,
                        IsMandatory = true
                    });
                }
                else
                {
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = 8701u ^ TetherFerrofluid,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = partnerId,
                        AnchorXZ = partner.PosXZ,
                        MinDistanceYalms = OppositePolarityMinDistYalms,
                        StartSec = p.StartSec,
                        EndSec = p.EndSec,
                        Weight = 8f,
                        ActionId = actionId,
                        IsContinuous = false
                    });
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StayOutside,
                        TargetXZ = partner.PosXZ,
                        RadiusYalms = OppositePolarityMinDistYalms,
                        TargetEntityId = partnerId,
                        TargetPartyMask = selfMask,
                        Weight = 8f,
                        StartSec = p.StartSec,
                        EndSec = p.EndSec,
                        IsMandatory = true
                    });
                }
            }
        }

        private void SetPolarity(ulong entityId, sbyte sign, float expirySec)
        {
            for (var i = 0; i < _polarityCount; i++)
            {
                if (_polarities[i].EntityId == entityId)
                {
                    _polarities[i].Sign = sign;
                    _polarities[i].ExpirySec = expirySec;
                    return;
                }
            }
            if (_polarityCount < MaxPolarities)
                _polarities[_polarityCount++] = new PolarityEntry { EntityId = entityId, Sign = sign, ExpirySec = expirySec };
        }

        private sbyte GetPolarity(ulong entityId)
        {
            for (var i = 0; i < _polarityCount; i++)
            {
                if (_polarities[i].EntityId == entityId)
                    return _polarities[i].Sign;
            }
            return 0;
        }

        private void RemovePolarity(ulong entityId)
        {
            for (var i = _polarityCount - 1; i >= 0; i--)
            {
                if (_polarities[i].EntityId == entityId)
                    RemovePolarityAt(i);
            }
        }

        private void RemovePolarityAt(int index)
        {
            var remaining = _polarityCount - index - 1;
            if (remaining > 0)
                Array.Copy(_polarities, index + 1, _polarities, index, remaining);
            _polarities[--_polarityCount] = default;
        }

        private void RemovePairAt(int index)
        {
            var remaining = _pairCount - index - 1;
            if (remaining > 0)
                Array.Copy(_pairs, index + 1, _pairs, index, remaining);
            _pairs[--_pairCount] = default;
        }
    }

    /// <summary>Registers verified A3N non-hazard shells and unavoidable raid/add pulse action IDs.</summary>
    private sealed class A3nOwnershipComponent : EncounterComponent
    {
        public A3nOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSplash);
            sink.RegisterOwnedActionId(AidSluiceCastShell);
            sink.RegisterOwnedActionId(AidValve);
            sink.RegisterOwnedActionId(AidContamination);
            sink.RegisterOwnedActionId(AidStrongContamination);
            sink.RegisterOwnedActionId(AidGearBurst);
            sink.RegisterOwnedActionId(AidPistonBurst);
            sink.RegisterOwnedActionId(AidLubricate);
            sink.RegisterOwnedActionId(AidFormShellA);
            sink.RegisterOwnedActionId(AidFormShellB);
            sink.RegisterOwnedActionId(AidFormShellC);
            sink.RegisterOwnedActionId(AidCoreShellA);
            sink.RegisterOwnedActionId(AidLiquidShift);
            sink.RegisterOwnedActionId(AidCoreShellB);
        }
    }
}
