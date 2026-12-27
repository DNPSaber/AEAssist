using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Validation;

namespace AEAssist4.CombatRoutine.AcrTests.Collaboration.Comparison;

/// <summary>B02 合成回放测试夹具：固定黑魔回放输入、声明机会、受击窗口与 A/B 运行构造。</summary>
internal static class CollaborationComparisonFixture
{
    public const string CaseId = "blm-collaboration";
    public const string HostVersion = "AEAssist4@fe6b3ab";
    public const string ContentVersion = "timelines@fe6b3ab";
    public const string JobVersion = "BlackMageAI@fe6b3ab";
    public const string CandidateJobVersion = "BlackMageAI@candidate";

    public const string ReplayJson = """
        {
          "reportCode": "COLLAB",
          "fightId": 1,
          "encounterId": 101,
          "startTime": 100000,
          "endTime": 109000,
          "kill": true,
          "actors": [
            { "id": 1, "gameID": 0, "name": "Player", "type": "Player" },
            { "id": 10, "gameID": 9001, "name": "Boss", "type": "NPC", "subType": "Boss" }
          ],
          "events": [
            { "timestamp": 100500, "type": "begincast", "sourceID": 10, "targetID": 1, "abilityGameID": 1000 },
            { "timestamp": 101500, "type": "applybuff", "sourceID": 10, "targetID": 10, "abilityGameID": 500 },
            { "timestamp": 102500, "type": "cast", "sourceID": 10, "targetID": 1, "abilityGameID": 1000 },
            { "timestamp": 103000, "type": "targetabilityupdate", "targetID": 10, "targetable": 0 },
            { "timestamp": 104200, "type": "targetabilityupdate", "targetID": 10, "targetable": 1 },
            { "timestamp": 106000, "type": "begincast", "sourceID": 10, "targetID": 1, "abilityGameID": 1001 },
            { "timestamp": 106100, "type": "cast", "sourceID": 10, "targetID": 1, "abilityGameID": 1001 }
          ]
        }
        """;

    public static readonly CollaborationOpportunity[] DefaultOpportunities =
    [
        new("gcd-1", CollaborationOpportunityKind.GcdActionWindow, 0, 2000, "gcd effect in engage window", "no gcd effect"),
        new("dodge-1", CollaborationOpportunityKind.AvoidableHitWindow, 2500, 3000, "no avoidable hit lands", "avoidable hit lands"),
        new("gcd-after-retarget", CollaborationOpportunityKind.GcdActionWindow, 4300, 7200, "gcd effect after retarget", "no gcd effect after retarget"),
        new("dodge-2", CollaborationOpportunityKind.AvoidableHitWindow, 6000, 6500, "no avoidable hit lands", "avoidable hit lands"),
    ];

    public static readonly CollaborationIncomingHit[] DefaultHits =
    [
        new(AtMs: 2600, DodgeAtMs: 1300, OriginX: 0f, OriginZ: 0f, RadiusYalms: 5f, SafeX: 0f, SafeZ: 8f, ActionId: 9001, Amount: 12_000, OpportunityId: "dodge-1"),
        new(AtMs: 6100, DodgeAtMs: 4800, OriginX: 0f, OriginZ: 0f, RadiusYalms: 5f, SafeX: 0f, SafeZ: 8f, ActionId: 9002, Amount: 12_000, OpportunityId: "dodge-2"),
    ];

    /// <summary>用固定回放构造场景，默认 9000ms；帧节奏与效果落地延迟由参数决定。</summary>
    public static CollaborationReplayCase CreateCase(
        string caseId = CaseId,
        string cadence = CollaborationFrameCadences.Fixed33Ms,
        long durationMs = 9000,
        long effectLandDelayMs = 0)
    {
        var inputs = CollaborationReplayHarness.DescribeInputs(ReplayJson);
        return new CollaborationReplayCase
        {
            CaseId = caseId,
            FightKey = "COLLAB_1",
            ReplayJson = ReplayJson,
            Job = JobId.BlackMage,
            JobVersion = JobVersion,
            HostVersion = HostVersion,
            ContentVersion = ContentVersion,
            Level = 100,
            GearSkillSpeed = 0,
            Seed = 1,
            FrameCadence = cadence,
            DurationMs = durationMs,
            EffectLandDelayMs = effectLandDelayMs,
            Opportunities = DefaultOpportunities,
            IncomingHits = DefaultHits,
            RequiredInputs = [.. inputs.Select(static input => input.Key)],
        };
    }

    /// <summary>找到把首领从不可选中恢复为可选的输入键，用于会真实降低覆盖的“缺一条输入”负对照。</summary>
    public static string FindRetargetInputKey()
    {
        var inputs = CollaborationReplayHarness.DescribeInputs(ReplayJson);
        return inputs.Single(static input =>
            input.Kind == ReplayTimelineEventKind.TargetabilityChanged
            && input.AtMs == 4200).Key;
    }

    /// <summary>找到无害状态输入键，用于只缺输入而不改变动作/伤害结果的“缺一条输入”负对照。</summary>
    public static string FindStatusInputKey()
    {
        var inputs = CollaborationReplayHarness.DescribeInputs(ReplayJson);
        return inputs.Single(static input =>
            input.Kind == ReplayTimelineEventKind.StatusApplied
            && input.AtMs == 1500).Key;
    }

    public static CollaborationReplayRun FullRun(string variant) => new()
    {
        Variant = variant,
        Policy = CollaborationReplayPolicy.Full,
    };

    public static CollaborationReplayRun ConservativeRun(string variant, long holdUntilMs) => new()
    {
        Variant = variant,
        Policy = CollaborationReplayPolicy.Conservative(holdUntilMs),
    };
}
