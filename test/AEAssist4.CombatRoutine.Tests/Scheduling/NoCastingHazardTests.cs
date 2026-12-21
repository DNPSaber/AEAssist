using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.OnlineData;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

// NoCastingStatus 的“只在会打到队友时才停手”危险区判定。
public class NoCastingHazardTests
{
    [Fact]
    public void JsonRoundTripPreservesHazardGeometry()
    {
        var table = NoCastingStatusTable.Create(
        [
            new(639, NoCastingStopMode.FullDuration),
            new(3351, NoCastingStopMode.OnExpire)
            {
                HazardKind = NoCastingHazardKind.FacingCone,
                HazardRange = 25f,
                HazardHalfAngleDegrees = 45f
            },
            new(3326, NoCastingStopMode.OnExpire)
            {
                HazardKind = NoCastingHazardKind.SelfCircle,
                HazardRange = 5f
            }
        ]);

        var json = JsonSerializer.Serialize(table);
        var restored = JsonSerializer.Deserialize<NoCastingStatusTable>(json);

        Assert.NotNull(restored);
        Assert.True(restored.TryGetRule(3351, out var cone));
        Assert.Equal(NoCastingHazardKind.FacingCone, cone.HazardKind);
        Assert.Equal(25f, cone.HazardRange);
        Assert.Equal(45f, cone.HazardHalfAngleDegrees);
        Assert.True(restored.TryGetRule(3326, out var circle));
        Assert.Equal(NoCastingHazardKind.SelfCircle, circle.HazardKind);
        Assert.Equal(5f, circle.HazardRange);
    }

