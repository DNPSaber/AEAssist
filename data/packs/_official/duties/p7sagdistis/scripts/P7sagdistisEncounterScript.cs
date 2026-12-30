using System;
using System.Collections.Generic;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P7sagdistis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 877 for duty 'p7sagdistis' (Territory 1086).
/// </summary>
public sealed class P7sagdistisEncounterScript : EcsEncounterModule
{
    public const string Key = "p7sagdistis";
    public const uint MapTerritoryId = 1086u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P7sagdistisEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P7SAgdistis/P7S.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3A2Du, 10, isBoss: true);
        b.SimpleAoe(30754u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30757u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30759u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30752u, HazardShape.Donut, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30751u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Dispersed/Condensed Aero tankbusters
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30774u, severity: 5, hintCode: "condensed_aero");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30775u, severity: 5, hintCode: "dispersed_aero_aoe");
        // Inviolate Bonds and Purgation status debuffs
        b.Status(3308u, 1308); // InviolateWinds1
        b.Status(3309u, 1309); // HolyBonds1
        b.Status(3310u, 1310); // PurgatoryWinds1
        b.Status(3311u, 1311); // HolyPurgation1
        b.Status(3391u, 1391); // PurgatoryWinds2
        b.Status(3392u, 1392); // PurgatoryWinds3
        b.Status(3393u, 1393); // PurgatoryWinds4
        b.Status(3394u, 1394); // HolyPurgation2
        b.Status(3395u, 1395); // HolyPurgation3
        b.Status(3396u, 1396); // HolyPurgation4
        b.Status(3397u, 1397); // InviolateWinds2
        b.Status(3398u, 1398); // HolyBonds2
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BorderComponent(this));
        ActivatePersistentComponent(new InviolateBondsPurgationComponent(this));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30779u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, minSize: 4, maxSize: 4, groupingMode: PartyGroupingMode.LightParty));
        ActivatePersistentComponent(new KnockbackComponent(this, 30772u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30770u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 31243u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30748u, 6f, minSize: 4, maxSize: 4, groupingMode: PartyGroupingMode.LightParty));
        ActivatePersistentComponent(new ExaflareComponent(this, 30767u, 30768u, radiusYalms: 7f, stepDistanceYalms: 7f, intervalSec: 2f, totalExplosions: 5));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 30776u, iconId: 0u));
    }

    private sealed class InviolateBondsPurgationComponent : EncounterComponent
    {
        private readonly float[] _windEnd = new float[8];
        private readonly float[] _holyEnd = new float[8];
        private PartyBitMask _windMask;
        private PartyBitMask _holyMask;

        public InviolateBondsPurgationComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_windEnd, 0, 8);
            Array.Clear(_holyEnd, 0, 8);
            _windMask = PartyBitMask.Empty;
            _holyMask = PartyBitMask.Empty;
        }

        private static bool IsWindStatus(uint sid) => sid is 3308u or 3397u or 3310u or 3391u or 3392u or 3393u;
        private static bool IsHolyStatus(uint sid) => sid is 3309u or 3398u or 3311u or 3394u or 3395u or 3396u;

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            var endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            if (IsWindStatus(status.StatusId))
            {
                _windMask = _windMask.With(slot);
                if (_windEnd[slot] <= nowSec || endSec < _windEnd[slot])
                    _windEnd[slot] = endSec;
            }
            else if (IsHolyStatus(status.StatusId))
            {
                _holyMask = _holyMask.With(slot);
                if (_holyEnd[slot] <= nowSec || endSec < _holyEnd[slot])
                    _holyEnd[slot] = endSec;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            if (IsWindStatus(status.StatusId))
            {
                _windMask = _windMask.Without(slot);
                _windEnd[slot] = 0f;
            }
            else if (IsHolyStatus(status.StatusId))
            {
                _holyMask = _holyMask.Without(slot);
                _holyEnd[slot] = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            var earliestWind = float.MaxValue;
            var earliestHoly = float.MaxValue;
            for (var s = 0; s < 8; s++)
            {
                if (_windMask.Has(s) && _windEnd[s] > now && _windEnd[s] < earliestWind) earliestWind = _windEnd[s];
                if (_holyMask.Has(s) && _holyEnd[s] > now && _holyEnd[s] < earliestHoly) earliestHoly = _holyEnd[s];
            }

            var earliest = MathF.Min(earliestWind, earliestHoly);
            if (earliest > now + 6.0f)
                return;

            var windowEnd = earliest + 1.5f;
            var activeWindMask = PartyBitMask.Empty;
            if (earliestWind <= windowEnd)
            {
                for (var s = 0; s < 8; s++)
                {
                    if (!_windMask.Has(s) || _windEnd[s] > windowEnd || _windEnd[s] <= now)
                        continue;
                    activeWindMask = activeWindMask.With(s);
                    if (!world.TryGetPartyMember(s, out var pm) || !pm.IsAlive || pm.EntityId == world.Player.EntityId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 6f, now, _windEnd[s],
                        HazardCertainty.AllyOwnedDynamic, pm.EntityId, 30770u + (uint)s, dangerWeight: 2.5f, actionId: 30770u));
                }
            }

            if (earliestHoly <= windowEnd)
            {
                Span<ulong> carrierIds = stackalloc ulong[4];
                Span<Vector2> carrierPos = stackalloc Vector2[4];
                Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[4];
                var carrierCount = 0;
                var selfCarrierIdx = -1;
                var activeHolyMask = PartyBitMask.Empty;
                for (var s = 0; s < 8 && carrierCount < 4; s++)
                {
                    if (!_holyMask.Has(s) || _holyEnd[s] > windowEnd || _holyEnd[s] <= now)
                        continue;
                    if (!world.TryGetPartyMember(s, out var pm) || !pm.IsAlive)
                        continue;
                    if (pm.EntityId == world.Player.EntityId)
                        selfCarrierIdx = carrierCount;
                    carrierIds[carrierCount] = pm.EntityId;
                    carrierPos[carrierCount] = pm.PosXZ;
                    carrierPartyPos[carrierCount] = pm.PartyPosition;
                    activeHolyMask = activeHolyMask.With(s);
                    carrierCount++;
                }

                if (carrierCount > 0)
                {
                    var selfSlot = world.PlayerSlot;
                    var selfIsSpread = (uint)selfSlot < 8u && activeWindMask.Has(selfSlot);
                    if (selfIsSpread)
                    {
                        for (var v = 0; v < carrierCount; v++)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(carrierPos[v], 6f, MathF.Max(now, earliestHoly - 0.35f), earliestHoly,
                                HazardCertainty.DeterministicStatic, carrierIds[v], 30779u + (uint)v, dangerWeight: 3.0f, targetPartyMask: activeWindMask, actionId: 30779u));
                        }
                    }
                    else if (selfCarrierIdx >= 0)
                    {
                        Span<Vector2> otherCenters = stackalloc Vector2[3];
                        var otherCount = 0;
                        for (var v = 0; v < carrierCount; v++)
                        {
                            if (v == selfCarrierIdx)
                                continue;
                            otherCenters[otherCount++] = carrierPos[v];
                            sink.SubmitHazard(HazardSpec.Circle(carrierPos[v], 6f, MathF.Max(now, earliestHoly - 0.35f), earliestHoly,
                                HazardCertainty.DeterministicStatic, carrierIds[v], 30779u + (uint)v, dangerWeight: 3.0f, actionId: 30779u));
                        }
                        var selfGroup = PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, carrierPartyPos[..carrierCount], selfCarrierIdx, out var sg)
                            ? sg
                            : PartyPositionMask.All;
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 6f, activeWindMask | activeHolyMask, carrierIds[..carrierCount],
                                out var gatherCenter, out var gatherRadius,
                                avoidOtherStackCenters: otherCenters[..otherCount],
                                allowedPositions: selfGroup))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = PartyBitMask.All8 & ~activeWindMask,
                                Weight = 5.0f,
                                StartSec = now,
                                EndSec = earliestHoly,
                                IsMandatory = true
                            });
                        }
                    }
                    else if (carrierCount == 1)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = carrierPos[0],
                            RadiusYalms = 4.0f,
                            TargetEntityId = carrierIds[0],
                            IsPartyStack = true,
                            TargetPartyMask = PartyBitMask.All8 & ~activeWindMask & ~activeHolyMask,
                            Weight = 5.0f,
                            StartSec = now,
                            EndSec = earliestHoly,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var slots = default(SlotCandidateBuffer8);
                        var selfPosBit = world.Player.PartyPosition != PartyPosition.None ? world.Player.PartyPosition.ToMask() : PartyPositionMask.None;
                        var myCarrierIdx = -1;
                        var hasGrouping = false;
                        var perSlot = (byte)Math.Clamp((8 - carrierCount) / carrierCount, 1, 3);
                        for (var v = 0; v < carrierCount; v++)
                        {
                            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(PartyGroupingMode.Auto, carrierPartyPos[..carrierCount], v, out var gm);
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (gm & selfPosBit) != PartyPositionMask.None)
                                    myCarrierIdx = v;
                            }
                            slots[v] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)v,
                                AnchorXZ = carrierPos[v],
                                CoreRadiusYalms = 4.0f,
                                AllowedPositions = resolved ? gm : PartyPositionMask.All,
                                ForbiddenPartyMask = activeWindMask | activeHolyMask,
                                IsVitalSlot = true,
                                MinSoakers = perSlot,
                                MaxSoakers = perSlot
                            };
                        }
                        if (hasGrouping && myCarrierIdx >= 0)
                        {
                            for (var v = 0; v < carrierCount; v++)
                            {
                                if (v == myCarrierIdx)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(carrierPos[v], 6f, MathF.Max(now, earliestHoly - 0.35f), earliestHoly,
                                    HazardCertainty.DeterministicStatic, carrierIds[v], 30779u + (uint)v, dangerWeight: 3.0f, actionId: 30779u));
                            }
                        }
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = 30779u,
                            StageIndex = 1,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)carrierCount,
                            Slots = slots,
                            ResolveAtSec = earliestHoly,
                            AllowedPartyMask = PartyBitMask.All8 & ~activeWindMask & ~activeHolyMask
                        });
                    }
                }
            }
        }
    }

    private sealed class BorderComponent : EncounterComponent
    {
        private const ushort ModIdBorder = 10;
        private const short ModPrioBorder = 20;
        private const float IslandRadius = 10f;
        private static readonly Vector2 CenterNW = new(85.71058f, 91.75f);
        private static readonly Vector2 CenterS = new(100f, 116.5f);
        private static readonly Vector2 CenterNE = new(114.28942f, 91.75f);
        private static readonly Vector2 ArenaCenter = new(100f, 100f);

        private static readonly ArenaBoundsSpec IslandNW = ArenaBoundsSpec.Circle(CenterNW, IslandRadius);
        private static readonly ArenaBoundsSpec IslandS = ArenaBoundsSpec.Circle(CenterS, IslandRadius);
        private static readonly ArenaBoundsSpec IslandNE = ArenaBoundsSpec.Circle(CenterNE, IslandRadius);

        private static readonly Vector2[] PolyNW = MakeCircle(CenterNW, IslandRadius, 32);
        private static readonly Vector2[] PolyS = MakeCircle(CenterS, IslandRadius, 32);
        private static readonly Vector2[] PolyNE = MakeCircle(CenterNE, IslandRadius, 32);
        private static readonly Vector2[] BridgeN = MakeBridge(CenterNW, CenterNE, 4f);
        private static readonly Vector2[] BridgeW = MakeBridge(CenterNW, CenterS, 4f);
        private static readonly Vector2[] BridgeE = MakeBridge(CenterNE, CenterS, 4f);
        private static readonly Vector2[] BridgeCenterY = MakeCenterBridgeY(4f);

        private bool _splitActive;
        private bool _bridgeN;
        private bool _bridgeEW;
        private bool _bridgeCenter;

        public BorderComponent(EncounterModule module) : base(module) { }

        private static Vector2[] MakeCircle(Vector2 center, float radius, int sides)
        {
            var pts = new Vector2[sides];
            var step = (MathF.PI * 2f) / sides;
            for (var i = 0; i < sides; i++)
            {
                var (sin, cos) = MathF.SinCos(i * step);
                pts[i] = new Vector2(center.X + (radius * sin), center.Y + (radius * cos));
            }
            return pts;
        }

        private static Vector2[] MakeBridge(Vector2 a, Vector2 b, float halfWidth)
        {
            var dir = b - a;
            var len = dir.Length();
            if (len < 1e-4f)
                return [a, a, a];
            var unit = dir / len;
            // Trim bridge endpoints inside island rims (1.5y overlap) so ComplexPolygonArena.SignedDistance
            // never sees internal edges intersecting island centers.
            var trim = MathF.Min(IslandRadius - 1.5f, len * 0.25f);
            var start = a + (unit * trim);
            var end = b - (unit * trim);
            var n = new Vector2(-unit.Y, unit.X) * halfWidth;
            return [start - n, end - n, end + n, start + n];
        }

        private static Vector2[] MakeCenterBridgeY(float halfWidth)
        {
            // Single 9-vertex concave Y-polygon joining ArenaCenter to all 3 islands with 1.5y rim overlap,
            // avoiding internal edges across ArenaCenter or any island center.
            var uNW = Vector2.Normalize(CenterNW - ArenaCenter);
            var uS = Vector2.Normalize(CenterS - ArenaCenter);
            var uNE = Vector2.Normalize(CenterNE - ArenaCenter);
            var nNW = new Vector2(-uNW.Y, uNW.X) * halfWidth;
            var nS = new Vector2(-uS.Y, uS.X) * halfWidth;
            var nNE = new Vector2(-uNE.Y, uNE.X) * halfWidth;

            var trim = IslandRadius - 1.5f;
            var endNW = CenterNW - (uNW * trim);
            var endS = CenterS - (uS * trim);
            var endNE = CenterNE - (uNE * trim);
            var innerRadius = halfWidth / (MathF.Sqrt(3f) * 0.5f);

            return
            [
                endNW + nNW,
                endNW - nNW,
                ArenaCenter - (uNE * innerRadius),
                endS + nS,
                endS - nS,
                ArenaCenter - (uNW * innerRadius),
                endNE + nNE,
                endNE - nNE,
                ArenaCenter - (uS * innerRadius)
            ];
        }

        public override void Reset()
        {
            _splitActive = false;
            _bridgeN = false;
            _bridgeEW = false;
            _bridgeCenter = false;
            Module.ClearArenaModifier(ModIdBorder);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            switch (mapEffect.Index)
            {
                case 0:
                    if (mapEffect.State == 0x00800040u)
                    {
                        _splitActive = true;
                        ApplyBounds();
                    }
                    else if (mapEffect.State == 0x08000004u)
                    {
                        _splitActive = false;
                        _bridgeN = false;
                        _bridgeEW = false;
                        _bridgeCenter = false;
                        Module.ClearArenaModifier(ModIdBorder);
                    }
                    break;
                case 1:
                    if (mapEffect.State == 0x00020001u) { _bridgeN = true; ApplyBounds(); }
                    else if (mapEffect.State == 0x00800004u) { _bridgeN = false; ApplyBounds(); }
                    break;
                case 2:
                    if (mapEffect.State == 0x00020001u) { _bridgeEW = true; ApplyBounds(); }
                    else if (mapEffect.State == 0x00800004u) { _bridgeEW = false; ApplyBounds(); }
                    break;
                case 6:
                    if (mapEffect.State == 0x00020001u) { _bridgeCenter = true; ApplyBounds(); }
                    else if (mapEffect.State == 0x00800004u) { _bridgeCenter = false; ApplyBounds(); }
                    break;
            }
        }

        private void ApplyBounds()
        {
            if (!_splitActive)
                return;
            var parts = new List<Vector2[]>(7) { PolyNW, PolyS, PolyNE };
            if (_bridgeN) parts.Add(BridgeN);
            if (_bridgeEW) { parts.Add(BridgeW); parts.Add(BridgeE); }
            if (_bridgeCenter) parts.Add(BridgeCenterY);
            var bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(parts));
            Module.SetArenaModifier(ModIdBorder, ModPrioBorder, ArenaModifierOp.ReplaceOuter, in bounds);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_splitActive)
                return;
            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = IslandNW, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = IslandS, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 2, Bounds = IslandNE, ElevationY = elevY, IsWalkableNow = true });

            if (_bridgeN)
            {
                sink.SubmitAffordance(new AffordanceSpec { Id = 7001u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 0, ToIslandId = 2, TriggerXZ = new Vector2(95.7f, 91.75f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(104.3f, 91.75f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7002u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 2, ToIslandId = 0, TriggerXZ = new Vector2(104.3f, 91.75f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(95.7f, 91.75f) });
            }
            if (_bridgeEW)
            {
                sink.SubmitAffordance(new AffordanceSpec { Id = 7003u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 0, ToIslandId = 1, TriggerXZ = new Vector2(90.7f, 100.4f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(95f, 107.8f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7004u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 1, ToIslandId = 0, TriggerXZ = new Vector2(95f, 107.8f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(90.7f, 100.4f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7005u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 2, ToIslandId = 1, TriggerXZ = new Vector2(109.3f, 100.4f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(105f, 107.8f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7006u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 1, ToIslandId = 2, TriggerXZ = new Vector2(105f, 107.8f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(109.3f, 100.4f) });
            }
        }
    }
}
