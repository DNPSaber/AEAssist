using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex72;

/// <summary>
/// Recollection (Extreme) / Ex4Zelenia (ex72, Territory 1271, CFC 1031).
/// Self-contained zero-allocation encounter script covering floor rose tiles,
/// donut arena changes, Shock, EscelonsFall, StockBreak, Blessed Barricade,
/// rotating AlexandrianThunderII, AlexandrianThunderIV, Emblazon, DonutSectorTowers,
/// ThornyVine, AlexandrianBanishIII, and ValorousAscension.
/// </summary>
public sealed class Ex72EncounterScript : EcsEncounterModule
{
    public const string Key = "ex72";
    public const uint MapTerritoryId = 1271u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 16f;
    private const float DegToRad = MathF.PI / 180f;
    private const float SnapshotWindowSec = 0.35f;

    // -------------------------------------------------------------------------
    // Object IDs (Ex4ZeleniaEnums.cs)
    // -------------------------------------------------------------------------
    public const uint OidBoss = 0x47C6u;
    public const uint OidZeleniasShade = 0x47CAu;
    public const uint OidRosebloodDrop1 = 0x485Bu;
    public const uint OidRosebloodDrop2 = 0x47C2u;
    public const uint OidBriarThorn = 0x47C7u;

    // -------------------------------------------------------------------------
    // Action IDs (Ex4ZeleniaEnums.cs)
    // -------------------------------------------------------------------------
    public const uint AidThornedCatharsis = 43166u;
    public const uint AidSpecterOfTheLostVisual = 43167u;
    public const uint AidSpecterOfTheLost = 43168u;
    public const uint AidShock = 43169u;
    public const uint AidShockCircleLock = 43170u;
    public const uint AidShock1 = 43171u;
    public const uint AidShock2 = 43172u;
    public const uint AidShock3 = 43173u;
    public const uint AidShock4 = 43174u;
    public const uint AidShock5 = 43175u;
    public const uint AidShock6 = 43176u;
    public const uint AidShockDonutLock = 43177u;
    public const uint AidShockDonut1 = 43178u;
    public const uint AidShockDonut2 = 43179u;
    public const uint AidExplosion1 = 43226u;
    public const uint AidExplosion2 = 43068u;
    public const uint AidExplosionDonutSectorTower = 43201u;
    public const uint AidEscelonsFallVisual1 = 43181u;
    public const uint AidEscelonsFallVisual2 = 43182u;
    public const uint AidEscelonsFall = 43183u;
    public const uint AidPowerBreak1 = 43184u;
    public const uint AidPowerBreak2 = 43185u;
    public const uint AidSpearpointPush1 = 43187u;
    public const uint AidSpearpointPush2 = 43188u;
    public const uint AidBlessedBarricade = 43189u;
    public const uint AidRosebloodPulse = 43190u;
    public const uint AidPerfumedQuietusVisual = 43191u;
    public const uint AidPerfumedQuietus1 = 43213u;
    public const uint AidPerfumedQuietusEnrage = 43214u;
    public const uint AidQueensCrusadeBloom1 = 43193u;
    public const uint AidQueensCrusadeBloom2 = 43540u;
    public const uint AidQueensCrusadeBloom3 = 43541u;
    public const uint AidQueensCrusadeBloom4 = 43542u;
    public const uint AidQueensCrusade = 43194u;
    public const uint AidEmblazonVisual = 43195u;
    public const uint AidEmblazon = 43040u;
    public const uint AidAlexandrianThunderIIVisual = 43198u;
    public const uint AidAlexandrianThunderIIFirst = 43199u;
    public const uint AidAlexandrianThunderIIRepeat = 43064u;
    public const uint AidAlexandrianThunderIIIVisual = 43235u;
    public const uint AidAlexandrianThunderIIISpread = 43236u;
    public const uint AidAlexandrianThunderIIIAoe = 43238u;
    public const uint AidAlexandrianThunderIVCircle = 43450u;
    public const uint AidAlexandrianThunderIVDonut = 43451u;
    public const uint AidThunderSlashVisual = 43449u;
    public const uint AidThunderSlash = 43216u;
    public const uint AidAlexandrianBanishII = 43218u;
    public const uint AidAlexandrianBanishIIIVisual = 43240u;
    public const uint AidAlexandrianBanishIII = 43241u;
    public const uint AidEncirclingThorns = 43203u;
    public const uint AidRoseRed = 43205u;
    public const uint AidValorousAscension1 = 43207u;
    public const uint AidValorousAscension2 = 43208u;
    public const uint AidValorousAscension3 = 43209u;
    public const uint AidValorousAscensionRect = 43210u;
    public const uint AidStockBreak1 = 43222u;
    public const uint AidStockBreak2 = 43223u;
    public const uint AidStockBreak3 = 43224u;
    public const uint AidStockBreak4 = 43225u;
    public const uint AidHolyHazardVisual1 = 43231u;
    public const uint AidHolyHazardVisual2 = 43233u;
    public const uint AidHolyHazard = 43234u;

    // -------------------------------------------------------------------------
    // Status IDs (Ex4ZeleniaEnums.cs)
    // -------------------------------------------------------------------------
    public const uint SidThornyVine = 445u;
    public const uint SidEscelonsFall = 2970u;
    public const uint SidSlashResDown = 3130u;

    // -------------------------------------------------------------------------
    // Icon IDs (Ex4ZeleniaEnums.cs)
    // -------------------------------------------------------------------------
    public const uint IconThornyVine = 12u;
    public const uint IconShockDonut = 580u;
    public const uint IconShockCircle = 581u;
    public const uint IconStockBreak = 590u;
    public const uint IconSpearpointPush = 23u;
    public const uint IconRotateCW = 167u;
    public const uint IconRotateCCW = 168u;
    public const uint IconEmblazon = 592u;
    public const uint IconAlexandrianBanishII = 93u;
    public const uint IconAlexandrianThunderIII = 596u;
    public const uint IconAlexandrianBanishIII = 597u;

    // -------------------------------------------------------------------------
    // Tether IDs (Ex4ZeleniaEnums.cs)
    // -------------------------------------------------------------------------
    public const uint TetherSpecterOfTheLost = 89u;
    public const uint TetherSpearpointPush = 17u;
    public const uint TetherThornyVine = 18u;

    private static readonly float[] TileAnglesRad =
    [
        157.5f * DegToRad,
        112.5f * DegToRad,
        67.5f * DegToRad,
        22.5f * DegToRad,
        -22.5f * DegToRad,
        -67.5f * DegToRad,
        -112.5f * DegToRad,
        -157.5f * DegToRad,
    ];

