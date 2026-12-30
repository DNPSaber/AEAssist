using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O9nchaos;

/// <summary>
/// Encounter script for Alphascape V1.0 Normal ('o9nchaos', Territory 798, CFC 587).
/// Verified against FFLogs v2 cleared logs (HqzAcVXDtTbKmCfn#1, CWGV68qjYTNdHLcf#4), Lumina sqpack,
/// and planmap.lgb (Rect 100,100 hw=20 hl=20).
/// Clean Omen telegraphs (12627, 12654, 12698-12701) are intentionally left to AutoHazardSensor.
/// </summary>
public sealed class O9nchaosEncounterScript : EcsEncounterModule
{
    public const string Key = "o9nchaos";
    public const uint MapTerritoryId = 798u;

    private const uint OidChaos = 0x2435u;
    private const uint OidDarkCrystal = 0x2436u;
    private const uint OidChaosphereA = 0x2437u;
    private const uint OidChaosphereB = 0x2438u;

    private const uint AidChaoticDispersionTb = 12623u;
    private const uint AidBowelsOfAgony = 12624u;
    private const uint AidLongitudinalShell = 12625u;
    private const uint AidLatitudinalShell = 12626u;
    private const uint AidUmbraSmashProx = 12628u;
    private const uint AidChaosphereSpawnA = 12629u;
    private const uint AidChaosphereSpawnB = 12630u;
    private const uint AidFiendishShellA = 12631u;
    private const uint AidFiendishShellB = 12632u;
    private const uint AidKnockUpShellA = 12633u;
    private const uint AidKnockUpShellB = 12634u;
    private const uint AidBlazeOrbsShellA = 12635u;
    private const uint AidOrbMitigation = 12636u;
    private const uint AidBigBangStack = 12637u;
    private const uint AidBigBangFlare = 12638u;
    private const uint AidKnockUpSmall = 12639u;
    private const uint AidKnockUpLarge = 12640u;
    private const uint AidOrbLineCharge = 12641u;
    private const uint AidOrbResolveA = 12642u;
    private const uint AidOrbResolveB = 12643u;
    private const uint AidOrbResolveC = 12644u;
    private const uint AidBlazeRaidwide = 12645u;
    private const uint AidTsunamiRaidwide = 12646u;
    private const uint AidCycloneRaidwide = 12647u;
    private const uint AidEarthquakeRaidwide = 12648u;
    private const uint AidDeepPainRaidwide = 12649u;
    private const uint AidSoulOfChaosHit = 12650u;
    private const uint AidChaoticFlameSpread = 12651u;
    private const uint AidChaoticWaterDonut = 12652u;
    private const uint AidCycloneKnockback = 12653u;
    private const uint AidEarthquakeKnockback = 13336u;

    private const uint IconBigBangStack = 62u;
    private const uint IconBigBangFlare = 87u;
    private const uint IconChaoticFlameSpread = 96u;
    private const uint IconChaoticWaterDonut = 153u;

    private const uint TetherCrystalCue = 82u;
    private const uint TetherChaosphere = 84u;

    private const uint StatusChaoticWater = 1601u;

    // Non-hazard shells, instant elemental resolves, and manual Mitigation ownership (12636u).
    private static readonly uint[] OwnedShellActionIds =
    [
        AidLongitudinalShell, AidLatitudinalShell, AidUmbraSmashProx,
        AidChaosphereSpawnA, AidChaosphereSpawnB,
        AidFiendishShellA, AidFiendishShellB,
        AidKnockUpShellA, AidKnockUpShellB,
        AidBlazeOrbsShellA, AidOrbMitigation,
        AidOrbResolveA, AidOrbResolveB, AidOrbResolveC,
        AidSoulOfChaosHit,
        12802u, 12803u, 12804u, 12805u, 12821u
    ];

    private static readonly uint[] OwnedTetherIdsList = [TetherCrystalCue, TetherChaosphere];

