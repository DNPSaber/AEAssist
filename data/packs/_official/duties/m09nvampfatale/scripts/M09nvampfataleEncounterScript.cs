using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M09nvampfatale;

/// <summary>
/// Encounter script for AAC Heavyweight M1 Normal (m09nvampfatale, Territory 1320, CFC 1068).
/// Verified against FFLogs kills 78Vb3HpJaDWGQcTy#5 and PBCHzgJMFtWv3Zxc#72 plus Lumina data.
/// </summary>
public sealed class M09nvampfataleEncounterScript : EcsEncounterModule
{
    public const string Key = "m09nvampfatale";
    public const uint MapTerritoryId = 1320u;

    // Verified M09N actor data IDs (from live kills; excludes M9S-only variants).
    private const uint OidVampFatale = 0x4ADCu;       // 19164: Primary boss
    private const uint OidCoffinmaker = 0x4ADDu;      // 19165: Saw wall helper
    private const uint OidFatalFlail = 0x4ADEu;       // 19166: Barbed Burst source
    private const uint OidFatalSaw = 0x4AE5u;         // 19173: Moving saw voidzone
    private const uint OidLegacyVoidzone = 19174u;    // Retained from base script; pending live check
    private const uint OidFatalBat = 0x4C2Eu;         // 19502: Blast Beat source

    // Verified M09N action IDs: cast shells, instant resolves, and mechanics.
    private const uint AidUnknownB332 = 45874u;
    private const uint AidSadisticScreechCast = 45875u;
    private const uint AidSadisticScreechResolve = 45876u;
    private const uint AidDeadWakeAoe = 45877u;
    private const uint AidCoffinfiller1 = 45878u;
    private const uint AidCoffinfiller2 = 45879u;
    private const uint AidCoffinfiller3 = 45880u;
    private const uint AidGravegrazerWide = 45881u;
    private const uint AidGravegrazerNarrow = 45882u;
    private const uint AidTowerFall = 45883u;
    private const uint AidBarbedBurst = 45885u;
    private const uint AidCrowdKillCast = 45886u;
    private const uint AidCrowdKillResolve = 45887u;
    private const uint AidFinaleFataleCast1 = 45888u;
    private const uint AidFinaleFataleCast2 = 45889u;
    private const uint AidFinaleFataleResolve1 = 45890u;
    private const uint AidFinaleFataleResolve2 = 45891u;
    private const uint AidInsatiableThirstCast = 45892u;
    private const uint AidInsatiableThirstResolve = 45893u;
    private const uint AidPulverizingPulse = 45894u;
    private const uint AidAetherlettingCast = 45895u;
    private const uint AidAetherlettingSpread = 45896u;
    private const uint AidAetherlettingCross = 45897u;
    private const uint AidVampStompCast = 45898u;
    private const uint AidVampStompCircle = 45899u;
    private const uint AidUnknownB34c = 45900u;
    private const uint AidBlastBeat = 45901u;
    private const uint AidHalfMoon1 = 45906u;
    private const uint AidHalfMoon2 = 45907u;
    private const uint AidHalfMoon3 = 45908u;
    private const uint AidHalfMoon4 = 45909u;
    private const uint AidHalfMoon5 = 45910u;
    private const uint AidHalfMoon6 = 45911u;
    private const uint AidHalfMoon7 = 45912u;
    private const uint AidHalfMoon8 = 45913u;
    private const uint AidHardcoreCast = 45914u;
    private const uint AidHardcoreSmall = 45915u;
    private const uint AidHardcoreBig = 45916u;
    private const uint AidBrutalRainCast = 45917u;
    private const uint AidBrutalRainResolve = 45920u;
    private const uint AidVampVoice = 45921u;
    private const uint AidFlayingFryCast = 45922u;
    private const uint AidFlayingFrySpread = 45923u;
    private const uint AidPenetratingPitchCast = 45924u;
    private const uint AidPenetratingPitchStack = 45925u;
    private const uint AidCoffinDeadWakeCast = 46853u;
    private const uint AidCoffinfillerCast = 46854u;
    private const uint AidHalfMoonVisual1 = 48823u;
    private const uint AidHalfMoonVisual2 = 48824u;
    private const uint AidHalfMoonVisual3 = 48825u;
    private const uint AidHalfMoonVisual4 = 48826u;

    // Deliberately NOT owned so AutoHazardSensor keeps tracking Omen 188 (47570u):
    // 47570u (CT=11, ER=40, XA=6, Omen=188:general_x02f).