    [Fact]
    public void HazardGeometryOnFullDurationIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => NoCastingStatusTable.Create(
        [
            new(639, NoCastingStopMode.FullDuration)
            {
                HazardKind = NoCastingHazardKind.SelfCircle,
                HazardRange = 5f
            }
        ]));
    }

    [Fact]
    public void InvalidHazardPayloadIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => JsonSerializer.Deserialize<NoCastingStatusTable>(
            """{"onExpire":[{"id":3351,"hazard":{"kind":"facingCone","range":25}}]}"""));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NoCastingStatusTable>(
            """{"onExpire":[{"id":3351,"hazard":{"kind":"unknown","range":25}}]}"""));
    }

    [Fact]
    public void FacingConeStopsOnlyWhenPartyIsInCurrentOrTargetFacingCone()
    {
        var rules = NoCastingStatusTable.Create(
        [
            new(3351, NoCastingStopMode.OnExpire)
            {
                HazardKind = NoCastingHazardKind.FacingCone,
                HazardRange = 25f,
                HazardHalfAngleDegrees = 45f
            }
        ]);

        WithFrame(frame =>
        {
            var playerId = frame.Player.ObjectId;
            PartyMemberSnapshot[] party =
            [
                new(1, 1001, null, null, null, null, null, null, false)
                {
                    PositionYalms = new Vector3(0f, 0f, 5f),
                    HitboxRadiusYalms = 0.5f
                }
            ];
            StatusSnapshot[] statuses = [new(playerId, 3351, null, 1_000, null)];
            var baseFrame = frame with
            {
                Player = frame.Player with
                {
                    PositionYalms = Vector3.Zero,
                    FacingRadians = 0f,
                    CurrentTargetObjectId = null
                },
                CurrentTarget = new CurrentTargetSnapshot(null),
                Party = party,
                Statuses = statuses
            };

            // 面向 0 = +Z，队友在 +Z 5y：命中，停手。
            Assert.Equal(3351u, CombatRoutineService.EvaluateNoCastingStatus(baseFrame, rules).SuppressingStatusId);

            // 面向 π = -Z，队友在 +Z：当前面向安全且没有目标方向，不停手。
            var facingAway = baseFrame with
            {
                Player = baseFrame.Player with { FacingRadians = MathF.PI }
            };
            Assert.Equal(default, CombatRoutineService.EvaluateNoCastingStatus(facingAway, rules));

            // 面向仍背对，但当前目标在 +Z：出手会转身朝向目标，按目标方向判定为不安全。
            EntitySnapshot[] entities =
            [
                new(2000, 100, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 10f), 1f, 0f,
                    false, false, null, null, true, true, false, true, 1_000, 1_000, 0, 0, null)
                {
                    IsPlayerCharacter = false
                }
            ];
            var withTarget = facingAway with
            {
                CurrentTarget = new CurrentTargetSnapshot(2000),
                Entities = entities,
                EntityIndex = default
            };
            Assert.Equal(3351u, CombatRoutineService.EvaluateNoCastingStatus(withTarget, rules).SuppressingStatusId);
        });
    }

    [Fact]
    public void SelfCircleHazardUsesRadiusAndTargetHitbox()
    {
        var rules = NoCastingStatusTable.Create(
        [
            new(3326, NoCastingStopMode.OnExpire)
            {
                HazardKind = NoCastingHazardKind.SelfCircle,
                HazardRange = 5f
            }
        ]);

        WithFrame(frame =>
        {
            var playerId = frame.Player.ObjectId;
            StatusSnapshot[] statuses = [new(playerId, 3326, null, 1_000, null)];
            var baseFrame = frame with
            {
                Player = frame.Player with { PositionYalms = Vector3.Zero, FacingRadians = 0f },
                Statuses = statuses
            };

            PartyMemberSnapshot[] inside =
            [
                new(1, 1001, null, null, null, null, null, null, false)
                {
                    PositionYalms = new Vector3(0f, 0f, 5.2f),
                    HitboxRadiusYalms = 0.5f
                }
            ];
            Assert.Equal(3326u,
                CombatRoutineService.EvaluateNoCastingStatus(baseFrame with { Party = inside }, rules).SuppressingStatusId);

            PartyMemberSnapshot[] outside =
            [
                new(1, 1001, null, null, null, null, null, null, false)
                {
                    PositionYalms = new Vector3(0f, 0f, 6f),
                    HitboxRadiusYalms = 0.5f
                }
            ];
            Assert.Equal(default,
                CombatRoutineService.EvaluateNoCastingStatus(baseFrame with { Party = outside }, rules));
        });
    }

    [Fact]
    public void HazardOutsideWindowKeepsCastTimeCapAndUnknownRemainingStops()
    {
        var rules = NoCastingStatusTable.Create(
        [
            new(3351, NoCastingStopMode.OnExpire)
            {
                HazardKind = NoCastingHazardKind.FacingCone,
                HazardRange = 25f,
                HazardHalfAngleDegrees = 45f
            }
        ]);

        WithFrame(frame =>
        {
            var playerId = frame.Player.ObjectId;
            var noPartyFrame = frame with
            {
                Player = frame.Player with { PositionYalms = Vector3.Zero, FacingRadians = 0f },
                Party = Array.Empty<PartyMemberSnapshot>(),
                Entities = Array.Empty<EntitySnapshot>()
            };

            StatusSnapshot[] outsideWindow = [new(playerId, 3351, null, 5_000, null)];
            var outside = CombatRoutineService.EvaluateNoCastingStatus(
                noPartyFrame with { Statuses = outsideWindow }, rules);
            Assert.Null(outside.SuppressingStatusId);
            // 5_000 - 1_500 = 3_500ms 可读条窗口仍保留。
            Assert.Equal(3_500L, outside.MaxCastTimeMs);

            StatusSnapshot[] unknownRemaining = [new(playerId, 3351, null, null, null)];
            Assert.Equal(3351u,
                CombatRoutineService.EvaluateNoCastingStatus(noPartyFrame with { Statuses = unknownRemaining }, rules).SuppressingStatusId);
        });
    }

    [Fact]
    public void JsonRoundTripPreservesHoldMovementFlags()
    {
        var table = NoCastingStatusTable.Create(
        [
            new(1072, NoCastingStopMode.OnExpire) { HoldMovement = true }
        ],
        [4768, 3589]);

        var restored = JsonSerializer.Deserialize<NoCastingStatusTable>(JsonSerializer.Serialize(table));

        Assert.NotNull(restored);
        Assert.True(restored.TryGetRule(1072, out var rule));
        Assert.True(rule.HoldMovement);
        Assert.Contains(4768u, restored.HoldMovementStatusIds);
        Assert.Contains(3589u, restored.HoldMovementStatusIds);
    }

    [Fact]
    public void JsonRoundTripPreservesFullDurationHoldMovement()
    {
        var table = NoCastingStatusTable.Create(
        [
            new(4768, NoCastingStopMode.FullDuration) { HoldMovement = true }
        ]);

        var restored = JsonSerializer.Deserialize<NoCastingStatusTable>(JsonSerializer.Serialize(table));

        Assert.NotNull(restored);
        Assert.True(restored.TryGetRule(4768, out var rule));
        Assert.True(rule.HoldMovement);
        Assert.Equal(NoCastingStopMode.FullDuration, rule.Mode);
    }

    [Fact]
    public void HoldMovementStatusIsActiveWhileStatusIsPresent()
    {
        var rules = NoCastingStatusTable.Create(
        [
            new(4747, NoCastingStopMode.OnExpire) { HoldMovement = true }
        ],
        [4768]);

        WithFrame(frame =>
        {
            var playerId = frame.Player.ObjectId;

            StatusSnapshot[] fullDuration = [new(playerId, 4768, null, 5_000, null)];
            Assert.True(CombatRoutineService.HasHoldMovementStatus(frame with { Statuses = fullDuration }, rules));

            StatusSnapshot[] outsideWindow = [new(playerId, 4747, null, 5_000, null)];
            Assert.True(CombatRoutineService.HasHoldMovementStatus(frame with { Statuses = outsideWindow }, rules));

            StatusSnapshot[] insideWindow = [new(playerId, 4747, null, 1_000, null)];
            Assert.True(CombatRoutineService.HasHoldMovementStatus(frame with { Statuses = insideWindow }, rules));

            StatusSnapshot[] unknownRemaining = [new(playerId, 4747, null, null, null)];
            Assert.True(CombatRoutineService.HasHoldMovementStatus(frame with { Statuses = unknownRemaining }, rules));

            StatusSnapshot[] unrelated = [new(playerId, 9999, null, 1_000, null)];
            Assert.False(CombatRoutineService.HasHoldMovementStatus(frame with { Statuses = unrelated }, rules));
        });
    }

    [Theory]
    [InlineData(45f)]
    [InlineData(170f)]
    public void FacingConeTreatsHitboxOverlappingApexAsHit(float halfAngleDegrees)
    {
        var rules = NoCastingStatusTable.Create(
        [
            new(3351, NoCastingStopMode.OnExpire)
            {
                HazardKind = NoCastingHazardKind.FacingCone,
                HazardRange = 25f,
                HazardHalfAngleDegrees = halfAngleDegrees
            }
        ]);

        WithFrame(frame =>
        {
            var playerId = frame.Player.ObjectId;
            PartyMemberSnapshot[] party =
            [
                new(1, 1001, null, null, null, null, null, null, false)
                {
                    PositionYalms = new Vector3(0f, 0f, -0.4f),
                    HitboxRadiusYalms = 0.5f
                }
            ];
            var hazardFrame = frame with
            {
                Player = frame.Player with { PositionYalms = Vector3.Zero, FacingRadians = 0f },
                Party = party,
                Statuses = new StatusSnapshot[] { new(playerId, 3351, null, 1_000, null) }
            };
            Assert.Equal(3351u, CombatRoutineService.EvaluateNoCastingStatus(hazardFrame, rules).SuppressingStatusId);
        });
    }

    [Fact]
    public void NonFiniteTargetPositionIsTreatedAsUnsafe()
    {
        var rules = NoCastingStatusTable.Create(
        [
            new(3351, NoCastingStopMode.OnExpire)
            {
                HazardKind = NoCastingHazardKind.FacingCone,
                HazardRange = 25f,
                HazardHalfAngleDegrees = 45f
            }
        ]);

        WithFrame(frame =>
        {
            var playerId = frame.Player.ObjectId;
            PartyMemberSnapshot[] party =
            [
                new(1, 1001, null, null, null, null, null, null, false)
                {
                    PositionYalms = new Vector3(float.NaN, 0f, 5f),
                    HitboxRadiusYalms = 0.5f
                }
            ];
            var hazardFrame = frame with
            {
                Player = frame.Player with { PositionYalms = Vector3.Zero, FacingRadians = 0f },
                Party = party,
                Statuses = new StatusSnapshot[] { new(playerId, 3351, null, 1_000, null) }
            };
            Assert.Equal(3351u, CombatRoutineService.EvaluateNoCastingStatus(hazardFrame, rules).SuppressingStatusId);
        });
    }
}
