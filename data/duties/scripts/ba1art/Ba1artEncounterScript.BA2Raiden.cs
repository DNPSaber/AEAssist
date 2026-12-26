using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ba1art;

public sealed partial class Ba1artEncounterScript
{
    private sealed class BA2RaidenModule : EncounterModule
    {
        private const uint AidAmeNoSakahoko = 14441u;
        private const uint AidWhirlingZantetsuken = 14442u;
        private const uint AidLateralZantetsuken1 = 14443u;
        private const uint AidLateralZantetsuken2 = 14444u;
        private const uint AidShock = 14445u;
        private const uint AidLevinwhorlVisual = 14446u;
        private const uint AidLevinwhorl = 14447u;
        private const uint AidCloudToGroundFirst = 14449u;
        private const uint AidCloudToGroundRest = 14450u;
        private const uint AidSilentLevin = 14451u;
        private const uint AidBitterBarbs = 14452u;
        private const uint AidLancingBlow = 14455u;
        private const uint AidUltimateZantetsuken = 14456u;
        private const uint AidSpiritsOfTheFallen = 14458u;
        private const uint AidShingan = 14459u;
        private const uint AidForHonor = 14460u;
        private const uint AidBoomingLament = 14461u;
        private const uint AidThundercall = 14463u;

        private const uint OidStreakLightning = 0x2607u;
        private const uint OidElectricwall = 0x1EA1A1u;

        private const uint IconSpreadmarker = 138u;
        private const uint TetherChains = 18u;

        private static readonly Vector2 ArenaCenter = new(0f, 458f);
        private static readonly ArenaBoundsSpec ElectricWallArena = ArenaBoundsSpec.Circle(ArenaCenter, 29.93f);

        public BA2RaidenModule()
            : base(BuildStartingArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private static ArenaBoundsSpec BuildStartingArena()
        {
            ReadOnlySpan<ArenaCutout> cutouts =
            [
                ArenaCutout.Rect(new Vector2(35.3f, 458f), 0.99f, 20f),
                ArenaCutout.Rect(new Vector2(-35.4f, 458f), 1.65f, 20f),
                ArenaCutout.Rect(new Vector2(0f, 493f), 20f, 0.75f)
            ];
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenter, 34.6f, 0f, cutouts);
        }

