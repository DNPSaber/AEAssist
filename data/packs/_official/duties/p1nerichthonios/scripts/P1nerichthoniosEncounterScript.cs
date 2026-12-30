using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P1nerichthonios;

/// <summary>
/// Encounter script for Asphodelos: The First Circle Normal (p1nerichthonios, CFC 808, Territory 1002).
/// Covers Gaoler's Flail / Aetherflail (28066/28067 + shell ownership 26073/26074/26079/26080),
/// Pitiless Flail line bait (26085 + headmarker 1), True Holy stack (26087 + headmarker 62),
/// Heavy Hand tankbuster (26099 + headmarker 218), Intemperance fire/ice quadrants (26096/26097/27845/27846
/// with statuses 2739/2740 and 2y center seam cross), and raidwide hints (26089/26090/26100).
/// </summary>
public sealed class P1nerichthoniosEncounterScript : EcsEncounterModule
{
    public const string Key = "p1nerichthonios";
    public const uint MapTerritoryId = 1002u;

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtent = 20f;

    internal const uint OidBoss = 0x3521u; // 13601 Erichthonios (Normal)

    // Verified from FFLogs 73jqRnpmgAt4VG9L#1 + jxVL3MJfmdH1Ra6q#2 + Lumina CN.
    internal const uint AidFlailShellLeft = 26073u;
    internal const uint AidFlailShellRight = 26074u;
    internal const uint AidAetherflailShellA = 26079u;
    internal const uint AidAetherflailShellB = 26080u;
    internal const uint AidPitilessFlail = 26085u;
    internal const uint AidTrueHolyShell = 26086u;
    internal const uint AidTrueHoly = 26087u;
    internal const uint AidShiningCells = 26089u;
    internal const uint AidSlamShut = 26090u;
    internal const uint AidIntemperance = 26094u;
    internal const uint AidIntemperateTorment = 26095u;
    internal const uint AidHotSpellFast = 26096u;
    internal const uint AidColdSpellFast = 26097u;
    internal const uint AidPainfulFlux = 26098u;
    internal const uint AidHeavyHand = 26099u;
    internal const uint AidWardersWrath = 26100u;
    internal const uint AidHotSpell = 27845u;
    internal const uint AidColdSpell = 27846u;
    internal const uint AidPitilessFlailLock = 27925u;
    internal const uint AidGaolersFlailA = 28066u;
    internal const uint AidGaolersFlailB = 28067u;

    internal const uint IconPitilessFlail = 1u;   // 0x0001 line bait on 26085
    internal const uint IconTrueHoly = 62u;       // 0x003E party stack on 26087
    internal const uint IconHeavyHand = 218u;     // 0x00DA tankbuster on 26099

    internal const uint SidColdSpell = 2739u;
    internal const uint SidHotSpell = 2740u;

