using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AEAssist4.ReleaseTool.Core;

// 版本自增模式：常规发布自增次版本号并归零修订号（y+1, z=0），小版本仅自增修订号（z+1），大版本自增主版本号（x+1, y=0, z=0）。
public enum ReleaseVersionBump
{
    Major,
    Minor,
    Patch,
}

// 发布版本号：严格的 `major.minor.patch`（如 1.0.0、1.0.1），不接受前导零。
public readonly record struct ReleaseSemanticVersion(int Major, int Minor, int Patch)
    : IComparable<ReleaseSemanticVersion>
{
    private static readonly Regex Pattern = new(
        @"^(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})$",
        RegexOptions.CultureInvariant);

    public static bool TryParse(string? value, out ReleaseSemanticVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var match = Pattern.Match(value.Trim());
        if (!match.Success)
            return false;

        if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
            || !int.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var patch))
        {
            return false;
        }

        version = new ReleaseSemanticVersion(major, minor, patch);
        return true;
    }

    public static ReleaseSemanticVersion Parse(string value)
        => TryParse(value, out var version)
            ? version
            : throw new FormatException($"release version '{value}' must match major.minor.patch (e.g. 1.0.0).");

    public static bool TryParseBump(string? value, out ReleaseVersionBump bump)
    {
        if (string.Equals(value?.Trim(), "major", StringComparison.OrdinalIgnoreCase))
        {
            bump = ReleaseVersionBump.Major;
            return true;
        }

        if (string.Equals(value?.Trim(), "minor", StringComparison.OrdinalIgnoreCase))
        {
            bump = ReleaseVersionBump.Minor;
            return true;
        }

        if (string.Equals(value?.Trim(), "patch", StringComparison.OrdinalIgnoreCase))
        {
            bump = ReleaseVersionBump.Patch;
            return true;
        }

        bump = default;
        return false;
    }

    public static ReleaseVersionBump ParseBump(string value)
        => TryParseBump(value, out var bump)
            ? bump
            : throw new FormatException($"release bump '{value}' must be major, minor, or patch.");

    public ReleaseSemanticVersion NextMajor()
    {
        if (Major == int.MaxValue)
            throw new InvalidOperationException("Major version overflow.");

        return new ReleaseSemanticVersion(Major + 1, 0, 0);
    }

    public ReleaseSemanticVersion NextMinor()
    {
        if (Minor == int.MaxValue)
            throw new InvalidOperationException("Minor version overflow.");

        return new ReleaseSemanticVersion(Major, Minor + 1, 0);
    }

    public ReleaseSemanticVersion NextPatch()
    {
        if (Patch == int.MaxValue)
            throw new InvalidOperationException("Patch version overflow.");

        return new ReleaseSemanticVersion(Major, Minor, Patch + 1);
    }

    public ReleaseSemanticVersion Bump(ReleaseVersionBump bump) => bump switch
    {
        ReleaseVersionBump.Major => NextMajor(),
        ReleaseVersionBump.Minor => NextMinor(),
        ReleaseVersionBump.Patch => NextPatch(),
        _ => throw new ArgumentOutOfRangeException(nameof(bump), bump, "Unsupported version bump mode."),
    };

    public int CompareTo(ReleaseSemanticVersion other)
    {
        var major = Major.CompareTo(other.Major);
        if (major != 0)
            return major;

        var minor = Minor.CompareTo(other.Minor);
        return minor != 0 ? minor : Patch.CompareTo(other.Patch);
    }

    public static bool operator <(ReleaseSemanticVersion left, ReleaseSemanticVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(ReleaseSemanticVersion left, ReleaseSemanticVersion right) => left.CompareTo(right) > 0;

    public static bool operator <=(ReleaseSemanticVersion left, ReleaseSemanticVersion right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ReleaseSemanticVersion left, ReleaseSemanticVersion right) => left.CompareTo(right) >= 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}
