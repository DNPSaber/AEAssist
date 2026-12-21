namespace AEAssist4.Config;

// 状态胶囊属于宿主，所有职业共用；无坐标时贴主视口顶部居中。
[Serializable]
public sealed record StatusCapsuleSettings
{
    public float? X { get; init; }
    public float? Y { get; init; }
    public bool Visible { get; init; } = true;
    public bool Compact { get; init; }
    public bool CompactHidesOverlays { get; init; }
    public bool ActivityCapsuleVisible { get; init; } = true;

    internal StatusCapsuleSettings Normalize() =>
        (X is null && Y is null) || (X is { } x && Y is { } y && float.IsFinite(x) && float.IsFinite(y))
            ? this : this with { X = null, Y = null };
}
