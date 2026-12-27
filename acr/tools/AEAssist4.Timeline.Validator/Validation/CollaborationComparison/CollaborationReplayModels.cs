using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>回放比较的帧节奏档位名称：16ms、33ms、同毫秒双更新、帧抖动、后台阻塞与高延迟输入。</summary>
public static class CollaborationFrameCadences
{
    public const string Fixed16Ms = "16ms";
    public const string Fixed33Ms = "33ms";
    public const string SameMillisecondDoubleUpdate = "same-ms-double-update";
    public const string Jitter = "jitter";
    public const string BackgroundBlocking = "background-blocking";
    public const string HighLatencyInput = "high-latency-input";

    public static IReadOnlyList<string> All { get; } =
    [
        Fixed16Ms,
        Fixed33Ms,
        SameMillisecondDoubleUpdate,
        Jitter,
        BackgroundBlocking,
        HighLatencyInput
    ];
}

/// <summary>回放输入事件的稳定标识：按加载后的 Sequence/Kind/ActionId 生成，删一条输入不会改变其余键。</summary>
public sealed record CollaborationInputDescriptor(
    string Key,
    long AtMs,
    ReplayTimelineEventKind Kind,
    uint ActionId,
    long SourceActorId);

/// <summary>预先声明的可避免受击：命中时刻、躲避时刻、原点/半径、安全落点与归属机会。</summary>
public sealed record CollaborationIncomingHit(
    long AtMs,
    long DodgeAtMs,
    float OriginX,
    float OriginZ,
    float RadiusYalms,
    float SafeX,
    float SafeZ,
    uint ActionId,
    double Amount,
    string OpportunityId);

/// <summary>回放场景的固定输入（不含候选策略）：身份、帧节奏、声明机会、合成受击与冻结输入键。</summary>
public sealed record CollaborationReplayCase
{
    public required string CaseId { get; init; }
    public required string FightKey { get; init; }
    public required string ReplayJson { get; init; }
    public required JobId Job { get; init; }
    public required string JobVersion { get; init; }
    public required string HostVersion { get; init; }
    public required string ContentVersion { get; init; }
    public required byte Level { get; init; }
    public uint GearSkillSpeed { get; init; }
    public int Seed { get; init; } = 1;
    public required string FrameCadence { get; init; }
    public required long DurationMs { get; init; }
    public long EffectLandDelayMs { get; init; }
    public required IReadOnlyList<CollaborationOpportunity> Opportunities { get; init; }
    public required IReadOnlyList<CollaborationIncomingHit> IncomingHits { get; init; }
    public required IReadOnlyList<string> RequiredInputs { get; init; }
}

/// <summary>受测策略与负对照注入：保守停手、重复请求、跳过闪避；空值表示与全量策略一致。</summary>
public sealed record CollaborationReplayPolicy
{
    /// <summary>[0, HoldUntilMs) 内不请求动作，用于制造可量测的真实误停。</summary>
    public long HoldUntilMs { get; init; }

    /// <summary>首个成功请求的同一帧再发一次相同动作请求（重复请求负对照）。</summary>
    public bool DuplicateFirstRequest { get; init; }

    /// <summary>不执行指定机会的闪避移动，使该次可避免受击真实落地。</summary>
    public string? SkipDodgeOpportunityId { get; init; }

    public static CollaborationReplayPolicy Full { get; } = new();

    public static CollaborationReplayPolicy Conservative(long holdUntilMs) => new() { HoldUntilMs = holdUntilMs };

    public static CollaborationReplayPolicy DuplicateRequest { get; } = new() { DuplicateFirstRequest = true };

    public static CollaborationReplayPolicy SkipDodge(string opportunityId) => new() { SkipDodgeOpportunityId = opportunityId };

    public bool ShouldDodge(CollaborationIncomingHit hit) =>
        SkipDodgeOpportunityId is null
        || !string.Equals(SkipDodgeOpportunityId, hit.OpportunityId, StringComparison.Ordinal);
}

/// <summary>一次回放运行：A/B 变体、对照注入（缺输入、替换职业版本）与受测策略。</summary>
public sealed record CollaborationReplayRun
{
    public required string Variant { get; init; }

    /// <summary>配对 run 标识；基线与候选必须相同，默认取 caseId/fightKey。</summary>
    public string? RunId { get; init; }

    /// <summary>非空时替换身份里的职业版本，用于替换职业版本负对照。</summary>
    public string? JobVersionOverride { get; init; }

    /// <summary>非空时从回放时间线删掉该输入键，用于缺一条输入负对照。</summary>
    public string? DropInputKey { get; init; }

    public CollaborationReplayPolicy Policy { get; init; } = CollaborationReplayPolicy.Full;
}