    private const float HalfPi = MathF.PI * 0.5f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P1nerichthoniosEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent));
        b.Oid(OidBoss, 10, isBoss: true);

        // No-Omen ER=60 raidwides.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidWardersWrath, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidShiningCells, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSlamShut, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Use explicit SimpleAoeComponent so defaultDurationSec matches the real 8.7s cast (b.SimpleAoe defaults to 4.0s).
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidGaolersFlailA, HazardShape.Cone, 60f, HalfPi, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.7f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidGaolersFlailB, HazardShape.Cone, 60f, HalfPi, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.7f));
        ActivatePersistentComponent(new FlailShellOwnershipComponent(this));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: AidPitilessFlail, iconId: IconPitilessFlail, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.5f));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconTrueHoly, AidTrueHoly, 6f, durationSec: 5.4f));
        ActivatePersistentComponent(new HeavyHandTankbusterComponent(this));
        ActivatePersistentComponent(new IntemperanceComponent(this));
    }

    /// <summary>
    /// Claims boss visual shell casts (26073/26074/26079/26080, 26086, 27925) so AutoHazardSensor
    /// does not emit duplicate or conflicting telegraphs alongside the authoritative helper casts.
    /// </summary>
    private sealed class FlailShellOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlailShellLeft);
            sink.RegisterOwnedActionId(AidFlailShellRight);
            sink.RegisterOwnedActionId(AidAetherflailShellA);
            sink.RegisterOwnedActionId(AidAetherflailShellB);
            sink.RegisterOwnedActionId(AidTrueHolyShell);
            sink.RegisterOwnedActionId(AidPitilessFlailLock);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink) { }
    }

    /// <summary>
    /// Tracks Heavy Hand tankbuster (26099 + headmarker 218). Claims marker 218 so AutoHazardSensor
    /// does not draw a fake 5y dodge circle on the main tank.
    /// </summary>
    private sealed class HeavyHandTankbusterComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float DefaultDurationSec = 5.2f;

        private bool _active;
        private ulong _sourceId;
        private ulong _targetId;
        private float _endSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _targetId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHeavyHand);
            sink.RegisterOwnedHeadmarkerId(IconHeavyHand);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconHeavyHand || targetEntityId == 0UL)
                return;

            _active = true;
            _sourceId = actor.EntityId == targetEntityId || !actor.IsHostile ? 0UL : actor.EntityId;
            _targetId = targetEntityId;
            _endSec = nowSec + DefaultDurationSec;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHeavyHand)
                return;

            _active = true;
            _sourceId = caster.EntityId;
            if (cast.TargetEntityId != 0UL)
                _targetId = cast.TargetEntityId;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeavyHand)
                _active = false;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeavyHand)
                _active = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeavyHand)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            if (world.NowSec > _endSec + 0.15f)
            {
                _active = false;
                return;
            }

            if (_sourceId == 0UL && world.HasPrimaryBoss && world.PrimaryBoss.IsAlive && world.PrimaryBoss.EntityId != _targetId)
                _sourceId = world.PrimaryBoss.EntityId;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var targetMask = _targetId != 0UL && world.TryFindPartySlot(_targetId, out var slot)
                ? PartyBitMask.FromSlot(slot)
                : PartyBitMask.Empty;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                SourceEntityId = _sourceId,
                TargetEntityId = _targetId,
                TargetPartyMask = targetMask,
                ActionOrStatusId = AidHeavyHand,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = "heavy_hand_tb"
            });
        }
    }

    /// <summary>
    /// Tracks Intemperance quadrant fire/ice casts (26096/26097 fast 1.5s, 27845/27846 4.0s, ER=19 XA=19).
    /// Same-element tiles as the local player's debuff (2739 Cold / 2740 Hot) are emitted as lethal
    /// hazards along with the 1y half-width center cross seam derived from quadrant centers (+-10.5, +-10.5).
    /// Opposite-element tiles remain safe so the solver moves smoothly into a matching soak quadrant.
    /// </summary>
    private sealed class IntemperanceComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxTiles = 8;
        private const float TileHalfExtent = 9.5f;
        private const float SeamHalfWidth = 1.0f;
        private const float SnapshotWindowSec = 0.35f;

        private struct TileCast
        {
            public ulong CasterId;
            public uint ActionId;
            public bool IsHot;
            public Vector2 CenterXZ;
            public float EndSec;
        }

        private readonly TileCast[] _tiles = new TileCast[MaxTiles];
        private int _count;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_tiles, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidIntemperance);
            sink.RegisterOwnedActionId(AidIntemperateTorment);
            sink.RegisterOwnedActionId(AidHotSpellFast);
            sink.RegisterOwnedActionId(AidColdSpellFast);
            sink.RegisterOwnedActionId(AidPainfulFlux);
            sink.RegisterOwnedActionId(AidHotSpell);
            sink.RegisterOwnedActionId(AidColdSpell);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!TryClassifyTile(cast.ActionId, out var isHot, out var defaultDur))
                return;

            if (_count >= MaxTiles)
                return;

            var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultDur;
            _tiles[_count++] = new TileCast
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                IsHot = isHot,
                CenterXZ = center,
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            RemoveTile(caster.EntityId, cast.ActionId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            RemoveTile(caster.EntityId, cast.ActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            RemoveTile(caster.EntityId, cast.ActionId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _tiles[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var hasCold = world.HasStatus(world.Player.EntityId, SidColdSpell);
            var hasHot = world.HasStatus(world.Player.EntityId, SidHotSpell);
            var earliestEnd = float.PositiveInfinity;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _tiles[i];
                if (t.EndSec < earliestEnd)
                    earliestEnd = t.EndSec;

                var isDangerous = (hasCold && !t.IsHot)
                    || (hasHot && t.IsHot)
                    || (!hasCold && !hasHot);

                if (!isDangerous)
                    continue;

                var startSec = MathF.Max(world.NowSec, t.EndSec - SnapshotWindowSec);
                var spec = HazardSpec.Rect(
                    t.CenterXZ,
                    facingRad: 0f,
                    lengthYalms: TileHalfExtent,
                    halfWidthYalms: TileHalfExtent,
                    startSec: startSec,
                    endSec: t.EndSec,
                    backLengthYalms: TileHalfExtent,
                    certainty: HazardCertainty.DeterministicStatic,
                    ownerEntityId: t.CasterId,
                    id: t.ActionId ^ (uint)(i * 2654435761u),
                    dangerWeight: 6f,
                    actionId: t.ActionId);
                sink.SubmitHazard(in spec);
            }

            if (float.IsFinite(earliestEnd))
            {
                var seamStart = MathF.Max(world.NowSec, earliestEnd - SnapshotWindowSec);
                var seam = HazardSpec.Cross(
                    ArenaCenterXZ,
                    facingRad: 0f,
                    lengthYalms: ArenaHalfExtent,
                    halfWidthYalms: SeamHalfWidth,
                    startSec: seamStart,
                    endSec: earliestEnd,
                    certainty: HazardCertainty.DeterministicStatic,
                    id: AidPainfulFlux,
                    dangerWeight: 6f,
                    actionId: AidPainfulFlux);
                sink.SubmitHazard(in seam);
            }
        }

        private static bool TryClassifyTile(uint actionId, out bool isHot, out float defaultDurationSec)
        {
            switch (actionId)
            {
                case AidHotSpellFast:
                    isHot = true;
                    defaultDurationSec = 1.5f;
                    return true;
                case AidColdSpellFast:
                    isHot = false;
                    defaultDurationSec = 1.5f;
                    return true;
                case AidHotSpell:
                    isHot = true;
                    defaultDurationSec = 4.0f;
                    return true;
                case AidColdSpell:
                    isHot = false;
                    defaultDurationSec = 4.0f;
                    return true;
                default:
                    isHot = false;
                    defaultDurationSec = 0f;
                    return false;
            }
        }

        private void RemoveTile(ulong casterId, uint actionId)
        {
            if (actionId != AidHotSpellFast && actionId != AidColdSpellFast && actionId != AidHotSpell && actionId != AidColdSpell)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_tiles[i].CasterId == casterId && _tiles[i].ActionId == actionId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_tiles, index + 1, _tiles, index, remaining);
            _tiles[--_count] = default;
        }
    }
}
