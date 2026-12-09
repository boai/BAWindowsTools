using System.Diagnostics.CodeAnalysis;

namespace BAWindowsTools.Core.Updates;

/// <summary>
/// 轻量语义化版本实现（SemVer 2.0.0），支持预发布版本比较。
/// </summary>
public sealed class SemanticVersion : IComparable<SemanticVersion>, IEquatable<SemanticVersion>
{
    private readonly string[] _prereleaseIdentifiers;

    public SemanticVersion(
        int major,
        int minor,
        int patch,
        string? prerelease = null,
        string? metadata = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(major);
        ArgumentOutOfRangeException.ThrowIfNegative(minor);
        ArgumentOutOfRangeException.ThrowIfNegative(patch);

        if (prerelease is not null && !IsValidPrerelease(prerelease))
        {
            throw new ArgumentException("预发布标识不合法。", nameof(prerelease));
        }

        if (metadata is not null && !IsValidMetadata(metadata))
        {
            throw new ArgumentException("构建元数据不合法。", nameof(metadata));
        }

        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
        Metadata = metadata;
        _prereleaseIdentifiers = prerelease is null
            ? []
            : prerelease.Split('.');
    }

    public int Major { get; }

    public int Minor { get; }

    public int Patch { get; }

    public string? Prerelease { get; }

    public string? Metadata { get; }

    public bool IsPrerelease => Prerelease is not null;

    public static bool TryParse([NotNullWhen(true)] string? value, [NotNullWhen(true)] out SemanticVersion? version)
    {
        version = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();
        if (text.Length > 1 && (text[0] == 'v' || text[0] == 'V') && char.IsAsciiDigit(text[1]))
        {
            text = text[1..];
        }

        var metadataIndex = text.IndexOf('+', StringComparison.Ordinal);
        string? metadata = null;
        if (metadataIndex >= 0)
        {
            metadata = text[(metadataIndex + 1)..];
            text = text[..metadataIndex];
            if (metadata.Length == 0 || !IsValidMetadata(metadata))
            {
                return false;
            }
        }

        var prereleaseIndex = text.IndexOf('-', StringComparison.Ordinal);
        string? prerelease = null;
        if (prereleaseIndex >= 0)
        {
            prerelease = text[(prereleaseIndex + 1)..];
            text = text[..prereleaseIndex];
            if (prerelease.Length == 0 || !IsValidPrerelease(prerelease))
            {
                return false;
            }
        }

        var parts = text.Split('.');
        if (parts.Length is < 1 or > 3)
        {
            return false;
        }

        var numbers = new int[3];
        for (var index = 0; index < parts.Length; index++)
        {
            if (!TryParseNumericIdentifier(parts[index], out numbers[index]))
            {
                return false;
            }
        }

        version = new SemanticVersion(numbers[0], numbers[1], numbers[2], prerelease, metadata);
        return true;
    }

    public static SemanticVersion Parse(string value)
    {
        return TryParse(value, out var version)
            ? version
            : throw new FormatException($"无法解析版本号：{value}");
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var result = Major.CompareTo(other.Major);
        if (result != 0)
        {
            return result;
        }

        result = Minor.CompareTo(other.Minor);
        if (result != 0)
        {
            return result;
        }

        result = Patch.CompareTo(other.Patch);
        if (result != 0)
        {
            return result;
        }

        if (Prerelease is null && other.Prerelease is null)
        {
            return 0;
        }

        if (Prerelease is null)
        {
            return 1;
        }

        if (other.Prerelease is null)
        {
            return -1;
        }

        var length = Math.Min(_prereleaseIdentifiers.Length, other._prereleaseIdentifiers.Length);
        for (var index = 0; index < length; index++)
        {
            result = ComparePrereleaseIdentifier(_prereleaseIdentifiers[index], other._prereleaseIdentifiers[index]);
            if (result != 0)
            {
                return result;
            }
        }

        return _prereleaseIdentifiers.Length.CompareTo(other._prereleaseIdentifiers.Length);
    }

    public bool Equals(SemanticVersion? other)
    {
        return other is not null && CompareTo(other) == 0;
    }

    public override bool Equals(object? obj)
    {
        return obj is SemanticVersion other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Major, Minor, Patch, Prerelease);
    }

    public override string ToString()
    {
        var text = $"{Major}.{Minor}.{Patch}";
        if (Prerelease is not null)
        {
            text += $"-{Prerelease}";
        }

        if (Metadata is not null)
        {
            text += $"+{Metadata}";
        }

        return text;
    }

    public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;

    public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;

    public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;

    public static bool operator ==(SemanticVersion? left, SemanticVersion? right)
        => left is null ? right is null : left.Equals(right);

    public static bool operator !=(SemanticVersion? left, SemanticVersion? right) => !(left == right);

    private static bool TryParseNumericIdentifier(string value, out int number)
    {
        number = 0;
        if (value.Length == 0 ||
            !value.All(char.IsAsciiDigit) ||
            (value.Length > 1 && value[0] == '0'))
        {
            return false;
        }

        return int.TryParse(value, out number);
    }

    private static int ComparePrereleaseIdentifier(string left, string right)
    {
        var leftIsNumeric = IsNumericIdentifier(left);
        var rightIsNumeric = IsNumericIdentifier(right);

        if (leftIsNumeric && rightIsNumeric)
        {
            var leftDigits = left.TrimStart('0');
            var rightDigits = right.TrimStart('0');
            leftDigits = leftDigits.Length == 0 ? "0" : leftDigits;
            rightDigits = rightDigits.Length == 0 ? "0" : rightDigits;

            var result = leftDigits.Length.CompareTo(rightDigits.Length);
            return result != 0
                ? result
                : string.CompareOrdinal(leftDigits, rightDigits);
        }

        if (leftIsNumeric)
        {
            return -1;
        }

        if (rightIsNumeric)
        {
            return 1;
        }

        return string.CompareOrdinal(left, right);
    }

    private static bool IsNumericIdentifier(string value)
    {
        return value.Length > 0 && value.All(char.IsAsciiDigit);
    }

    private static bool IsValidPrerelease(string value)
    {
        return value
            .Split('.')
            .All(identifier =>
                identifier.Length > 0 &&
                identifier.All(IsIdentifierCharacter) &&
                !(IsNumericIdentifier(identifier) && identifier.Length > 1 && identifier[0] == '0'));
    }

    private static bool IsValidMetadata(string value)
    {
        return value
            .Split('.')
            .All(identifier => identifier.Length > 0 && identifier.All(IsIdentifierCharacter));
    }

    private static bool IsIdentifierCharacter(char character)
    {
        return char.IsAsciiLetterOrDigit(character) || character == '-';
    }
}
