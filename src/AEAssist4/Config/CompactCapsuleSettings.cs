namespace AEAssist4.Config;

/// <summary>Optional fields shared across compact layouts. Rotation controls keep their original owner.</summary>
[Serializable]
public sealed record CompactCapsuleSettings
{
    internal static readonly CompactCapsuleSettings Default = new();
    public bool ShowGauge { get; init; }
    public bool ShowNextMechanic { get; init; }
    public bool ShowTargetHints { get; init; }
    public CapsuleToggleChoice? Toggle { get; init; }
}

/// <summary>Host toggles have no owner. Rotation toggles require both identity fields.</summary>
[Serializable]
public sealed record CapsuleToggleChoice(string Key, string? PackageId = null, string? RotationId = null);