    internal const ushort ModIdCenterHole = 10;
    internal const short ModPrioCenterHole = 20;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex72EncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));
        b.SimpleAoe(AidThunderSlash, HazardShape.Cone, 24f, 30f * DegToRad, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.7f);
        b.SimpleAoe(AidAlexandrianThunderIIIAoe, HazardShape.Circle, 4f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.5f);
        b.SimpleAoe(AidPowerBreak1, HazardShape.Rect, 24f, 32f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidPowerBreak2, HazardShape.Rect, 24f, 32f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidHolyHazard, HazardShape.Cone, 24f, 60f * DegToRad, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.7f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidThornedCatharsis, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRosebloodPulse, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPerfumedQuietusVisual, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPerfumedQuietus1, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidValorousAscension1, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidValorousAscension2, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidValorousAscension3, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPerfumedQuietusEnrage, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRoseRed, severity: 5, hintCode: "enrage");
    }

    internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
    {
        SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
        TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
        MechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    internal void ClearArenaModifierSynced(ushort modifierId)
    {
        ClearArenaModifier(modifierId);
        var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (idx >= 0)
        {
            MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
            MechWorld.FlushDestroyQueue();
        }
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    private static void RecordIconTarget(ulong[] ids, ref int count, ref byte fallbackMask, in EncounterActor actor, ulong targetEntityId)
    {
        var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
        if (resolvedId != 0UL)
        {
            var exists = false;
            for (var i = 0; i < count; i++)
            {
                if (ids[i] == resolvedId)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists && count < ids.Length)
                ids[count++] = resolvedId;
        }
        if (resolvedId == actor.EntityId && (uint)actor.PartySlot < 8u)
            fallbackMask |= (byte)(1 << actor.PartySlot);
    }

    private static byte ResolveIconMask(in EncounterWorldView world, ulong[] ids, int count, byte fallbackMask)
    {
        var mask = fallbackMask;
        for (var i = 0; i < count; i++)
        {
            if (world.TryFindPartySlot(ids[i], out var slot) && (uint)slot < 8u)
                mask |= (byte)(1 << slot);
        }
        return mask;
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new FloorTilesAndArenaComponent(this));
        ActivatePersistentComponent(new BlessedBarricadeComponent(this));
        ActivatePersistentComponent(new TetherComponent(this, TetherSpecterOfTheLost, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 48f, 22.5f * DegToRad, actionId: AidSpecterOfTheLost, iconId: 0u, tetherId: TetherSpecterOfTheLost, isTankBuster: true));
        ActivatePersistentComponent(new ShockAndTowers1Component(this));
        ActivatePersistentComponent(new EscelonsFallComponent(this));
        ActivatePersistentComponent(new StockBreakComponent(this));
        ActivatePersistentComponent(new AlexandrianThunderIIComponent(this));
        ActivatePersistentComponent(new AlexandrianThunderIVComponent(this));
        ActivatePersistentComponent(new AlexandrianThunderIIISpreadComponent(this));
        ActivatePersistentComponent(new AlexandrianBanishIIComponent(this));
        ActivatePersistentComponent(new EmblazonComponent(this));
        ActivatePersistentComponent(new DonutSectorTowersComponent(this));
        ActivatePersistentComponent(new ThornyVineComponent(this));
        ActivatePersistentComponent(new AlexandrianBanishIIIComponent(this));
        ActivatePersistentComponent(new ValorousAscensionComponent(this));
    }

    private static float NormalizeAngleRad(float rad)
    {
        while (rad > MathF.PI) rad -= MathF.Tau;
        while (rad < -MathF.PI) rad += MathF.Tau;
        return rad;
    }

    private static PartyPosition GetPreferredClockPositionForTile(int tileIdx, string towerOpt)
    {
        // TileAnglesRad: 0=NNE(+157.5), 1=ENE(+112.5), 2=ESE(+67.5), 3=SSE(+22.5),
        // 4=SSW(-22.5), 5=WSW(-67.5), 6=WNW(-112.5), 7=NNW(-157.5).
        if (string.Equals(towerOpt, "cn_role_priority", StringComparison.OrdinalIgnoreCase))
            return PartyPosition.None;

        var idx = tileIdx & 7;
        if (string.Equals(towerOpt, "game8_ccw", StringComparison.OrdinalIgnoreCase))
        {
            return idx switch
            {
                0 => PartyPosition.MT,
                1 => PartyPosition.D4,
                2 => PartyPosition.H2,
                3 => PartyPosition.D2,
                4 => PartyPosition.ST,
                5 => PartyPosition.D1,
                6 => PartyPosition.H1,
                _ => PartyPosition.D3
            };
        }

        return idx switch
        {
            0 => PartyPosition.D4,
            1 => PartyPosition.H2,
            2 => PartyPosition.D2,
            3 => PartyPosition.ST,
            4 => PartyPosition.D1,
            5 => PartyPosition.H1,
            6 => PartyPosition.D3,
            _ => PartyPosition.MT
        };
    }

    private static bool CircleIntersectsDonutSector(Vector2 circleCenter, float circleRadius, Vector2 sectorCenter, float innerR, float outerR, float facingRad, float halfAngleRad)
    {
        var delta = circleCenter - sectorCenter;
        var dist = delta.Length();
        if (dist + circleRadius < innerR || dist - circleRadius > outerR)
            return false;
        if (dist <= circleRadius + 1e-4f)
            return true;
        var dir = MechanicsMath.DirectionFromFacing(facingRad);
        var cosAngle = Math.Clamp(Vector2.Dot(delta / dist, dir), -1f, 1f);
        var angleDiff = MathF.Acos(cosAngle);
        var angRadius = MathF.Asin(Math.Clamp(circleRadius / dist, 0f, 1f));
        return angleDiff <= halfAngleRad + angRadius;
    }

    private static HazardSpec MakeDonutSectorHazard(Vector2 origin, float facingRad, float innerR, float outerR, float halfAngleRad, float startSec, float endSec, uint id, float weight, uint actionId = AidQueensCrusade) =>
        new()
        {
            Id = id,
            ActionId = actionId,
            Shape = HazardShape.DonutSector,
            Certainty = HazardCertainty.DeterministicStatic,
            OriginXZ = origin,
            FacingRad = facingRad,
            Param1 = outerR,
            Param2 = innerR,
            Param3 = halfAngleRad,
            TargetPartyMask = PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = weight
        };

    // -------------------------------------------------------------------------
    // FloorTiles + ArenaChanges (donut cutout) + ActiveTiles hazards
    // -------------------------------------------------------------------------
    private sealed class FloorTilesAndArenaComponent : EncounterComponent
    {
        public readonly bool[] InnerActive = new bool[8];
        public readonly bool[] OuterActive = new bool[8];

        private bool _centerCircleActive;
        private float _centerCircleEndSec;
        private bool _activeTilesHazard;
        private float _activeTilesEarliestHitSec;
        private float _activeTilesLatestEndSec;

        private readonly Ex72EncounterScript _script;

        public FloorTilesAndArenaComponent(Ex72EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            ClearTileState();
            _centerCircleActive = false;
            _centerCircleEndSec = 0f;
            _script.ClearArenaModifierSynced(ModIdCenterHole);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSpecterOfTheLostVisual);
            sink.RegisterOwnedActionId(AidQueensCrusadeBloom1);
            sink.RegisterOwnedActionId(AidQueensCrusadeBloom2);
            sink.RegisterOwnedActionId(AidQueensCrusadeBloom3);
            sink.RegisterOwnedActionId(AidQueensCrusadeBloom4);
            sink.RegisterOwnedActionId(AidQueensCrusade);
            sink.RegisterOwnedActionId(AidThunderSlashVisual);
            sink.RegisterOwnedActionId(AidAlexandrianThunderIIIVisual);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconAlexandrianThunderIII)
            {
                _ = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                ActivateTileHazard(nowSec, nowSec + 5.5f, nowSec + 5.5f);
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidQueensCrusade)
            {
                // Fresh Bloom starting: drop any residual tile state from a prior Bloom before new tiles spawn.
                ClearTileState();
                _centerCircleActive = true;
                _centerCircleEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.7f) + 0.1f;
            }
            else if (cast.ActionId == AidAlexandrianThunderIIFirst)
            {
                var firstEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.7f;
                // Rotating cones pulse 15 times at 1s intervals; keep rose tiles active through the full sequence.
                ActivateTileHazard(nowSec, firstEnd, firstEnd + 15.5f);
            }
            else if (cast.ActionId is AidThunderSlash or AidAlexandrianThunderIIISpread or AidAlexandrianThunderIIIAoe or AidAlexandrianThunderIVCircle or AidAlexandrianThunderIVDonut)
            {
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.7f;
                ActivateTileHazard(nowSec, castEnd, castEnd);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAlexandrianThunderIIRepeat)
                ActivateTileHazard(nowSec, nowSec, nowSec + 1.5f);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            var idx = mapEffect.Index;
            var state = mapEffect.State;

            if (idx == 0x01)
            {
                if (state == 0x00020001u)
                {
                    _centerCircleActive = false;
                    var holeBounds = ArenaBoundsSpec.CustomDiff(ArenaCenterXZ, ArenaRadiusYalms, 0f, ArenaCenterXZ, 2f);
                    _script.SetArenaModifierSynced(ModIdCenterHole, ModPrioCenterHole, ArenaModifierOp.ReplaceOuter, in holeBounds);
                }
                else if (state == 0x00080004u)
                {
                    _script.ClearArenaModifierSynced(ModIdCenterHole);
                    ClearTileState();
                }
                return;
            }

            if (idx is >= 0x04 and <= 0x0B)
            {
                var tile = idx - 0x04;
                if (state is 0x00400100u or 0x00800040u or 0x10000040u or 0x40000040u)
                    InnerActive[tile] = true;
                else if (state is 0x00040020u or 0x00080004u)
                    InnerActive[tile] = false;
            }
            else if (idx is >= 0x0C and <= 0x13)
            {
                var tile = idx - 0x0C;
                if (state is 0x00400100u or 0x00800040u or 0x10000040u or 0x40000040u)
                    OuterActive[tile] = true;
                else if (state is 0x00040020u or 0x00080004u)
                    OuterActive[tile] = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_centerCircleActive && world.NowSec > _centerCircleEndSec + 0.5f)
                _centerCircleActive = false;
            var thunderII = Module.FindComponent<AlexandrianThunderIIComponent>();
            if (thunderII != null && thunderII.IsActive)
            {
                var finish = thunderII.EstimatedFinishSec;
                if (finish > _activeTilesLatestEndSec)
                    _activeTilesLatestEndSec = finish;
                _activeTilesHazard = true;
                if (_activeTilesEarliestHitSec <= 0f)
                    _activeTilesEarliestHitSec = thunderII.NextHitSec;
            }
            else if (_activeTilesHazard && world.NowSec > _activeTilesLatestEndSec + 0.5f)
            {
                _activeTilesHazard = false;
                _activeTilesEarliestHitSec = 0f;
                _activeTilesLatestEndSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_centerCircleActive)
            {
                var centerStartSec = MathF.Max(world.NowSec, _centerCircleEndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    ArenaCenterXZ, 2f, centerStartSec, _centerCircleEndSec, id: 72001u, dangerWeight: 4f, actionId: AidQueensCrusade));
            }

            if (!_activeTilesHazard)
                return;

            var tileStartSec = MathF.Max(world.NowSec, _activeTilesEarliestHitSec - SnapshotWindowSec);
            var tileEndSec = MathF.Max(_activeTilesLatestEndSec, tileStartSec + 0.35f);
            var halfCone = 22.5f * DegToRad;
            for (var i = 0; i < 8; i++)
            {
                if (InnerActive[i])
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        ArenaCenterXZ, TileAnglesRad[i], 8f, halfCone,
                        tileStartSec, tileEndSec, id: (uint)(72010 + i), dangerWeight: 4.5f, actionId: AidQueensCrusade));
                }
                if (OuterActive[i])
                {
                    var h = MakeDonutSectorHazard(
                        ArenaCenterXZ, TileAnglesRad[i], 8f, 16f, halfCone,
                        tileStartSec, tileEndSec, (uint)(72020 + i), 4.5f, AidQueensCrusade);
                    sink.SubmitHazard(in h);
                }
            }
        }

        private void ActivateTileHazard(float nowSec, float hitSec, float endSec)
        {
            if (!_activeTilesHazard || nowSec > _activeTilesLatestEndSec + 0.5f)
            {
                _activeTilesHazard = true;
                _activeTilesEarliestHitSec = hitSec;
                _activeTilesLatestEndSec = endSec;
            }
            else
            {
                if (hitSec < _activeTilesEarliestHitSec)
                    _activeTilesEarliestHitSec = hitSec;
                if (endSec > _activeTilesLatestEndSec)
                    _activeTilesLatestEndSec = endSec;
            }
        }

        private void ClearTileState()
        {
            Array.Clear(InnerActive, 0, 8);
            Array.Clear(OuterActive, 0, 8);
            _activeTilesHazard = false;
            _activeTilesEarliestHitSec = 0f;
            _activeTilesLatestEndSec = 0f;
        }

        public bool AnalyzeInnerForOuterTowers(out int midTile, out int opp1, out int opp2, out int oppMid)
        {
            var found = 0;
            var i1 = 0;
            var i2 = 0;
            for (var i = 0; i < 8; i++)
            {
                if (InnerActive[i])
                {
                    if (found == 0) i1 = i;
                    else if (found == 1) i2 = i;
                    found++;
                }
            }
            if (found < 2)
            {
                midTile = opp1 = opp2 = oppMid = 0;
                return false;
            }
            if (((i2 - i1 + 8) & 7) == 6)
            {
                var tmp = i1;
                i1 = i2;
                i2 = tmp;
            }
            midTile = (i1 + 1) & 7;
            opp1 = (i1 + 4) & 7;
            opp2 = (i2 + 4) & 7;
            oppMid = (midTile + 4) & 7;
            return true;
        }

        public bool Find4ConnectedInactiveWedge(out int t0, out int t1, out Vector2 wedgeDir)
        {
            for (var i = 0; i < 8; i++)
            {
                var next = (i + 1) & 7;
                if (!InnerActive[i] && !OuterActive[i] && !InnerActive[next] && !OuterActive[next])
                {
                    t0 = i;
                    t1 = next;
                    var d0 = MechanicsMath.DirectionFromFacing(TileAnglesRad[i]);
                    var d1 = MechanicsMath.DirectionFromFacing(TileAnglesRad[next]);
                    wedgeDir = MechanicsMath.NormalizeOrDefault((d0 + d1) * 0.5f, new Vector2(0f, -1f));
                    return true;
                }
            }
            t0 = 0;
            t1 = 0;
            wedgeDir = Vector2.Zero;
            return false;
        }

        public int GetLongestActiveChain(Span<byte> outTileMask16)
        {
            outTileMask16.Clear();
            Span<bool> visited = stackalloc bool[16];
            Span<int> stack = stackalloc int[16];
            Span<byte> cur = stackalloc byte[16];
            var bestLen = 0;

            for (var start = 0; start < 16; start++)
            {
                if (visited[start] || !IsActiveTile(start))
                    continue;
                cur.Clear();
                var sp = 0;
                var len = 0;
                stack[sp++] = start;
                while (sp > 0)
                {
                    var id = stack[--sp];
                    if (visited[id] || !IsActiveTile(id))
                        continue;
                    visited[id] = true;
                    cur[id] = 1;
                    len++;

                    var ring = id >= 8 ? 1 : 0;
                    var idx = id & 7;
                    var prev = ((idx + 7) & 7) + ring * 8;
                    var next = ((idx + 1) & 7) + ring * 8;
                    var other = idx + (1 - ring) * 8;
                    if (!visited[prev] && IsActiveTile(prev)) stack[sp++] = prev;
                    if (!visited[next] && IsActiveTile(next)) stack[sp++] = next;
                    if (!visited[other] && IsActiveTile(other)) stack[sp++] = other;
                }
                if (len > bestLen)
                {
                    bestLen = len;
                    cur.CopyTo(outTileMask16);
                }
            }
            return bestLen;
        }

        private bool IsActiveTile(int id16) => id16 < 8 ? InnerActive[id16] : OuterActive[id16 - 8];
    }

    // -------------------------------------------------------------------------
    // Blessed Barricade: SpearpointPushBait + SpearpointPushAOE + Towers2
    // -------------------------------------------------------------------------
    private sealed class BlessedBarricadeComponent : EncounterComponent
    {
        private struct BaitEntry
        {
            public bool Active;
            public ulong SourceId;
            public ulong TargetId;
            public Vector2 SourcePosXZ;
            public float SourceFacingRad;
            public float EndSec;
        }

        private struct AoeEntry
        {
            public Vector2 PosXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly BaitEntry[] _baits = new BaitEntry[2];
        private int _baitCount;
        private float _shadeOffsetRad;

        private readonly AoeEntry[] _aoes = new AoeEntry[2];
        private int _aoeCount;

        private readonly Vector2[] _towers = new Vector2[4];
        private int _towerCount;
        private float _towerEndSec;
        private byte _towerForbiddenMask;
        private readonly ulong[] _towerForbiddenIds = new ulong[8];
        private int _towerForbiddenCount;

        public BlessedBarricadeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _baitCount = 0;
            _shadeOffsetRad = 0f;
            _aoeCount = 0;
            _towerCount = 0;
            _towerEndSec = 0f;
            _towerForbiddenMask = 0;
            _towerForbiddenCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlessedBarricade);
            sink.RegisterOwnedActionId(AidRosebloodPulse);
            sink.RegisterOwnedActionId(AidSpearpointPush1);
            sink.RegisterOwnedActionId(AidSpearpointPush2);
            sink.RegisterOwnedActionId(AidExplosion2);
            sink.RegisterOwnedHeadmarkerId(IconSpearpointPush);
            sink.RegisterOwnedTetherId(TetherSpearpointPush);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId != OidZeleniasShade)
                return;
            if (timelineId == 0x0C90)
                _shadeOffsetRad = -90f * DegToRad;
            else if (timelineId == 0x0C91)
                _shadeOffsetRad = 90f * DegToRad;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherSpearpointPush && _baitCount < _baits.Length)
            {
                _baits[_baitCount++] = new BaitEntry
                {
                    Active = true,
                    SourceId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    SourcePosXZ = source.PosXZ,
                    SourceFacingRad = source.FacingRad,
                    EndSec = nowSec + 6.7f
                };
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconSpearpointPush)
                RecordIconTarget(_towerForbiddenIds, ref _towerForbiddenCount, ref _towerForbiddenMask, in actor, targetEntityId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidSpearpointPush1 or AidSpearpointPush2)
            {
                _baitCount = 0;
                if (_aoeCount < _aoes.Length)
                {
                    _aoes[_aoeCount++] = new AoeEntry
                    {
                        PosXZ = cast.LocationXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.2f
                    };
                }
            }
            else if (cast.ActionId == AidExplosion2 && _towerCount < _towers.Length)
            {
                _towers[_towerCount++] = cast.LocationXZ;
                _towerEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidSpearpointPush1 or AidSpearpointPush2)
                _aoeCount = 0;
            else if (cast.ActionId == AidExplosion2)
                RemoveTowerNear(cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidSpearpointPush1 or AidSpearpointPush2)
                _aoeCount = 0;
            else if (cast.ActionId == AidExplosion2)
                RemoveTowerNear(cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        private void RemoveTowerNear(Vector2 pos)
        {
            var removed = false;
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_towers[i], pos) <= 6.25f)
                {
                    var rem = _towerCount - i - 1;
                    if (rem > 0)
                        Array.Copy(_towers, i + 1, _towers, i, rem);
                    _towers[--_towerCount] = default;
                    removed = true;
                    break;
                }
            }
            if (!removed && _towerCount > 0)
                _towerCount--;
            if (_towerCount == 0)
            {
                _towerForbiddenMask = 0;
                _towerForbiddenCount = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _baits[i].EndSec + 0.5f)
                {
                    var rem = _baitCount - i - 1;
                    if (rem > 0)
                        Array.Copy(_baits, i + 1, _baits, i, rem);
                    _baits[--_baitCount] = default;
                    continue;
                }

                if (world.TryFindActor(_baits[i].SourceId, out var src))
                {
                    _baits[i].SourcePosXZ = src.PosXZ;
                    _baits[i].SourceFacingRad = src.FacingRad;
                }
            }
            if (_aoeCount > 0 && world.NowSec > _aoes[0].EndSec + 0.5f)
                _aoeCount = 0;
            if (_towerCount > 0 && world.NowSec > _towerEndSec + 0.5f)
                _towerCount = 0;
            if (_baitCount == 0 && _towerCount == 0)
            {
                _towerForbiddenMask = 0;
                _towerForbiddenCount = 0;
            }
        }

        private static int ResolvePlayerAssignedSide(in EncounterWorldView world, string addsOpt)
        {
            // Returns -1 for West (X < ArenaCenterXZ.X), +1 for East (X >= ArenaCenterXZ.X), 0 when unknown.
            if (string.Equals(addsOpt, "g1_west", StringComparison.OrdinalIgnoreCase))
            {
                var lp = PartyGroupHelper.ResolveLightPartyMask(world.Player.PartyPosition);
                if (lp == ChoreographyParsing.Group1Mask)
                    return -1;
                if (lp == ChoreographyParsing.Group2Mask)
                    return 1;
                return 0;
            }

            bool isSupport;
            var roleMask = PartyGroupHelper.ResolveRoleSplitMask(world.Player.PartyPosition);
            if (roleMask == PartyGroupHelper.SupportsMask)
                isSupport = true;
            else if (roleMask == PartyGroupHelper.DpsMask)
                isSupport = false;
            else if (world.Player.Role is JobRole.Tank or JobRole.Healer)
                isSupport = true;
            else if (world.Player.Role is JobRole.MeleeDps or JobRole.RangedDps or JobRole.MagicDps)
                isSupport = false;
            else
                return 0;

            var supportEast = string.Equals(addsOpt, "support_east", StringComparison.OrdinalIgnoreCase);
            return supportEast ? (isSupport ? 1 : -1) : (isSupport ? -1 : 1);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var addsOpt = Module.ActiveStrategy.GetOption("adds.towers", "support_west");
            var playerSide = ResolvePlayerAssignedSide(in world, addsOpt);
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != OidRosebloodDrop2 || actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                    continue;

                var orbSide = actor.PosXZ.X < ArenaCenterXZ.X ? -1 : 1;
                var isAssignedSide = playerSide != 0 && orbSide == playerSide;
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = actor.EntityId,
                    DataId = actor.DataId,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = isAssignedSide ? 20 : 10,
                    ReasonCode = isAssignedSide ? "focus_side_add" : "focus_add"
                });
            }

            var selfId = world.Player.EntityId;
            for (var i = 0; i < _baitCount; i++)
            {
                ref readonly var b = ref _baits[i];
                var rot = b.SourceFacingRad + _shadeOffsetRad;
                var startSec = MathF.Max(world.NowSec, b.EndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    b.SourcePosXZ, rot, 32f, 37f, startSec, b.EndSec,
                    backLengthYalms: 1f,
                    certainty: b.TargetId == selfId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: b.TargetId, id: (uint)(72100 + i), dangerWeight: 4f, actionId: AidSpearpointPush1));

                if (b.TargetId == selfId)
                {
                    var isNeg = _shadeOffsetRad < 0f;
                    var offsetDir = b.SourcePosXZ.X < 100f ? (isNeg ? 1f : -1f) : (isNeg ? -1f : 1f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = b.SourcePosXZ + new Vector2(0f, offsetDir * 8f),
                        RadiusYalms = 1f,
                        Weight = 5f,
                        StartSec = startSec,
                        EndSec = b.EndSec,
                        IsMandatory = true
                    });
                }
            }

            for (var i = 0; i < _aoeCount; i++)
            {
                var startSec = MathF.Max(world.NowSec, _aoes[i].EndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    _aoes[i].PosXZ, _aoes[i].FacingRad, 33f, 37f,
                    startSec, _aoes[i].EndSec, id: (uint)(72110 + i), dangerWeight: 5f, actionId: AidSpearpointPush2));
            }

            if (_towerCount > 0)
            {
                var forbiddenMask = ResolveIconMask(in world, _towerForbiddenIds, _towerForbiddenCount, _towerForbiddenMask);
                var selfSlot = world.PlayerSlot;
                var selfForbidden = selfSlot >= 0 && (forbiddenMask & (1 << selfSlot)) != 0;
                if (selfForbidden)
                {
                    var towerStartSec = MathF.Max(world.NowSec, _towerEndSec - SnapshotWindowSec);
                    for (var i = 0; i < _towerCount; i++)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            _towers[i], 3f, towerStartSec, _towerEndSec,
                            id: (uint)(72125 + i), dangerWeight: 4f, actionId: AidExplosion2));
                    }
                }
                else
                {
                    var useLpSplit = string.Equals(addsOpt, "g1_west", StringComparison.OrdinalIgnoreCase);
                    var supportEast = string.Equals(addsOpt, "support_east", StringComparison.OrdinalIgnoreCase);
                    var slots = default(SlotCandidateBuffer8);
                    var hasSplitLR = _towerCount == 2
                        && (_towers[0].X < ArenaCenterXZ.X) != (_towers[1].X < ArenaCenterXZ.X);
                    for (var i = 0; i < _towerCount; i++)
                    {
                        var isWest = _towers[i].X < ArenaCenterXZ.X;
                        PartyPositionMask allowedPos;
                        if (!hasSplitLR)
                            allowedPos = PartyPositionMask.All;
                        else if (useLpSplit)
                            allowedPos = isWest ? ChoreographyParsing.Group1Mask : ChoreographyParsing.Group2Mask;
                        else if (supportEast)
                            allowedPos = isWest ? PartyGroupHelper.DpsMask : PartyGroupHelper.SupportsMask;
                        else
                            allowedPos = isWest ? PartyGroupHelper.SupportsMask : PartyGroupHelper.DpsMask;
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = _towers[i],
                            CoreRadiusYalms = 3f,
                            AllowedPositions = allowedPos,
                            ForbiddenPartyMask = new PartyBitMask(forbiddenMask),
                            IsVitalSlot = true,
                            MinSoakers = 3,
                            MaxSoakers = 3
                        };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = 72120u,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)_towerCount,
                        Slots = slots,
                        ResolveAtSec = _towerEndSec,
                        AllowedPartyMask = new PartyBitMask((byte)(~forbiddenMask))
                    });
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Shock (Circle/Donut baits & lingering AOEs) + Towers1
    // -------------------------------------------------------------------------
    private sealed class ShockAndTowers1Component : EncounterComponent
    {
        private const float BaitAvoidLeadSec = 3.2f;

        private struct ShockBait
        {
            public ulong TargetId;
            public bool IsDonut;
            public float EndSec;
        }

        private struct ShockPool
        {
            public Vector2 PosXZ;
            public bool IsDonut;
        }

        private readonly ShockBait[] _baits = new ShockBait[8];
        private int _baitCount;

        private readonly ShockPool[] _pools = new ShockPool[8];
        private int _poolCount;
        private int _circles;
        private int _donuts;
        private int _poolHits;
        private float _poolEndSec;

        private readonly Vector2[] _towers = new Vector2[4];
        private int _towerCount;
        private float _towerEndSec;
        private byte _towerForbiddenMask;
        private readonly ulong[] _towerForbiddenIds = new ulong[8];
        private int _towerForbiddenCount;

        public ShockAndTowers1Component(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _baitCount = 0;
            _poolCount = 0;
            _circles = 0;
            _donuts = 0;
            _poolHits = 0;
            _poolEndSec = 0f;
            _towerCount = 0;
            _towerEndSec = 0f;
            _towerForbiddenMask = 0;
            _towerForbiddenCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShock);
            sink.RegisterOwnedActionId(AidExplosion1);
            sink.RegisterOwnedActionId(AidShockCircleLock);
            sink.RegisterOwnedActionId(AidShockDonutLock);
            sink.RegisterOwnedActionId(AidShock1);
            sink.RegisterOwnedActionId(AidShock2);
            sink.RegisterOwnedActionId(AidShock3);
            sink.RegisterOwnedActionId(AidShock4);
            sink.RegisterOwnedActionId(AidShock5);
            sink.RegisterOwnedActionId(AidShock6);
            sink.RegisterOwnedActionId(AidShockDonut1);
            sink.RegisterOwnedActionId(AidShockDonut2);
            sink.RegisterOwnedHeadmarkerId(IconShockCircle);
            sink.RegisterOwnedHeadmarkerId(IconShockDonut);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is not (IconShockCircle or IconShockDonut))
                return;
            var isDonut = iconId == IconShockDonut;
            var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (!isDonut)
                RecordIconTarget(_towerForbiddenIds, ref _towerForbiddenCount, ref _towerForbiddenMask, in actor, targetEntityId);
            if (_baitCount < _baits.Length)
            {
                _baits[_baitCount++] = new ShockBait
                {
                    TargetId = resolvedId,
                    IsDonut = isDonut,
                    EndSec = nowSec + 8f
                };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidExplosion1 && _towerCount < _towers.Length)
            {
                _towers[_towerCount++] = (cast.HasLocation || cast.LocationXZ != Vector2.Zero) ? cast.LocationXZ : caster.PosXZ;
                _towerEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidExplosion1)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var removed = false;
                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_towers[i], pos) <= 6.25f)
                    {
                        var rem = _towerCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_towers, i + 1, _towers, i, rem);
                        _towers[--_towerCount] = default;
                        removed = true;
                        break;
                    }
                }
                if (!removed && _towerCount > 0)
                    _towerCount--;
                if (_towerCount == 0)
                {
                    _towerForbiddenMask = 0;
                    _towerForbiddenCount = 0;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidShockCircleLock or AidShockDonutLock)
            {
                var isDonut = cast.ActionId == AidShockDonutLock;
                if (isDonut)
                {
                    _baitCount = 0;
                    _donuts++;
                }
                else
                {
                    _circles++;
                }
                if (_poolCount < _pools.Length)
                {
                    _pools[_poolCount++] = new ShockPool { PosXZ = caster.PosXZ, IsDonut = isDonut };
                    _poolEndSec = nowSec + 5.5f;
                }
            }
            else if (cast.ActionId is AidShockDonut2 or AidShock6)
            {
                _poolHits++;
                if (_poolHits >= 2 * _circles + 11 * _donuts)
                    ClearPools();
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _baits[i].EndSec + 0.5f)
                {
                    var rem = _baitCount - i - 1;
                    if (rem > 0)
                        Array.Copy(_baits, i + 1, _baits, i, rem);
                    _baits[--_baitCount] = default;
                }
            }
            if (_poolCount > 0 && world.NowSec > _poolEndSec + 0.5f)
                ClearPools();
            if (_towerCount > 0 && world.NowSec > _towerEndSec + 0.5f)
            {
                _towerCount = 0;
                _towerForbiddenMask = 0;
                _towerForbiddenCount = 0;
            }
            if (_baitCount == 0 && _towerCount == 0)
            {
                _towerForbiddenMask = 0;
                _towerForbiddenCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _baitCount; i++)
            {
                if (_baits[i].TargetId == selfId)
                    continue;
                // Delay ally bait avoidance until the final settle window so players do not scatter across the arena before towers spawn.
                if (world.NowSec < _baits[i].EndSec - BaitAvoidLeadSec)
                    continue;
                if (!world.TryFindActor(_baits[i].TargetId, out var target) || target.IsDead)
                    continue;
                var startSec = MathF.Max(world.NowSec, _baits[i].EndSec - SnapshotWindowSec);
                var h = _baits[i].IsDonut
                    ? HazardSpec.Donut(target.PosXZ, 1f, 6f, startSec, _baits[i].EndSec, HazardCertainty.AllyOwnedDynamic, target.EntityId, (uint)(72200 + i), 3.5f, actionId: AidShockDonutLock)
                    : HazardSpec.Circle(target.PosXZ, 4f, startSec, _baits[i].EndSec, HazardCertainty.AllyOwnedDynamic, target.EntityId, (uint)(72200 + i), 3.5f, actionId: AidShockCircleLock);
                sink.SubmitHazard(in h);
            }

            for (var i = 0; i < _poolCount; i++)
            {
                var h = _pools[i].IsDonut
                    ? HazardSpec.Donut(_pools[i].PosXZ, 1f, 6f, world.NowSec, _poolEndSec, id: (uint)(72220 + i), dangerWeight: 4f, actionId: AidShockDonut1)
                    : HazardSpec.Circle(_pools[i].PosXZ, 4f, world.NowSec, _poolEndSec, id: (uint)(72220 + i), dangerWeight: 4f, actionId: AidShock1);
                sink.SubmitHazard(in h);
            }

            if (_towerCount > 0)
            {
                var forbiddenMask = ResolveIconMask(in world, _towerForbiddenIds, _towerForbiddenCount, _towerForbiddenMask);
                var selfSlot = world.PlayerSlot;
                var selfForbidden = selfSlot >= 0 && (forbiddenMask & (1 << selfSlot)) != 0;
                if (selfForbidden)
                {
                    var towerStartSec = MathF.Max(world.NowSec, _towerEndSec - SnapshotWindowSec);
                    for (var i = 0; i < _towerCount; i++)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            _towers[i], 3f, towerStartSec, _towerEndSec,
                            id: (uint)(72245 + i), dangerWeight: 4f, actionId: AidExplosion1));
                    }
                }
                else
                {
                    var slots = default(SlotCandidateBuffer8);
                    for (var i = 0; i < _towerCount; i++)
                    {
                        var anchor = _towers[i];
                        var coreRadius = 3f;
                        // Once a 1..6y Shock donut pool locks inside a tower, snap the tower anchor to the safe 1y inner hole
                        // so the solver stays inside the tower instead of fleeing outside the 6y outer ring.
                        for (var p = 0; p < _poolCount; p++)
                        {
                            if (_pools[p].IsDonut && Vector2.DistanceSquared(_pools[p].PosXZ, _towers[i]) < 9.0f)
                            {
                                anchor = _pools[p].PosXZ;
                                coreRadius = 0.85f;
                                break;
                            }
                        }
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = anchor,
                            CoreRadiusYalms = coreRadius,
                            MinSoakers = 1,
                            MaxSoakers = 1,
                            AllowedPositions = PartyPositionMask.All,
                            ForbiddenPartyMask = new PartyBitMask(forbiddenMask),
                            IsVitalSlot = true
                        };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = 72240u,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)_towerCount,
                        Slots = slots,
                        ResolveAtSec = _towerEndSec,
                        AllowedPartyMask = new PartyBitMask((byte)(~forbiddenMask)),
                        IsSingleSoakerTowerSet = true
                    });
                }
            }
        }

        private void ClearPools()
        {
            _poolCount = 0;
            _circles = 0;
            _donuts = 0;
            _poolHits = 0;
        }
    }

    // -------------------------------------------------------------------------
    // EscelonsFall (SID 2970: Extra 0x2F6=Near / 0x2F7=Far, 4 waves of 4 cones)
    // -------------------------------------------------------------------------
    private sealed class EscelonsFallComponent : EncounterComponent
    {
        private const float CastEndToFirstWaveSec = 0.9f;
        private const float WaveIntervalSec = 3.1f;
        private const float WaveExpiryPadSec = 0.6f;
        private const float EmitLeadSec = 3.6f;

        private readonly byte[] _order = new byte[4]; // 1=Near, 2=Far
        private int _orderCount;
        private float _activationSec;
        private bool _anchoredFromCast;
        private float _lastWaveSec;

        public EscelonsFallComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _orderCount = 0;
            _activationSec = 0f;
            _anchoredFromCast = false;
            _lastWaveSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEscelonsFallVisual1);
            sink.RegisterOwnedActionId(AidEscelonsFallVisual2);
            sink.RegisterOwnedActionId(AidEscelonsFall);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidEscelonsFallVisual1 or AidEscelonsFallVisual2))
                return;
            if (cast.ActionId == AidEscelonsFallVisual1)
            {
                _orderCount = 0;
                _lastWaveSec = 0f;
            }
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 12.9f;
            _activationSec = castEnd + CastEndToFirstWaveSec;
            _anchoredFromCast = true;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidEscelonsFallVisual1 or AidEscelonsFallVisual2))
                return;
            _activationSec = nowSec + CastEndToFirstWaveSec;
            _anchoredFromCast = true;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidEscelonsFallVisual1 or AidEscelonsFallVisual2))
                return;
            _orderCount = 0;
            _activationSec = 0f;
            _anchoredFromCast = false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidSlashResDown)
            {
                if (_orderCount > 0 && nowSec > _lastWaveSec + 1f && nowSec >= _activationSec - 1.5f)
                    PopWave(nowSec);
                return;
            }

            if (status.StatusId != SidEscelonsFall)
                return;
            byte kind = status.ExtraParam switch
            {
                0x2F6 => 1,
                0x2F7 => 2,
                _ => 0
            };
            if (kind == 0 || _orderCount >= 4)
                return;
            if (_orderCount == 0 && !_anchoredFromCast)
                _activationSec = nowSec + MathF.Max(1f, status.RemainingSec) + 11.0f;
            _order[_orderCount++] = kind;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEscelonsFall)
                return;
            if (nowSec > _lastWaveSec + 1f)
                PopWave(nowSec);
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_orderCount > 0 && _activationSec > 0f && world.NowSec > _activationSec + WaveExpiryPadSec)
            {
                _orderCount--;
                for (var i = 0; i < _orderCount; i++)
                    _order[i] = _order[i + 1];
                if (_orderCount > 0)
                    _activationSec += WaveIntervalSec;
                else
                    _anchoredFromCast = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_orderCount == 0 || !world.HasPrimaryBoss)
                return;
            var waveTimeLeftSec = _activationSec - world.NowSec;
            if (waveTimeLeftSec > EmitLeadSec)
                return;

            var bossPos = world.PrimaryBoss.PosXZ;
            var halfAngle = 22.5f * DegToRad;
            var selfId = world.Player.EntityId;
            var selfPos = world.Player.PosXZ;
            var isNear = _order[0] == 1;
            var startSec = MathF.Max(world.NowSec, _activationSec - SnapshotWindowSec);
            var selfWillHaveVuln = WillHaveSlashVulnAtWave(in world, selfId, waveTimeLeftSec);

            Span<ulong> otherIds = stackalloc ulong[8];
            Span<Vector2> otherPos = stackalloc Vector2[8];
            Span<float> otherDist = stackalloc float[8];
            Span<bool> otherVuln = stackalloc bool[8];
            var otherCount = 0;
            var otherVulnCount = 0;
            var minVulnDist = float.MaxValue;
            var maxVulnDist = 0f;

            var len = Math.Min(world.Party.Length, 8);
            for (var i = 0; i < len; i++)
            {
                ref readonly var m = ref world.Party[i];
                if (m.IsDead || m.EntityId == selfId)
                    continue;
                var d = Vector2.Distance(m.PosXZ, bossPos);
                var vuln = WillHaveSlashVulnAtWave(in world, m.EntityId, waveTimeLeftSec);
                otherIds[otherCount] = m.EntityId;
                otherPos[otherCount] = m.PosXZ;
                otherDist[otherCount] = d;
                otherVuln[otherCount] = vuln;
                if (vuln)
                {
                    otherVulnCount++;
                    if (d < minVulnDist) minVulnDist = d;
                    if (d > maxVulnDist) maxVulnDist = d;
                }
                otherCount++;
            }

            // Sort other alive party members ascending by distance from boss.
            for (var i = 0; i < otherCount; i++)
            {
                var best = i;
                for (var j = i + 1; j < otherCount; j++)
                {
                    if (otherDist[j] < otherDist[best])
                        best = j;
                }
                if (best != i)
                {
                    (otherIds[i], otherIds[best]) = (otherIds[best], otherIds[i]);
                    (otherPos[i], otherPos[best]) = (otherPos[best], otherPos[i]);
                    (otherDist[i], otherDist[best]) = (otherDist[best], otherDist[i]);
                    (otherVuln[i], otherVuln[best]) = (otherVuln[best], otherVuln[i]);
                }
            }

            if (selfWillHaveVuln)
            {
                // Must NOT be among the 4 baited players: enforce radial rank separation via a static Circle (if Near) or Donut (if Far).
                if (isNear)
                {
                    var cutDist = otherCount >= 4 ? otherDist[3] : (otherCount > 0 ? otherDist[otherCount - 1] : 5.5f);
                    var avoidRadius = Math.Clamp(cutDist + 1.25f, 5.5f, 12.5f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        bossPos, avoidRadius, startSec, _activationSec,
                        certainty: HazardCertainty.DeterministicStatic,
                        id: 72310u, dangerWeight: 5f, actionId: AidEscelonsFall));
                }
                else
                {
                    var cutDist = otherCount >= 4 ? otherDist[otherCount - 4] : (otherCount > 0 ? otherDist[0] : 7.5f);
                    var safeInnerRadius = Math.Clamp(cutDist - 1.25f, 2.5f, 8.5f);
                    sink.SubmitHazard(HazardSpec.Donut(
                        bossPos, safeInnerRadius, 20f, startSec, _activationSec,
                        certainty: HazardCertainty.DeterministicStatic,
                        id: 72310u, dangerWeight: 5f, actionId: AidEscelonsFall));
                }

                // Avoid the 4 other baited allies' cones (never emit a self-tracking cone).
                var coneCount = Math.Min(4, otherCount);
                for (var k = 0; k < coneCount; k++)
                {
                    var idx = isNear ? k : otherCount - 1 - k;
                    var facing = MechanicsMath.FacingBetween(bossPos, otherPos[idx]);
                    sink.SubmitHazard(HazardSpec.Cone(
                        bossPos, facing, 24f, halfAngle, startSec, _activationSec,
                        certainty: HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: otherIds[idx], id: (uint)(72300 + k), dangerWeight: 4f, actionId: AidEscelonsFall));
                }
                return;
            }

            // Self does NOT have Slash Res Down at this wave.
            var selfDist = Vector2.Distance(selfPos, bossPos);
            if (otherVulnCount >= 3)
            {
                // Waves 2-4: the other group carries Slash Res Down, so our non-vuln group must bait this wave.
                var desiredNearMaxR = Math.Clamp(minVulnDist - 1.5f, 2.8f, 4.5f);
                var desiredFarMinR = Math.Clamp(maxVulnDist + 1.8f, 7.5f, 11.5f);
                var targetR = isNear
                    ? (selfDist <= desiredNearMaxR ? Math.Clamp(selfDist, 2.5f, desiredNearMaxR) : desiredNearMaxR)
                    : (selfDist >= desiredFarMinR && selfDist <= 14.5f ? selfDist : desiredFarMinR);

                Span<float> fellowAngles = stackalloc float[4];
                var fellowCount = 0;
                for (var i = 0; i < otherCount; i++)
                {
                    if (otherVuln[i])
                        continue;
                    var facing = MechanicsMath.FacingBetween(bossPos, otherPos[i]);
                    if (fellowCount < 4)
                        fellowAngles[fellowCount++] = facing;
                    sink.SubmitHazard(HazardSpec.Cone(
                        bossPos, facing, 24f, halfAngle, startSec, _activationSec,
                        certainty: HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: otherIds[i], id: (uint)(72300 + i), dangerWeight: 4f, actionId: AidEscelonsFall));
                }

                var selfAngle = Vector2.DistanceSquared(selfPos, bossPos) > 0.04f
                    ? MechanicsMath.FacingBetween(bossPos, selfPos)
                    : 0f;
                var bestAngle = PickSafeBaitAngle(selfAngle, fellowAngles[..fellowCount], 26f * DegToRad);
                var targetPos = bossPos + MechanicsMath.DirectionFromFacing(bestAngle) * targetR;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = targetPos,
                    RadiusYalms = 1.5f,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    IsMandatory = true
                });
                return;
            }

            // Wave 1 (nobody carries Slash Res Down yet): enforce strategy-driven first-bait group (TH-first or DPS-first)
            // with IsMandatory = true so melee DPS do not steal Near-first baits.
            var firstGroupOpt = Module.ActiveStrategy.GetOption("escelons_fall.first_group", "th_first");
            var dpsFirst = string.Equals(firstGroupOpt, "dps_first", StringComparison.OrdinalIgnoreCase);
            var selfIsSupport = world.Player.Role is JobRole.Tank or JobRole.Healer;
            var wantBaitWave1 = dpsFirst ? !selfIsSupport : selfIsSupport;
            var wave1TargetR = wantBaitWave1
                ? (isNear ? 3.5f : 9.5f)
                : (isNear ? 9.5f : 3.5f);

            Span<float> sameRoleAngles = stackalloc float[4];
            var sameRoleCount = 0;
            for (var i = 0; i < world.Party.Length && sameRoleCount < 4; i++)
            {
                ref readonly var m = ref world.Party[i];
                if (m.IsDead || m.EntityId == selfId)
                    continue;
                var mIsSupport = m.Role is JobRole.Tank or JobRole.Healer;
                if (mIsSupport == selfIsSupport)
                    sameRoleAngles[sameRoleCount++] = MechanicsMath.FacingBetween(bossPos, m.PosXZ);
            }
            var selfAngleW1 = Vector2.DistanceSquared(selfPos, bossPos) > 0.04f
                ? MechanicsMath.FacingBetween(bossPos, selfPos)
                : 0f;
            var bestAngleW1 = PickSafeBaitAngle(selfAngleW1, sameRoleAngles[..sameRoleCount], 26f * DegToRad);
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = bossPos + MechanicsMath.DirectionFromFacing(bestAngleW1) * wave1TargetR,
                RadiusYalms = 1.8f,
                Weight = 4.5f,
                StartSec = world.NowSec,
                EndSec = _activationSec,
                IsMandatory = true
            });

            var betterThanSelf = 0;
            for (var i = 0; i < otherCount; i++)
            {
                if (isNear ? otherDist[i] < selfDist : otherDist[i] > selfDist)
                    betterThanSelf++;
            }
            var selfIsBaited = betterThanSelf < 4;
            var otherBaitSlots = selfIsBaited ? Math.Min(3, otherCount) : Math.Min(4, otherCount);
            for (var k = 0; k < otherBaitSlots; k++)
            {
                var idx = isNear ? k : otherCount - 1 - k;
                var facing = MechanicsMath.FacingBetween(bossPos, otherPos[idx]);
                sink.SubmitHazard(HazardSpec.Cone(
                    bossPos, facing, 24f, halfAngle, startSec, _activationSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: otherIds[idx], id: (uint)(72300 + k), dangerWeight: 4f, actionId: AidEscelonsFall));
            }
        }

        private static bool WillHaveSlashVulnAtWave(in EncounterWorldView world, ulong entityId, float waveTimeLeftSec)
        {
            if (!world.TryGetStatus(entityId, SidSlashResDown, out var status))
                return false;
            return status.RemainingSec > MathF.Max(0f, waveTimeLeftSec) - 0.15f;
        }

        private static float PickSafeBaitAngle(float preferredAngle, ReadOnlySpan<float> fellowAngles, float minSepRad)
        {
            if (IsAngleClear(preferredAngle, fellowAngles, minSepRad))
                return preferredAngle;

            var bestAngle = preferredAngle;
            var bestScore = float.MaxValue;
            for (var step = 0; step < 24; step++)
            {
                var candidate = -MathF.PI + step * (MathF.Tau / 24f);
                if (!IsAngleClear(candidate, fellowAngles, minSepRad))
                    continue;
                var diff = MathF.Abs(NormalizeAngle(candidate - preferredAngle));
                if (diff < bestScore)
                {
                    bestScore = diff;
                    bestAngle = candidate;
                }
            }
            return bestAngle;
        }

        private static bool IsAngleClear(float angle, ReadOnlySpan<float> others, float minSepRad)
        {
            for (var i = 0; i < others.Length; i++)
            {
                if (MathF.Abs(NormalizeAngle(angle - others[i])) < minSepRad)
                    return false;
            }
            return true;
        }

        private static float NormalizeAngle(float rad)
        {
            while (rad > MathF.PI) rad -= MathF.Tau;
            while (rad < -MathF.PI) rad += MathF.Tau;
            return rad;
        }

        private void PopWave(float nowSec)
        {
            _lastWaveSec = nowSec;
            if (_orderCount > 0)
            {
                _orderCount--;
                for (var i = 0; i < _orderCount; i++)
                    _order[i] = _order[i + 1];
            }
            if (_orderCount > 0)
                _activationSec = nowSec + WaveIntervalSec;
            else
                _anchoredFromCast = false;
        }
    }

    // -------------------------------------------------------------------------
    // StockBreak (Icon 590: 4-hit 8-man stack radius 6)
    // -------------------------------------------------------------------------
    private sealed class StockBreakComponent : EncounterComponent
    {
        private ulong _targetId;
        private float _startSec;
        private float _endSec;
        private int _hits;

        public StockBreakComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _targetId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
            _hits = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidStockBreak1);
            sink.RegisterOwnedActionId(AidStockBreak2);
            sink.RegisterOwnedActionId(AidStockBreak3);
            sink.RegisterOwnedActionId(AidStockBreak4);
            sink.RegisterOwnedHeadmarkerId(IconStockBreak);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconStockBreak)
            {
                _targetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                _startSec = nowSec;
                _endSec = nowSec + 8.2f;
                _hits = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidStockBreak1 or AidStockBreak2 or AidStockBreak3)
                _hits++;
            else if (cast.ActionId == AidStockBreak4)
            {
                _hits++;
                _targetId = 0UL;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_targetId != 0UL && world.NowSec > _endSec + 1.5f)
                _targetId = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_targetId == 0UL || !world.TryFindActor(_targetId, out var target))
                return;
            if (_targetId == world.Player.EntityId)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = _targetId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = AidStockBreak1,
                    TriggerAtSec = _endSec,
                    Severity = 3,
                    HintCode = "stock_break_target"
                });
                return;
            }
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = target.PosXZ,
                RadiusYalms = 6f,
                TargetEntityId = _targetId,
                IsPartyStack = true,
                Weight = 4.5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true
            });
        }
    }

    // -------------------------------------------------------------------------
    // AlexandrianThunderII (3 rotating 45-deg cones, 10 deg/s CW/CCW, 15 steps)
    // -------------------------------------------------------------------------
    private sealed class AlexandrianThunderIIComponent : EncounterComponent
    {
        private readonly float[] _pendingAngles = new float[3];
        private int _pendingCount;
        private readonly float[] _seqAngles = new float[3];
        private int _seqCount;
        private int _stepsLeft;
        private float _incrementRad;
        private float _nextSec;
        private bool _hasDir;
        private bool _clockwise;
        private int _casts;

        public bool IsActive => _seqCount > 0;
        public float NextHitSec => _nextSec;
        public float EstimatedFinishSec => _seqCount > 0 ? _nextSec + Math.Max(0, _stepsLeft - 1) * 1.0f : 0f;

        public AlexandrianThunderIIComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _pendingCount = 0;
            _seqCount = 0;
            _stepsLeft = 0;
            _incrementRad = 0f;
            _nextSec = 0f;
            _hasDir = false;
            _casts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAlexandrianThunderIIVisual);
            sink.RegisterOwnedActionId(AidAlexandrianThunderIIFirst);
            sink.RegisterOwnedActionId(AidAlexandrianThunderIIRepeat);
            sink.RegisterOwnedHeadmarkerId(IconRotateCW);
            sink.RegisterOwnedHeadmarkerId(IconRotateCCW);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is not (IconRotateCW or IconRotateCCW))
                return;
            _clockwise = iconId == IconRotateCW;
            _hasDir = true;
            _incrementRad = (_clockwise ? -10f : 10f) * DegToRad;
            if (_nextSec <= nowSec)
                _nextSec = nowSec + 5.7f;
            _casts = 0;
            InitIfReady();
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAlexandrianThunderIIFirst && _pendingCount < 3)
            {
                if (cast.EndSec > nowSec)
                    _nextSec = cast.EndSec;
                _pendingAngles[_pendingCount++] = cast.RotationRad;
                InitIfReady();
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidAlexandrianThunderIIFirst or AidAlexandrianThunderIIRepeat))
                return;
            _casts++;
            if (_casts % 3 == 0 && _stepsLeft > 0)
            {
                _stepsLeft--;
                for (var i = 0; i < _seqCount; i++)
                    _seqAngles[i] += _incrementRad;
                _nextSec = nowSec + 1f;
                if (_stepsLeft == 0)
                {
                    _seqCount = 0;
                    _hasDir = false;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_seqCount > 0 && world.NowSec > _nextSec + 2.5f)
            {
                _seqCount = 0;
                _hasDir = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_hasDir && _casts == 0)
            {
                var tiles = Module.FindComponent<FloorTilesAndArenaComponent>();
                var safePos = ComputeSafeStartPosition(in world, tiles);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = safePos,
                    RadiusYalms = 2f,
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = _nextSec
                });
            }

            if (_seqCount == 0)
                return;

            var halfAngle = 22.5f * DegToRad;
            var startSec = MathF.Max(world.NowSec, _nextSec - SnapshotWindowSec);
            for (var i = 0; i < _seqCount; i++)
            {
                var h0 = HazardSpec.Cone(ArenaCenterXZ, _seqAngles[i], 24f, halfAngle, startSec, _nextSec, id: (uint)(72400 + i), dangerWeight: 4f, isRotating: true, angularVelocityRadPerSec: _incrementRad, motionRefSec: _nextSec, actionId: AidAlexandrianThunderIIFirst);
                sink.SubmitHazard(in h0);
                if (_stepsLeft >= 2)
                {
                    var h1 = HazardSpec.Cone(ArenaCenterXZ, _seqAngles[i] + _incrementRad, 24f, halfAngle, _nextSec, _nextSec + 1f, id: (uint)(72410 + i), dangerWeight: 3.5f, actionId: AidAlexandrianThunderIIRepeat);
                    sink.SubmitFutureHazard(in h1);
                }
                if (_stepsLeft >= 3)
                {
                    var h2 = HazardSpec.Cone(ArenaCenterXZ, _seqAngles[i] + 2f * _incrementRad, 24f, halfAngle, _nextSec + 1f, _nextSec + 2f, id: (uint)(72420 + i), dangerWeight: 3f, actionId: AidAlexandrianThunderIIRepeat);
                    sink.SubmitFutureHazard(in h2);
                }
            }
        }

        private Vector2 ComputeSafeStartPosition(in EncounterWorldView world, FloorTilesAndArenaComponent? tiles)
        {
            var angleCount = _seqCount > 0 ? _seqCount : _pendingCount;
            var angles = _seqCount > 0 ? _seqAngles : _pendingAngles;
            var coneClearanceRad = 22.5f * DegToRad + 0.08f;
            // Offset toward the trailing edge of the safe gap so the player chases smoothly behind the rotating cone.
            var angleOffsetRad = (_clockwise ? 7.5f : -7.5f) * DegToRad;
            var nextTileDelta = _clockwise ? 1 : 7;

            var found = false;
            var bestScore = float.MaxValue;
            var bestPos = ArenaCenterXZ + new Vector2(0f, -5f);

            for (var t = 0; t < 8; t++)
            {
                var candAngle = NormalizeAngleRad(TileAnglesRad[t] + angleOffsetRad);
                var clearStep0 = true;
                var clearStep1 = true;
                for (var c = 0; c < angleCount; c++)
                {
                    if (MathF.Abs(NormalizeAngleRad(candAngle - angles[c])) < coneClearanceRad)
                    {
                        clearStep0 = false;
                        break;
                    }
                    if (MathF.Abs(NormalizeAngleRad(candAngle - (angles[c] + _incrementRad))) < coneClearanceRad)
                        clearStep1 = false;
                }
                if (angleCount > 0 && !clearStep0)
                    continue;

                var nextT = (t + nextTileDelta) & 7;
                for (var ring = 0; ring < 2; ring++)
                {
                    var isOuter = ring == 1;
                    var tileActive = tiles != null && (isOuter ? tiles.OuterActive[t] : tiles.InnerActive[t]);
                    if (tileActive)
                        continue;

                    var nextTileActive = tiles != null && (isOuter ? tiles.OuterActive[nextT] : tiles.InnerActive[nextT]);
                    var r = isOuter ? 11.5f : 5.2f;
                    var candPos = ArenaCenterXZ + MechanicsMath.DirectionFromFacing(candAngle) * r;
                    var dist = Vector2.Distance(world.Player.PosXZ, candPos);
                    var score = dist
                        + (clearStep1 ? 0f : 40f)
                        + (nextTileActive ? 20f : 0f)
                        + (isOuter ? 2f : 0f);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPos = candPos;
                        found = true;
                    }
                }
            }

            if (found)
                return bestPos;

            // Fallback when all rose tiles or cone angles overlap: pick any cone-safe spot on the outer ring.
            for (var step = 0; step < 24; step++)
            {
                var candAngle = -MathF.PI + step * (MathF.Tau / 24f);
                var clear = true;
                for (var c = 0; c < angleCount; c++)
                {
                    if (MathF.Abs(NormalizeAngleRad(candAngle - angles[c])) < coneClearanceRad)
                    {
                        clear = false;
                        break;
                    }
                }
                if (!clear)
                    continue;
                var candPos = ArenaCenterXZ + MechanicsMath.DirectionFromFacing(candAngle) * 11.5f;
                var dist = Vector2.Distance(world.Player.PosXZ, candPos);
                if (dist < bestScore)
                {
                    bestScore = dist;
                    bestPos = candPos;
                }
            }
            return bestPos;
        }

        private void InitIfReady()
        {
            if (_pendingCount == 3 && _hasDir && _seqCount == 0)
            {
                for (var i = 0; i < 3; i++)
                    _seqAngles[i] = _pendingAngles[i];
                _seqCount = 3;
                _stepsLeft = 15;
                _pendingCount = 0;
            }
        }
    }

    // -------------------------------------------------------------------------
    // AlexandrianThunderIV (In/Out 8y circle or 8..24y donut)
    // -------------------------------------------------------------------------
    private sealed class AlexandrianThunderIVComponent : EncounterComponent
    {
        private struct Entry
        {
            public bool IsDonut;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[2];
        private int _count;

        public AlexandrianThunderIVComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAlexandrianThunderIVCircle);
            sink.RegisterOwnedActionId(AidAlexandrianThunderIVDonut);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidAlexandrianThunderIVCircle or AidAlexandrianThunderIVDonut))
                return;
            if (_count < _entries.Length)
            {
                _entries[_count++] = new Entry
                {
                    IsDonut = cast.ActionId == AidAlexandrianThunderIVDonut,
                    PosXZ = cast.LocationXZ,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.7f
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAlexandrianThunderIVCircle or AidAlexandrianThunderIVDonut && _count > 0)
            {
                _count--;
                _entries[0] = _entries[1];
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_count > 0 && world.NowSec > _entries[0].EndSec + 0.5f)
            {
                _count--;
                _entries[0] = _entries[1];
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var firstStartSec = MathF.Max(world.NowSec, _entries[0].EndSec - SnapshotWindowSec);
            var first = _entries[0].IsDonut
                ? HazardSpec.Donut(_entries[0].PosXZ, 8f, 24f, firstStartSec, _entries[0].EndSec, id: 72450u, dangerWeight: 4.5f, actionId: AidAlexandrianThunderIVDonut)
                : HazardSpec.Circle(_entries[0].PosXZ, 8f, firstStartSec, _entries[0].EndSec, id: 72450u, dangerWeight: 4.5f, actionId: AidAlexandrianThunderIVCircle);
            sink.SubmitHazard(in first);
            if (_count >= 2)
            {
                var second = _entries[1].IsDonut
                    ? HazardSpec.Donut(_entries[1].PosXZ, 8f, 24f, _entries[0].EndSec, _entries[1].EndSec, id: 72451u, dangerWeight: 3.5f, actionId: AidAlexandrianThunderIVDonut)
                    : HazardSpec.Circle(_entries[1].PosXZ, 8f, _entries[0].EndSec, _entries[1].EndSec, id: 72451u, dangerWeight: 3.5f, actionId: AidAlexandrianThunderIVCircle);
                sink.SubmitFutureHazard(in second);
            }
        }
    }

    // -------------------------------------------------------------------------
    // AlexandrianThunderIIISpread (Icon 596 + AID 43236: 4y spread + rose-tile avoidance)
    // -------------------------------------------------------------------------
    private sealed class AlexandrianThunderIIISpreadComponent : EncounterComponent
    {
        private const int MaxSpreads = 8;
        private const float SpreadRadiusYalms = 4.5f;

        private struct SpreadEntry
        {
            public ulong CasterId;
            public ulong TargetId;
            public float EndSec;
        }

        private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
        private int _count;

        public AlexandrianThunderIIISpreadComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_spreads, 0, MaxSpreads);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAlexandrianThunderIIISpread);
            sink.RegisterOwnedHeadmarkerId(IconAlexandrianThunderIII);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconAlexandrianThunderIII)
                return;
            var targetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (targetId == 0UL)
                return;
            UpsertSpread(0UL, targetId, nowSec + 5.5f);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAlexandrianThunderIIISpread)
                return;
            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (targetId == 0UL)
                return;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
            UpsertSpread(caster.EntityId, targetId, endSec);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAlexandrianThunderIIISpread)
                RemoveByCasterOrTarget(caster.EntityId, cast.TargetEntityId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAlexandrianThunderIIISpread)
                RemoveByCasterOrTarget(caster.EntityId, cast.TargetEntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAlexandrianThunderIIISpread)
                RemoveByCasterOrTarget(caster.EntityId, cast.TargetEntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _spreads[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var selfId = world.Player.EntityId;
            var selfTargeted = false;
            var selfEndSec = 0f;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _spreads[i];
                if (s.TargetId == selfId)
                {
                    selfTargeted = true;
                    if (s.EndSec > selfEndSec)
                        selfEndSec = s.EndSec;
                    continue;
                }
                if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                    continue;
                var startSec = MathF.Max(world.NowSec, s.EndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ, SpreadRadiusYalms, startSec, s.EndSec,
                    HazardCertainty.DeterministicStatic, s.TargetId,
                    AidAlexandrianThunderIIISpread ^ (uint)(i + 1),
                    dangerWeight: 3.0f, actionId: AidAlexandrianThunderIIISpread));
            }

            if (!selfTargeted)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage,
                TargetEntityId = selfId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                ActionOrStatusId = AidAlexandrianThunderIIISpread,
                TriggerAtSec = selfEndSec,
                Severity = 3,
                HintCode = "thunder3_spread_self"
            });

            // Keep Thunder III spread carriers off active rose tiles (4y hit chains lightning across rose floor).
            var tiles = Module.FindComponent<FloorTilesAndArenaComponent>();
            if (tiles == null)
                return;
            var hasAnyRoseTile = false;
            for (var t = 0; t < 8; t++)
            {
                if (tiles.InnerActive[t] || tiles.OuterActive[t])
                {
                    hasAnyRoseTile = true;
                    break;
                }
            }
            if (!hasAnyRoseTile)
                return;

            var bestPos = Vector2.Zero;
            var bestScore = float.MaxValue;
            var halfCone = 22.5f * DegToRad;
            for (var t = 0; t < 8; t++)
            {
                for (var ring = 0; ring < 2; ring++)
                {
                    var isOuter = ring == 1;
                    if (isOuter ? tiles.OuterActive[t] : tiles.InnerActive[t])
                        continue;
                    var r = isOuter ? 12.5f : 5.0f;
                    var cand = ArenaCenterXZ + MechanicsMath.DirectionFromFacing(TileAnglesRad[t]) * r;
                    var touchesRose = false;
                    for (var rt = 0; rt < 8; rt++)
                    {
                        if (tiles.InnerActive[rt] && CircleIntersectsDonutSector(cand, 4f, ArenaCenterXZ, 2f, 8f, TileAnglesRad[rt], halfCone))
                        {
                            touchesRose = true;
                            break;
                        }
                        if (tiles.OuterActive[rt] && CircleIntersectsDonutSector(cand, 4f, ArenaCenterXZ, 8f, 16f, TileAnglesRad[rt], halfCone))
                        {
                            touchesRose = true;
                            break;
                        }
                    }
                    var score = Vector2.Distance(world.Player.PosXZ, cand) + (touchesRose ? 30f : 0f);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPos = cand;
                    }
                }
            }

            if (bestScore < float.MaxValue)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = bestPos,
                    RadiusYalms = 2.0f,
                    Weight = 4.5f,
                    StartSec = world.NowSec,
                    EndSec = selfEndSec,
                    IsMandatory = true
                });
            }
        }

        private void UpsertSpread(ulong casterId, ulong targetId, float endSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_spreads[i].TargetId == targetId)
                {
                    if (casterId != 0UL)
                        _spreads[i].CasterId = casterId;
                    _spreads[i].EndSec = endSec;
                    return;
                }
            }
            if (_count < MaxSpreads)
                _spreads[_count++] = new SpreadEntry { CasterId = casterId, TargetId = targetId, EndSec = endSec };
        }

        private void RemoveByCasterOrTarget(ulong casterId, ulong targetId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                var match = (targetId != 0UL && _spreads[i].TargetId == targetId)
                    || (casterId != 0UL && _spreads[i].CasterId == casterId);
                if (match)
                {
                    RemoveAt(i);
                    return;
                }
            }
            if (_count > 0 && targetId == 0UL && casterId == 0UL)
                _count = 0;
        }

        private void RemoveAt(int idx)
        {
            for (var j = idx; j < _count - 1; j++)
                _spreads[j] = _spreads[j + 1];
            _spreads[--_count] = default;
        }
    }

    // -------------------------------------------------------------------------
    // AlexandrianBanishII (Icon 93 + AID 43218: strategy-driven 4x2 partner stacks)
    // -------------------------------------------------------------------------
    private sealed class AlexandrianBanishIIComponent : EncounterComponent
    {
        private const int MaxStacks = 4;

        private struct StackEntry
        {
            public ulong TargetId;
            public float EndSec;
        }

        private readonly StackEntry[] _stacks = new StackEntry[MaxStacks];
        private int _count;

        public AlexandrianBanishIIComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_stacks, 0, MaxStacks);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconAlexandrianBanishII);
            sink.RegisterOwnedActionId(AidAlexandrianBanishII);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconAlexandrianBanishII)
                return;
            var targetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (targetId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_stacks[i].TargetId == targetId)
                {
                    _stacks[i].EndSec = nowSec + 5.8f;
                    return;
                }
            }
            if (_count < MaxStacks)
                _stacks[_count++] = new StackEntry { TargetId = targetId, EndSec = nowSec + 5.8f };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAlexandrianBanishII || _count == 0)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (cast.TargetEntityId != 0UL && _stacks[i].TargetId != cast.TargetEntityId && _count > 1)
                    continue;
                RemoveAt(i);
                return;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _stacks[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var pairOpt = Module.ActiveStrategy.GetOption("banish2.pairs", "support_melee");
            var pairPreset = string.Equals(pairOpt, "clock_adjacent", StringComparison.OrdinalIgnoreCase)
                ? PartnerPairPreset.ClockAdjacent
                : PartnerPairPreset.SupportMelee;

            var selfId = world.Player.EntityId;
            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;

            Span<ulong> ids = stackalloc ulong[MaxStacks];
            Span<Vector2> positions = stackalloc Vector2[MaxStacks];
            Span<PartyPosition> partyPos = stackalloc PartyPosition[MaxStacks];
            Span<int> slotsIdx = stackalloc int[MaxStacks];
            Span<float> ends = stackalloc float[MaxStacks];
            var activeCount = 0;
            var selfCarrierIdx = -1;

            for (var i = 0; i < _count; i++)
            {
                if (!world.TryFindActor(_stacks[i].TargetId, out var target) || target.IsDead)
                    continue;
                if (target.EntityId == selfId)
                    selfCarrierIdx = activeCount;
                ids[activeCount] = target.EntityId;
                positions[activeCount] = target.PosXZ;
                partyPos[activeCount] = target.PartyPosition;
                slotsIdx[activeCount] = target.PartySlot;
                ends[activeCount] = _stacks[i].EndSec;
                activeCount++;
            }

            if (activeCount == 0)
                return;

            if (selfCarrierIdx >= 0)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = selfId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = AidAlexandrianBanishII,
                    TriggerAtSec = ends[selfCarrierIdx],
                    Severity = 3,
                    HintCode = "banish2_stack_carrier"
                });
                for (var c = 0; c < activeCount; c++)
                {
                    if (c == selfCarrierIdx)
                        continue;
                    var startSec = MathF.Max(world.NowSec, ends[c] - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Circle(
                        positions[c], 4.5f, startSec, ends[c],
                        HazardCertainty.DeterministicStatic, ids[c],
                        AidAlexandrianBanishII ^ (uint)(c + 1),
                        dangerWeight: 3.0f, actionId: AidAlexandrianBanishII));
                }
                return;
            }

            var myIdx = -1;
            var stackSlots = default(SlotCandidateBuffer8);
            var earliestEnd = float.PositiveInfinity;
            var allowedMask = PartyBitMask.All8;

            for (var c = 0; c < activeCount; c++)
            {
                if (ends[c] < earliestEnd)
                    earliestEnd = ends[c];
                if ((uint)slotsIdx[c] < 8u)
                    allowedMask = allowedMask.Without(slotsIdx[c]);

                var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                    PartyGroupingMode.PartnerPairs, partyPos[..activeCount], c, out var groupMask, pairPreset);
                if (resolved && selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                    myIdx = c;

                stackSlots[c] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)c,
                    AnchorXZ = positions[c],
                    CoreRadiusYalms = 3.2f,
                    AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                    IsVitalSlot = true,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
            }

            if (myIdx >= 0)
            {
                for (var c = 0; c < activeCount; c++)
                {
                    if (c == myIdx)
                        continue;
                    var startSec = MathF.Max(world.NowSec, ends[c] - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Circle(
                        positions[c], 4.5f, startSec, ends[c],
                        HazardCertainty.DeterministicStatic, ids[c],
                        AidAlexandrianBanishII ^ (uint)(c + 1),
                        dangerWeight: 3.0f, actionId: AidAlexandrianBanishII));
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidAlexandrianBanishII,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)activeCount,
                Slots = stackSlots,
                ResolveAtSec = earliestEnd,
                AllowedPartyMask = allowedMask
            });
        }

        private void RemoveAt(int idx)
        {
            for (var j = idx; j < _count - 1; j++)
                _stacks[j] = _stacks[j + 1];
            _stacks[--_count] = default;
        }
    }

    // -------------------------------------------------------------------------
    // Emblazon (rose marker towers across Bloom III, IV, VI)
    // -------------------------------------------------------------------------
    private sealed class EmblazonComponent : EncounterComponent
    {
        private struct SectorTower
        {
            public bool IsOuter;
            public int TileIdx;
        }

        private readonly SectorTower[] _towers = new SectorTower[4];
        private int _towerCount;
        private float _endSec;
        private byte _allowedMask;
        private readonly ulong[] _allowedIds = new ulong[8];
        private int _allowedCount;
        private int _emblazonCount;
        private bool _pattern2;
        public Vector2 WedgeCenterDirection;

        public EmblazonComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _towerCount = 0;
            _endSec = 0f;
            _allowedMask = 0;
            _allowedCount = 0;
            _emblazonCount = 0;
            _pattern2 = false;
            WedgeCenterDirection = Vector2.Zero;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEmblazonVisual);
            sink.RegisterOwnedActionId(AidEmblazon);
            sink.RegisterOwnedActionId(AidHolyHazardVisual1);
            sink.RegisterOwnedActionId(AidHolyHazardVisual2);
            sink.RegisterOwnedHeadmarkerId(IconEmblazon);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x2F && mapEffect.State == 0x00020001u)
                _pattern2 = true;
            else if (mapEffect.Index == 0x01 && mapEffect.State == 0x00080004u)
                Reset();
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHolyHazardVisual1)
            {
                _towerCount = 0;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f) + 4.5f;
                if (!_pattern2)
                {
                    AddTower(false, (0x2E - 0x2D - 1 + 8) & 7);
                    AddTower(false, (0x2E - 0x2D - 2 + 8) & 7);
                    AddTower(false, (0x32 - 0x2D - 1 + 8) & 7);
                    AddTower(false, (0x32 - 0x2D - 2 + 8) & 7);
                }
                else
                {
                    AddTower(true, (0x15 - 0x14 - 1 + 8) & 7);
                    AddTower(true, (0x15 - 0x14 - 2 + 8) & 7);
                    AddTower(true, (0x19 - 0x14 - 1 + 8) & 7);
                    AddTower(true, (0x19 - 0x14 - 2 + 8) & 7);
                }
            }
            else if (cast.ActionId == AidHolyHazardVisual2)
            {
                _towerCount = 0;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.7f) + 4.5f;
                if (_pattern2)
                {
                    AddTower(false, (0x2F - 0x2D + 1) & 7);
                    AddTower(false, (0x2F - 0x2D + 2) & 7);
                    AddTower(false, (0x33 - 0x2D + 1) & 7);
                    AddTower(false, (0x33 - 0x2D + 2) & 7);
                }
                else
                {
                    AddTower(true, (0x16 - 0x14 + 1) & 7);
                    AddTower(true, (0x16 - 0x14 + 2) & 7);
                    AddTower(true, (0x1A - 0x14 + 1) & 7);
                    AddTower(true, (0x1A - 0x14 + 2) & 7);
                }
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconEmblazon)
            {
                RecordIconTarget(_allowedIds, ref _allowedCount, ref _allowedMask, in actor, targetEntityId);
                _emblazonCount++;
                if (_towerCount == 0)
                {
                    var tiles = Module.FindComponent<FloorTilesAndArenaComponent>();
                    if (tiles != null)
                    {
                        var donutTowers = Module.FindComponent<DonutSectorTowersComponent>();
                        var hasDonutTowers = donutTowers != null && donutTowers.HasActiveTowers;
                        _endSec = nowSec + 6.8f;
                        if (hasDonutTowers)
                        {
                            if (tiles.AnalyzeInnerForOuterTowers(out var mid, out var o1, out var o2, out var oMid))
                            {
                                AddTower(false, mid);
                                AddTower(false, o1);
                                AddTower(false, o2);
                                AddTower(false, oMid);
                            }
                        }
                        else if (tiles.Find4ConnectedInactiveWedge(out var t0, out var t1, out var wedgeDir))
                        {
                            WedgeCenterDirection = wedgeDir;
                            AddTower(false, t0);
                            AddTower(true, t0);
                            AddTower(false, t1);
                            AddTower(true, t1);
                        }
                    }
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidEmblazon)
                return;

            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId;
            if (targetId != 0UL && _allowedCount > 1)
            {
                for (var i = _allowedCount - 1; i >= 0; i--)
                {
                    if (_allowedIds[i] == targetId)
                    {
                        var last = --_allowedCount;
                        if (i < last)
                            _allowedIds[i] = _allowedIds[last];
                        _allowedIds[last] = 0UL;
                        break;
                    }
                }
                if (_towerCount > 1)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var bestIdx = -1;
                    var bestDistSq = 25f;
                    for (var i = 0; i < _towerCount; i++)
                    {
                        var r = _towers[i].IsOuter ? 12f : 5f;
                        var anchor = ArenaCenterXZ + MechanicsMath.DirectionFromFacing(TileAnglesRad[_towers[i].TileIdx]) * r;
                        var dSq = Vector2.DistanceSquared(anchor, pos);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }
                    if (bestIdx >= 0)
                    {
                        var rem = _towerCount - bestIdx - 1;
                        if (rem > 0)
                            Array.Copy(_towers, bestIdx + 1, _towers, bestIdx, rem);
                        _towers[--_towerCount] = default;
                    }
                }
                if (_emblazonCount > 0)
                    _emblazonCount--;
                if (_allowedCount > 0 && _towerCount > 0)
                    return;
            }

            _towerCount = 0;
            _allowedMask = 0;
            _allowedCount = 0;
            _emblazonCount = 0;
            _pattern2 = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_towerCount > 0 && world.NowSec > _endSec + 1f)
            {
                _towerCount = 0;
                _allowedMask = 0;
                _allowedCount = 0;
                _emblazonCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var allowedMask = ResolveIconMask(in world, _allowedIds, _allowedCount, _allowedMask);
            var selfSlot = world.PlayerSlot;
            if (_towerCount == 0 || (selfSlot >= 0 && (allowedMask & (1 << selfSlot)) == 0))
                return;
            var towerOpt = Module.ActiveStrategy.GetOption("towers.assignment", "clock_cw");
            var forbidden = (byte)(~allowedMask);
            var slots = default(SlotCandidateBuffer8);
            for (var i = 0; i < _towerCount; i++)
            {
                var isOuter = _towers[i].IsOuter;
                var r = isOuter ? 12f : 5f;
                var anchor = ArenaCenterXZ + MechanicsMath.DirectionFromFacing(TileAnglesRad[_towers[i].TileIdx]) * r;
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = anchor,
                    CoreRadiusYalms = isOuter ? 2.5f : 1.4f,
                    PreferredPosition = GetPreferredClockPositionForTile(_towers[i].TileIdx, towerOpt),
                    AllowedPositions = PartyPositionMask.All,
                    ForbiddenPartyMask = new PartyBitMask(forbidden),
                    IsVitalSlot = true,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
            }
            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = 72500u,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = (byte)_towerCount,
                Slots = slots,
                ResolveAtSec = _endSec,
                AllowedPartyMask = new PartyBitMask(allowedMask),
                IsSingleSoakerTowerSet = true
            });
        }

        private void AddTower(bool isOuter, int tileIdx)
        {
            if (_towerCount < _towers.Length)
                _towers[_towerCount++] = new SectorTower { IsOuter = isOuter, TileIdx = tileIdx };
        }
    }

    // -------------------------------------------------------------------------
    // DonutSectorTowers (Bloom III & VI towers via MapEffect 0x14..0x1B, 0x2D..0x34)
    // -------------------------------------------------------------------------
    private sealed class DonutSectorTowersComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public bool IsOuter;
            public int TileIdx;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[4];
        private int _towerCount;
        private float _endSec;
        private byte _forbiddenMask;
        private readonly ulong[] _forbiddenIds = new ulong[8];
        private int _forbiddenCount;

        public bool HasActiveTowers => _towerCount > 0;

        public DonutSectorTowersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _towerCount = 0;
            _endSec = 0f;
            _forbiddenMask = 0;
            _forbiddenCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidExplosionDonutSectorTower);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconEmblazon)
                RecordIconTarget(_forbiddenIds, ref _forbiddenCount, ref _forbiddenMask, in actor, targetEntityId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidExplosionDonutSectorTower && cast.EndSec > nowSec)
                _endSec = cast.EndSec;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index == 0x01 && mapEffect.State == 0x00080004u)
            {
                Reset();
                return;
            }
            if (mapEffect.State == 0x00080004u && (mapEffect.Index is (>= 0x14 and <= 0x1B) or (>= 0x2D and <= 0x34)))
            {
                var isOuter = mapEffect.Index <= 0x1B;
                var tileIdx = isOuter ? mapEffect.Index - 0x14 : mapEffect.Index - 0x2D;
                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (_towers[i].IsOuter == isOuter && _towers[i].TileIdx == tileIdx)
                    {
                        var rem = _towerCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_towers, i + 1, _towers, i, rem);
                        _towers[--_towerCount] = default;
                        break;
                    }
                }
                if (_towerCount == 0)
                {
                    _forbiddenMask = 0;
                    _forbiddenCount = 0;
                }
                return;
            }
            if (mapEffect.State != 0x00020001u || _towerCount >= _towers.Length)
                return;
            if (mapEffect.Index is >= 0x14 and <= 0x1B)
            {
                _towers[_towerCount++] = new TowerEntry { IsOuter = true, TileIdx = mapEffect.Index - 0x14 };
                _endSec = mapEffect.ObservedAtSec + 13f;
            }
            else if (mapEffect.Index is >= 0x2D and <= 0x34)
            {
                _towers[_towerCount++] = new TowerEntry { IsOuter = false, TileIdx = mapEffect.Index - 0x2D };
                _endSec = mapEffect.ObservedAtSec + 13f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidExplosionDonutSectorTower)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var bestIdx = -1;
            var bestDistSq = 25f;
            for (var i = 0; i < _towerCount; i++)
            {
                var r = _towers[i].IsOuter ? 12f : 5f;
                var anchor = ArenaCenterXZ + MechanicsMath.DirectionFromFacing(TileAnglesRad[_towers[i].TileIdx]) * r;
                var dSq = Vector2.DistanceSquared(anchor, pos);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
            {
                var rem = _towerCount - bestIdx - 1;
                if (rem > 0)
                    Array.Copy(_towers, bestIdx + 1, _towers, bestIdx, rem);
                _towers[--_towerCount] = default;
            }
            else if (_towerCount > 0)
            {
                _towerCount--;
            }
            if (_towerCount == 0)
            {
                _forbiddenMask = 0;
                _forbiddenCount = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_towerCount > 0 && world.NowSec > _endSec + 1f)
            {
                _towerCount = 0;
                _forbiddenMask = 0;
                _forbiddenCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_towerCount == 0)
                return;
            var forbiddenMask = ResolveIconMask(in world, _forbiddenIds, _forbiddenCount, _forbiddenMask);
            var selfSlot = world.PlayerSlot;
            if (selfSlot >= 0 && (forbiddenMask & (1 << selfSlot)) != 0)
                return;
            var towerOpt = Module.ActiveStrategy.GetOption("towers.assignment", "clock_cw");
            var slots = default(SlotCandidateBuffer8);
            for (var i = 0; i < _towerCount; i++)
            {
                var isOuter = _towers[i].IsOuter;
                var r = isOuter ? 12f : 5f;
                var anchor = ArenaCenterXZ + MechanicsMath.DirectionFromFacing(TileAnglesRad[_towers[i].TileIdx]) * r;
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = anchor,
                    CoreRadiusYalms = isOuter ? 2.5f : 1.4f,
                    PreferredPosition = GetPreferredClockPositionForTile(_towers[i].TileIdx, towerOpt),
                    AllowedPositions = PartyPositionMask.All,
                    ForbiddenPartyMask = new PartyBitMask(forbiddenMask),
                    IsVitalSlot = true,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
            }
            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = 72550u,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = (byte)_towerCount,
                Slots = slots,
                ResolveAtSec = _endSec,
                AllowedPartyMask = new PartyBitMask((byte)(~forbiddenMask)),
                IsSingleSoakerTowerSet = true
            });
        }
    }

    // -------------------------------------------------------------------------
    // ThornyVine (Tether 18, SID 445 + pre-chain stack spot from Emblazon wedge)
    // -------------------------------------------------------------------------
    private sealed class ThornyVineComponent : EncounterComponent
    {
        private struct VineTether
        {
            public ulong SourceId;
            public ulong TargetId;
        }

        private readonly VineTether[] _tethers = new VineTether[8];
        private int _tetherCount;
        private bool _active;
        private float _endSec;
        private bool _tethersAssigned;

        public ThornyVineComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
            _tetherCount = 0;
            _tethersAssigned = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEncirclingThorns);
            sink.RegisterOwnedHeadmarkerId(IconThornyVine);
            sink.RegisterOwnedTetherId(TetherThornyVine);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidEncirclingThorns)
            {
                _active = true;
                _tethersAssigned = false;
                _tetherCount = 0;
                _endSec = nowSec + 8f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidThornyVine)
            {
                _active = true;
                _endSec = nowSec + MathF.Max(1f, status.RemainingSec);
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherThornyVine)
                return;
            _tethersAssigned = true;
            _active = true;
            _endSec = nowSec + 6f;
            var srcId = source.EntityId;
            var dstId = tether.TargetEntityId;
            if (srcId == 0UL || dstId == 0UL)
                return;
            for (var i = 0; i < _tetherCount; i++)
            {
                if ((_tethers[i].SourceId == srcId && _tethers[i].TargetId == dstId)
                    || (_tethers[i].SourceId == dstId && _tethers[i].TargetId == srcId))
                    return;
            }
            if (_tetherCount < _tethers.Length)
                _tethers[_tetherCount++] = new VineTether { SourceId = srcId, TargetId = dstId };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherThornyVine)
                return;
            var srcId = source.EntityId;
            var dstId = tether.TargetEntityId;
            if (srcId == 0UL && dstId == 0UL)
            {
                _tetherCount = 0;
            }
            else
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    var match = dstId != 0UL
                        ? ((_tethers[i].SourceId == srcId && _tethers[i].TargetId == dstId)
                            || (_tethers[i].SourceId == dstId && _tethers[i].TargetId == srcId))
                        : (_tethers[i].SourceId == srcId || _tethers[i].TargetId == srcId);
                    if (match)
                        _tethers[i] = _tethers[--_tetherCount];
                }
            }
            if (_tetherCount == 0 && _tethersAssigned)
            {
                _active = false;
                _tethersAssigned = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
            {
                _active = false;
                _tethersAssigned = false;
                _tetherCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            if (!_tethersAssigned)
            {
                var emblazon = Module.FindComponent<EmblazonComponent>();
                if (emblazon != null && emblazon.WedgeCenterDirection != Vector2.Zero)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ArenaCenterXZ - emblazon.WedgeCenterDirection * 5f,
                        RadiusYalms = 3f,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = _endSec
                    });
                }
                return;
            }

            var selfId = world.Player.EntityId;
            var partnerId = 0UL;
            for (var i = 0; i < _tetherCount; i++)
            {
                if (_tethers[i].SourceId == selfId)
                {
                    partnerId = _tethers[i].TargetId;
                    break;
                }
                if (_tethers[i].TargetId == selfId)
                {
                    partnerId = _tethers[i].SourceId;
                    break;
                }
            }

            if (partnerId != 0UL && world.TryFindActor(partnerId, out var partner))
            {
                sink.SubmitCoupledBand(new CoupledBandSpec
                {
                    RuleId = 72600u,
                    Kind = CoupledBandKind.PairDistanceBand,
                    PartnerEntityId = partner.EntityId,
                    AnchorXZ = partner.PosXZ,
                    MinDistanceYalms = 25f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    Weight = 8f
                });
            }
        }
    }

    // -------------------------------------------------------------------------
    // AlexandrianBanishIII (Icon 597, connected-tile chain spread + target hint)
    // -------------------------------------------------------------------------
    private sealed class AlexandrianBanishIIIComponent : EncounterComponent
    {
        private bool _active;
        private ulong _targetId;
        private int _targetSlot = -1;
        private float _endSec;
        private readonly byte[] _longestChain = new byte[16];
        private int _longestLen;

        public AlexandrianBanishIIIComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _targetSlot = -1;
            _endSec = 0f;
            _longestLen = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAlexandrianBanishIIIVisual);
            sink.RegisterOwnedActionId(AidAlexandrianBanishIII);
            sink.RegisterOwnedHeadmarkerId(IconAlexandrianBanishIII);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAlexandrianBanishIIIVisual && _active)
            {
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.1f;
                _endSec = castEnd + 0.75f;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconAlexandrianBanishIII)
                return;
            _active = true;
            _targetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            _targetSlot = _targetId == actor.EntityId ? actor.PartySlot : -1;
            _endSec = nowSec + 5.0f;

            var tiles = Module.FindComponent<FloorTilesAndArenaComponent>();
            if (tiles != null)
                _longestLen = tiles.GetLongestActiveChain(_longestChain);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAlexandrianBanishIII)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var selfId = world.Player.EntityId;
            var targetSlot = world.TryFindPartySlot(_targetId, out var resolvedSlot) ? resolvedSlot : _targetSlot;
            if (_targetId == selfId || (targetSlot >= 0 && world.PlayerSlot == targetSlot))
            {
                if (_longestLen > 0)
                {
                    for (var i = 0; i < 16; i++)
                    {
                        if (_longestChain[i] == 0)
                            continue;
                        var isOuter = i >= 8;
                        var tile = i & 7;
                        var r = isOuter ? 12f : 5f;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = ArenaCenterXZ + MechanicsMath.DirectionFromFacing(TileAnglesRad[tile]) * r,
                            RadiusYalms = isOuter ? 2.5f : 1.4f,
                            Weight = 4.5f,
                            StartSec = world.NowSec,
                            EndSec = _endSec,
                            IsMandatory = true
                        });
                        break;
                    }
                }
                return;
            }

            if (!world.TryFindActor(_targetId, out var target))
                return;

            var startSec = MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
            sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, 4f, startSec, _endSec, id: 72700u, dangerWeight: 4f, actionId: AidAlexandrianBanishIII));

            var tiles = Module.FindComponent<FloorTilesAndArenaComponent>();
            if (tiles == null)
                return;

            Span<bool> activeTiles = stackalloc bool[16];
            Span<bool> visited = stackalloc bool[16];
            Span<int> stack = stackalloc int[16];
            var halfCone = 22.5f * DegToRad;

            for (var i = 0; i < 8; i++)
            {
                activeTiles[i] = tiles.InnerActive[i];
                activeTiles[i + 8] = tiles.OuterActive[i];
            }

            for (var start = 0; start < 16; start++)
            {
                if (visited[start] || !activeTiles[start])
                    continue;
                var isOuter = start >= 8;
                var idx = start & 7;
                if (!CircleIntersectsDonutSector(target.PosXZ, 4f, ArenaCenterXZ, isOuter ? 8f : 2f, isOuter ? 16f : 8f, TileAnglesRad[idx], halfCone))
                    continue;

                var sp = 0;
                stack[sp++] = start;
                while (sp > 0)
                {
                    var id = stack[--sp];
                    if (visited[id] || !activeTiles[id])
                        continue;
                    visited[id] = true;
                    var ring = id >= 8 ? 1 : 0;
                    var j = id & 7;
                    var h = MakeDonutSectorHazard(
                        ArenaCenterXZ, TileAnglesRad[j], ring == 0 ? 2f : 8f, ring == 0 ? 8f : 16f, halfCone,
                        startSec, _endSec, (uint)(72710 + id), 4f, AidAlexandrianBanishIII);
                    sink.SubmitHazard(in h);

                    var prev = ((j + 7) & 7) + ring * 8;
                    var next = ((j + 1) & 7) + ring * 8;
                    var other = j + (1 - ring) * 8;
                    if (!visited[prev] && activeTiles[prev]) stack[sp++] = prev;
                    if (!visited[next] && activeTiles[next]) stack[sp++] = next;
                    if (!visited[other] && activeTiles[other]) stack[sp++] = other;
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // ValorousAscensionRect (BriarThorn timeline 0x11DB -> 40x8 rect, AID 43210)
    // -------------------------------------------------------------------------
    private sealed class ValorousAscensionComponent : EncounterComponent
    {
        private struct RectEntry
        {
            public Vector2 PosXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly RectEntry[] _aoes = new RectEntry[4];
        private int _count;

        public ValorousAscensionComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidValorousAscensionRect);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId == 0x11DB && actor.DataId == OidBriarThorn && _count < _aoes.Length)
            {
                _aoes[_count++] = new RectEntry
                {
                    PosXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + 10.9f
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidValorousAscensionRect && _count > 0)
            {
                _count--;
                for (var i = 0; i < _count; i++)
                    _aoes[i] = _aoes[i + 1];
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_count > 0 && world.NowSec > _aoes[0].EndSec + 0.5f)
            {
                _count--;
                for (var i = 0; i < _count; i++)
                    _aoes[i] = _aoes[i + 1];
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var emitCount = Math.Min(_count, 2);
            for (var i = 0; i < emitCount; i++)
            {
                var startSec = MathF.Max(world.NowSec, _aoes[i].EndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    _aoes[i].PosXZ, _aoes[i].FacingRad, 40f, 4f,
                    startSec, _aoes[i].EndSec, id: (uint)(72800 + i), dangerWeight: 4f, actionId: AidValorousAscensionRect));
            }
        }
    }
}