    // Verified M09N headmarkers (all 6 markers observed in both FFLogs kills).
    private const uint IconBrutalRain = 305u;         // 0x0131: 4-hit party stack -> 45920u
    private const uint IconHardcoreSmall = 344u;      // 0x0158: Tankbuster spread -> 45915u
    private const uint IconFlayingFry = 376u;         // 0x0178: Party spread -> 45923u
    private const uint IconHardcoreBig = 649u;        // 0x0289: Enlarged tankbuster spread -> 45916u
    private const uint IconAetherletting = 655u;      // 0x028F: Party spread -> 45896u
    private const uint IconPenetratingPitch = 656u;   // 0x0290: Party stack -> 45925u

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M09nvampfataleEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M09NVampFatale/M09NVampFatale.cs + M09N FFLogs verification
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidVampFatale, 10, isBoss: true);
        b.Oid(OidCoffinmaker, 20, isBoss: false);
        b.Oid(OidFatalFlail, 20, isBoss: false);
        b.Oid(OidFatalBat, 20, isBoss: false);
        b.SimpleAoe(AidAetherlettingCross, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidPulverizingPulse, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidDeadWakeAoe, HazardShape.Rect, 10f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidBlastBeat, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidVampStompCircle, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidInsatiableThirstCast, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCrowdKillCast, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidBarbedBurst, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFinaleFataleCast1, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFinaleFataleCast2, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVampVoice, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StageFloor(this));
        ActivatePersistentComponent(new VampFataleOwnershipComponent(this));
        ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: OidLegacyVoidzone, dropActionId: 0u, moveHintLength: 7f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: OidFatalSaw, dropActionId: 0u, moveHintLength: 2f));
        ActivatePersistentComponent(new TowerComponent(this, AidTowerFall, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidAetherlettingSpread, 6f, suppressHeadmarkerId: IconAetherletting));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidPenetratingPitchStack, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: IconPenetratingPitch));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconBrutalRain, AidBrutalRainResolve, 6f, durationSec: 5.0f, repeatCount: 4));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidCoffinfiller1, HazardShape.Rect, 32f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidCoffinfiller2, HazardShape.Rect, 32f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidCoffinfiller3, HazardShape.Rect, 32f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidFlayingFrySpread, 5f, suppressHeadmarkerId: IconFlayingFry));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidHardcoreBig, 15f, suppressHeadmarkerId: IconHardcoreBig));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidHardcoreSmall, 6f, suppressHeadmarkerId: IconHardcoreSmall));
        ActivatePersistentComponent(new HalfMoonComponent(this));
    }

    private sealed class VampFataleOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Mitigation hint is not auto-registered by CombatHintsComponent.
            sink.RegisterOwnedActionId(AidBarbedBurst);

            // Instant resolve / helper cast shell IDs verified in both M09N kills.
            sink.RegisterOwnedActionId(AidUnknownB332);
            sink.RegisterOwnedActionId(AidSadisticScreechResolve);
            sink.RegisterOwnedActionId(AidGravegrazerWide);
            sink.RegisterOwnedActionId(AidGravegrazerNarrow);
            sink.RegisterOwnedActionId(AidCrowdKillResolve);
            sink.RegisterOwnedActionId(AidFinaleFataleResolve1);
            sink.RegisterOwnedActionId(AidFinaleFataleResolve2);
            sink.RegisterOwnedActionId(AidInsatiableThirstResolve);
            sink.RegisterOwnedActionId(AidAetherlettingCast);
            sink.RegisterOwnedActionId(AidVampStompCast);
            sink.RegisterOwnedActionId(AidUnknownB34c);
            sink.RegisterOwnedActionId(AidHardcoreCast);
            sink.RegisterOwnedActionId(AidBrutalRainCast);
            sink.RegisterOwnedActionId(AidFlayingFryCast);
            sink.RegisterOwnedActionId(AidPenetratingPitchCast);
            sink.RegisterOwnedActionId(AidCoffinDeadWakeCast);
            sink.RegisterOwnedActionId(AidCoffinfillerCast);
            sink.RegisterOwnedActionId(AidHalfMoonVisual1);
            sink.RegisterOwnedActionId(AidHalfMoonVisual2);
            sink.RegisterOwnedActionId(AidHalfMoonVisual3);
            sink.RegisterOwnedActionId(AidHalfMoonVisual4);
        }
    }

    private sealed class StageFloor(EncounterModule module) : EncounterComponent(module)
    {
        private const ushort Floor = 1;
        private float _sidesAt;
        private int _lostRows = -1;

        public override void Reset()
        {
            _sidesAt = 0f;
            _lostRows = -1;
            Module.ClearArenaModifier(Floor);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSadisticScreechCast);
            sink.RegisterOwnedActionId(AidDeadWakeAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSadisticScreechCast)
                _sidesAt = nowSec + 5.8f;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSadisticScreechCast)
                _sidesAt = 0f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDeadWakeAoe && _lostRows is >= 0 and < 3)
                SetStrip(_lostRows + 1);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is not (0 or 0x10))
                return;
            if (mapEffect.State == 0x00080004u)
                Reset();
            else if (mapEffect.State == 0x00020001u)
            {
                _sidesAt = 0f;
                if (mapEffect.Index == 0)
                    SetStrip(0);
                else
                {
                    _lostRows = -1;
                    Module.SetArenaModifier(Floor, 10, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
                }
            }
        }

        private void SetStrip(int lostRows)
        {
            _lostRows = lostRows;
            var shift = 5f * lostRows;
            var bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f + shift), 10f, 20f - shift);
            Module.SetArenaModifier(Floor, 10, ArenaModifierOp.ReplaceOuter, in bounds);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_sidesAt <= world.NowSec)
                return;
            var start = MathF.Max(world.NowSec, _sidesAt - 0.35f);
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(85f, 80f), 0f, 50f, 5f, start, _sidesAt, id: 0x90001u, actionId: AidSadisticScreechCast));
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(115f, 80f), 0f, 50f, 5f, start, _sidesAt, id: 0x90002u, actionId: AidSadisticScreechCast));
        }
    }

    private sealed class HalfMoonComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float HalfAngle = MathF.PI * 0.5f;
        private const float SnapshotWindowSec = 0.35f;

        private struct ConeCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Radius;
            public float EndSec;
        }

        private readonly ConeCast[] _casts = new ConeCast[8];
        private int _count;

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHalfMoon1);
            sink.RegisterOwnedActionId(AidHalfMoon2);
            sink.RegisterOwnedActionId(AidHalfMoon3);
            sink.RegisterOwnedActionId(AidHalfMoon4);
            sink.RegisterOwnedActionId(AidHalfMoon5);
            sink.RegisterOwnedActionId(AidHalfMoon6);
            sink.RegisterOwnedActionId(AidHalfMoon7);
            sink.RegisterOwnedActionId(AidHalfMoon8);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var radius = cast.ActionId switch
            {
                AidHalfMoon1 or AidHalfMoon2 or AidHalfMoon5 or AidHalfMoon6 => 60f,
                AidHalfMoon3 or AidHalfMoon4 or AidHalfMoon7 or AidHalfMoon8 => 64f,
                _ => 0f
            };
            if (radius <= 0f)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            for (var i = 0; i < _count; i++)
            {
                if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                {
                    _casts[i].OriginXZ = origin;
                    _casts[i].FacingRad = cast.RotationRad;
                    _casts[i].Radius = radius;
                    _casts[i].EndSec = endSec;
                    SortByEnd();
                    return;
                }
            }

            if (_count >= _casts.Length)
                return;

            _casts[_count++] = new ConeCast
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                Radius = radius,
                EndSec = endSec
            };
            SortByEnd();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (IsHalfMoon(cast.ActionId))
                RemoveByCast(caster.EntityId, cast.ActionId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (IsHalfMoon(cast.ActionId))
                RemoveByCast(caster.EntityId, cast.ActionId);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByCaster(actor.EntityId);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByCaster(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            ref readonly var first = ref _casts[0];
            var firstId = first.ActionId ^ unchecked((uint)first.CasterId);
            var firstStart = MathF.Max(world.NowSec, first.EndSec - SnapshotWindowSec);
            var firstHazard = HazardSpec.Cone(
                first.OriginXZ, first.FacingRad, first.Radius, HalfAngle,
                firstStart, first.EndSec,
                ownerEntityId: first.CasterId, id: firstId, dangerWeight: 2.5f, actionId: first.ActionId);
            sink.SubmitHazard(in firstHazard);

            if (_count > 1)
            {
                ref readonly var second = ref _casts[1];
                var secondId = second.ActionId ^ unchecked((uint)second.CasterId);
                var secondStart = MathF.Max(world.NowSec, second.EndSec - SnapshotWindowSec);
                var secondHazard = HazardSpec.Cone(
                    second.OriginXZ, second.FacingRad, second.Radius, HalfAngle,
                    secondStart, second.EndSec,
                    ownerEntityId: second.CasterId, id: secondId, dangerWeight: 1.5f, actionId: second.ActionId);
                sink.SubmitFutureHazard(in secondHazard);
            }
        }

        private static bool IsHalfMoon(uint actionId) => actionId is
            AidHalfMoon1 or AidHalfMoon2 or AidHalfMoon3 or AidHalfMoon4 or
            AidHalfMoon5 or AidHalfMoon6 or AidHalfMoon7 or AidHalfMoon8;

        private void RemoveByCast(ulong casterId, uint actionId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == casterId && _casts[i].ActionId == actionId)
                    RemoveAt(i);
            }
        }

        private void RemoveByCaster(ulong casterId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == casterId)
                    RemoveAt(i);
            }
        }

        private void SortByEnd()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _casts[i];
                var j = i - 1;
                while (j >= 0 && _casts[j].EndSec > key.EndSec)
                {
                    _casts[j + 1] = _casts[j];
                    j--;
                }
                _casts[j + 1] = key;
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_casts, index + 1, _casts, index, remaining);
            _casts[--_count] = default;
        }
    }
}