        private void RegisterComponents()
        {
            // Source: Stormblood/Foray/BaldesionArsenal/BA2Raiden/BA2Raiden.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidStreakLightning], priority: 10, reasonCode: "streak_lightning"));
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidWhirlingZantetsuken, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidAmeNoSakahoko, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidForHonor, HazardShape.Circle, 11.4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidSilentLevin, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidBoomingLament, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidLateralZantetsuken1, HazardShape.Rect, 75.4f, 19.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidLateralZantetsuken2, HazardShape.Rect, 75.4f, 19.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidShock, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new TetherComponent(this, TetherChains, TetherMechanicKind.Chains, distanceYalms: 20f));
            ActivatePersistentComponent(new LancingBlowComponent(this));
            ActivatePersistentComponent(new CloudToGroundComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = AidBitterBarbs, StatusId = 0u, Severity = 3, HintCode = "bitter_barbs_chains" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidShingan, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidSpiritsOfTheFallen, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidLevinwhorlVisual, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidLevinwhorl, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidUltimateZantetsuken, StatusId = 0u, Severity = 5, HintCode = "enrage_kill_adds" },
            ]));
        }

        /// <summary>Telegraphs Thundercall outer donut (30-35y) and shrinks arena bounds when the electric wall activates.</summary>
        private sealed class ArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _donutActive;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _donutActive = false;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedActionId(AidThundercall);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidThundercall)
                    return;

                _donutActive = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.0f) + 3.4f;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00010002u && actor.DataId == OidElectricwall)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ElectricWallArena);
                    _donutActive = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_donutActive && world.NowSec > _endSec + 1.0f)
                    _donutActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_donutActive)
                    return;

                sink.SubmitHazard(HazardSpec.Donut(ArenaCenter, 30f, 35f, _startSec, _endSec, id: AidThundercall, actionId: AidThundercall));
            }
        }

        /// <summary>Combines Lancing Blow spread markers (icon 138, cleared on StreakLightning spawn) and add AoEs (r=10).</summary>
        private sealed class LancingBlowComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxEntries = 8;
            private const float Radius = 10f;
            private const float SpreadDurationSec = 6f;

            private struct SpreadEntry
            {
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private struct AddAoeEntry
            {
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
                public uint HazardId;
            }

            private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxEntries];
            private int _spreadCount;
            private readonly AddAoeEntry[] _aoes = new AddAoeEntry[MaxEntries];
            private int _aoeCount;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                Array.Clear(_spreads, 0, _spreadCount);
                _spreadCount = 0;
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconSpreadmarker);
                sink.RegisterOwnedActionId(AidLancingBlow);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconSpreadmarker || targetEntityId == 0UL)
                    return;

                for (var i = 0; i < _spreadCount; i++)
                {
                    if (_spreads[i].TargetId == targetEntityId)
                    {
                        _spreads[i].StartSec = nowSec;
                        _spreads[i].EndSec = nowSec + SpreadDurationSec;
                        return;
                    }
                }

                if (_spreadCount < MaxEntries)
                {
                    _spreads[_spreadCount++] = new SpreadEntry
                    {
                        TargetId = targetEntityId,
                        StartSec = nowSec,
                        EndSec = nowSec + SpreadDurationSec
                    };
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidStreakLightning)
                    return;

                Array.Clear(_spreads, 0, _spreadCount);
                _spreadCount = 0;

                if (_aoeCount < MaxEntries)
                {
                    _aoes[_aoeCount++] = new AddAoeEntry
                    {
                        OriginXZ = actor.PosXZ,
                        StartSec = nowSec,
                        EndSec = nowSec + 1.0f,
                        HazardId = AidLancingBlow ^ (_nextSeq++ * 2654435761u)
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidLancingBlow)
                    return;

                Array.Clear(_spreads, 0, _spreadCount);
                _spreadCount = 0;
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _spreadCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _spreads[i].EndSec + 0.1f)
                        RemoveSpreadAt(i);
                }

                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 0.5f)
                        RemoveAoeAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _spreadCount; i++)
                {
                    ref readonly var s = ref _spreads[i];
                    if (s.TargetId == selfId)
                        continue;
                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;

                    var id = IconSpreadmarker ^ unchecked((uint)s.TargetId) ^ unchecked((uint)(s.TargetId >> 32));
                    sink.SubmitHazard(HazardSpec.Circle(
                        target.PosXZ, Radius, s.StartSec, s.EndSec,
                        HazardCertainty.AllyOwnedDynamic, s.TargetId, id, dangerWeight: 2f, actionId: AidLancingBlow));
                }

                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    sink.SubmitHazard(HazardSpec.Circle(aoe.OriginXZ, Radius, aoe.StartSec, aoe.EndSec, id: aoe.HazardId, dangerWeight: 2f, actionId: AidLancingBlow));
                }
            }

            private void RemoveSpreadAt(int index)
            {
                var remaining = _spreadCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_spreads, index + 1, _spreads, index, remaining);
                _spreads[--_spreadCount] = default;
            }

            private void RemoveAoeAt(int index)
            {
                var remaining = _aoeCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, remaining);
                _aoes[--_aoeCount] = default;
            }
        }

        /// <summary>Cloud to Ground exaflares (r=6, step=8, interval=1.1s, 8/6/4 explosions by lateral offset from arena center).</summary>
        private sealed class CloudToGroundComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxLines = 16;
            private const float Radius = 6f;
            private const float StepDistance = 8f;
            private const float IntervalSec = 1.1f;

            private struct ExaLine
            {
                public uint WaveId;
                public Vector2 NextPosXZ;
                public Vector2 DirectionXZ;
                public float NextHitSec;
                public int ExplosionsLeft;
            }

            private readonly ExaLine[] _lines = new ExaLine[MaxLines];
            private int _count;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                Array.Clear(_lines, 0, _count);
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCloudToGroundFirst);
                sink.RegisterOwnedActionId(AidCloudToGroundRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCloudToGroundFirst || _count >= MaxLines)
                    return;

                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                var explosions = InRect(loc, ArenaCenter, dir, 35f, 35f, 15f) ? 8
                    : InRect(loc, ArenaCenter, dir, 35f, 35f, 20f) ? 6
                    : 4;
                var hitAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;

                _lines[_count++] = new ExaLine
                {
                    WaveId = AidCloudToGroundFirst ^ (_nextSeq++ * 2654435761u),
                    NextPosXZ = caster.PosXZ,
                    DirectionXZ = dir,
                    NextHitSec = hitAt,
                    ExplosionsLeft = explosions
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCloudToGroundFirst && cast.ActionId != AidCloudToGroundRest)
                    return;

                var pos = caster.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) > 1f)
                        continue;

                    _lines[i].ExplosionsLeft--;
                    if (_lines[i].ExplosionsLeft <= 0)
                    {
                        RemoveAt(i);
                    }
                    else
                    {
                        _lines[i].NextPosXZ = pos + (_lines[i].DirectionXZ * StepDistance);
                        _lines[i].NextHitSec = nowSec + IntervalSec;
                    }
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].NextHitSec + (IntervalSec * 2f))
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var l = ref _lines[i];
                    sink.SubmitTrailingWave(new TrailingWaveSpec
                    {
                        WaveId = l.WaveId,
                        OriginXZ = l.NextPosXZ,
                        DirectionXZ = l.DirectionXZ,
                        RadiusYalms = Radius,
                        StepDistanceYalms = StepDistance,
                        IntervalSec = IntervalSec,
                        FirstHitAtSec = l.NextHitSec,
                        RemainingSteps = l.ExplosionsLeft
                    });
                }
            }

            private static bool InRect(Vector2 point, Vector2 center, Vector2 dir, float frontLen, float backLen, float halfWidth)
            {
                var rel = point - center;
                var along = Vector2.Dot(rel, dir);
                var perp = MathF.Abs((rel.X * dir.Y) - (rel.Y * dir.X));
                return along >= -backLen && along <= frontLen && perp <= halfWidth;
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_lines, index + 1, _lines, index, remaining);
                _lines[--_count] = default;
            }
        }
    }
}