    public O9nchaosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidChaos, 10, isBoss: true);
        b.Oid(OidDarkCrystal, 11, isBoss: false);
        b.Oid(OidChaosphereA, 12, isBoss: false);
        b.Oid(OidChaosphereB, 13, isBoss: false);

        // Explicit Lumina cast durations (fixes 4.0s default truncation/inflation).
        b.SimpleAoe(AidKnockUpLarge, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.7f);
        b.SimpleAoe(AidKnockUpSmall, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.7f);
        b.SimpleAoe(AidOrbLineCharge, HazardShape.Rect, 20f, 1.5f, 0f, AoeOriginSource.SourceActor, isCharge: true, defaultDurationSec: 3f);
        b.SimpleAoe(AidBowelsOfAgony, HazardShape.Rect, 64.5f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDeepPainRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEarthquakeRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTsunamiRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCycloneRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBlazeRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidOrbMitigation, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidChaoticDispersionTb, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ChaosOwnershipComponent(this, OwnedShellActionIds, OwnedTetherIdsList));
        ActivatePersistentComponent(new KnockbackComponent(this, AidEarthquakeKnockback, 15f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, AidCycloneKnockback, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new ChaosIconBaitComponent(
            this,
            IconChaoticWaterDonut, AidChaoticWaterDonut, StatusChaoticWater,
            IconBigBangFlare, AidBigBangFlare));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconBigBangStack, AidBigBangStack, 6f, durationSec: 6.1f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconChaoticFlameSpread, 5f, durationSec: 5.8f, clearActionId: AidChaoticFlameSpread));
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    /// <summary>
    /// Registers non-hazard shells, instant elemental resolves, manual Mitigation ActionId 12636u,
    /// and NPC tethers 82u/84u so AutoHazardSensor does not emit spurious 2y capsule walls.
    /// </summary>
    private sealed class ChaosOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;
        private readonly uint[] _tetherIds;

        public ChaosOwnershipComponent(EncounterModule module, uint[] actionIds, uint[] tetherIds)
            : base(module)
        {
            _actionIds = actionIds;
            _tetherIds = tetherIds;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
            for (var i = 0; i < _tetherIds.Length; i++)
                sink.RegisterOwnedTetherId(_tetherIds[i]);
        }
    }

    /// <summary>
    /// Zero-allocation handler for Chaotic Water Donut (Icon 153 -> 12652, CT=10 Donut inner=5/outer=10,
    /// previously mis-encoded as a Circle) and Big Bang Flare (Icon 87 -> 12638, Circle 15f, ~6.0s delta).
    /// Clears on anonymous-helper EventCast regardless of caster EntityId.
    /// </summary>
    private sealed class ChaosIconBaitComponent : EncounterComponent
    {
        private const int MaxEntries = 8;
        private const float SnapshotWindowSec = 0.35f;
        private const float SimultaneousClearWindowSec = 0.6f;
        private const float WaterDurationSec = 6.0f;
        private const float WaterInnerRadiusYalms = 5f;
        private const float WaterOuterRadiusYalms = 10f;
        private const float FlareDurationSec = 6.2f;
        private const float FlareRadiusYalms = 15f;

        private enum BaitKind : byte
        {
            WaterDonut = 1,
            FlareCircle = 2
        }

        private struct Entry
        {
            public BaitKind Kind;
            public ulong TargetId;
            public float EndSec;
        }

        private readonly uint _waterIconId;
        private readonly uint _waterResolveId;
        private readonly uint _waterStatusId;
        private readonly uint _flareIconId;
        private readonly uint _flareResolveId;
        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public ChaosIconBaitComponent(
            EncounterModule module,
            uint waterIconId,
            uint waterResolveId,
            uint waterStatusId,
            uint flareIconId,
            uint flareResolveId)
            : base(module)
        {
            _waterIconId = waterIconId;
            _waterResolveId = waterResolveId;
            _waterStatusId = waterStatusId;
            _flareIconId = flareIconId;
            _flareResolveId = flareResolveId;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(_waterIconId);
            sink.RegisterOwnedActionId(_waterResolveId);
            sink.RegisterOwnedHeadmarkerId(_flareIconId);
            sink.RegisterOwnedActionId(_flareResolveId);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (targetEntityId == 0UL)
                return;
            if (iconId == _waterIconId)
                Upsert(BaitKind.WaterDonut, targetEntityId, nowSec + WaterDurationSec);
            else if (iconId == _flareIconId)
                Upsert(BaitKind.FlareCircle, targetEntityId, nowSec + FlareDurationSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            BaitKind kind;
            if (cast.ActionId == _waterResolveId)
                kind = BaitKind.WaterDonut;
            else if (cast.ActionId == _flareResolveId)
                kind = BaitKind.FlareCircle;
            else
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].Kind != kind)
                    continue;
                var matches = cast.TargetEntityId == 0UL
                    || _entries[i].TargetId == cast.TargetEntityId
                    || _entries[i].EndSec <= nowSec + SimultaneousClearWindowSec;
                if (matches)
                    RemoveAt(i);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != _waterStatusId)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].Kind == BaitKind.WaterDonut && _entries[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (e.TargetId == selfId)
                {
                    if (!world.Player.IsDead)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.PersonalDamage,
                            TargetEntityId = selfId,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                            ActionOrStatusId = e.Kind == BaitKind.WaterDonut ? _waterResolveId : _flareResolveId,
                            TriggerAtSec = MathF.Max(world.NowSec, e.EndSec),
                            Severity = 3,
                            HintCode = e.Kind == BaitKind.WaterDonut ? "chaotic_water_donut" : "big_bang_flare"
                        });
                    }
                    continue;
                }

                if (!world.TryFindActor(e.TargetId, out var target) || target.IsDead)
                    continue;

                var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                var resolveId = e.Kind == BaitKind.WaterDonut ? _waterResolveId : _flareResolveId;
                var hazardId = resolveId ^ unchecked((uint)e.TargetId);
                var spec = e.Kind == BaitKind.WaterDonut
                    ? HazardSpec.Donut(target.PosXZ, WaterInnerRadiusYalms, WaterOuterRadiusYalms,
                        startSec, e.EndSec, HazardCertainty.DeterministicStatic, e.TargetId, hazardId, dangerWeight: 2f, actionId: resolveId)
                    : HazardSpec.Circle(target.PosXZ, FlareRadiusYalms,
                        startSec, e.EndSec, HazardCertainty.DeterministicStatic, e.TargetId, hazardId, dangerWeight: 2f, actionId: resolveId);
                sink.SubmitHazard(in spec);
            }
        }

        private void Upsert(BaitKind kind, ulong targetId, float endSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].Kind == kind && _entries[i].TargetId == targetId)
                {
                    _entries[i].EndSec = endSec;
                    return;
                }
            }
            if (_count >= MaxEntries)
                return;
            _entries[_count++] = new Entry
            {
                Kind = kind,
                TargetId = targetId,
                EndSec = endSec
            };
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }
}
