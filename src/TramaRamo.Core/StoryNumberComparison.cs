namespace TramaRamo.Core;

/// <summary>How a Number condition compares its variable with its literal.</summary>
public enum StoryNumberComparison
{
    Equal,
    NotEqual,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
}

/// <summary>
/// Storyline's stored operator tokens for Number comparisons. <c>eq</c>, <c>lt</c>, <c>lte</c> and <c>gte</c> appear with
/// <c>dataType="value"</c> Number conditions in the 27 readable corpus courses; Storyline 360's own player labels exactly
/// <c>lt</c>, <c>gt</c>, <c>lte</c>, <c>gte</c>, <c>eq</c> and <c>noteq</c> (plus the text-only <c>iceq</c>/<c>icneq</c>).
/// </summary>
public static class StoryNumberComparisons
{
    public static IReadOnlyList<StoryNumberComparison> All { get; } =
    [
        StoryNumberComparison.Equal, StoryNumberComparison.NotEqual, StoryNumberComparison.Less,
        StoryNumberComparison.LessOrEqual, StoryNumberComparison.Greater, StoryNumberComparison.GreaterOrEqual,
    ];

    public static string Token(StoryNumberComparison comparison) => comparison switch
    {
        StoryNumberComparison.Equal => "eq",
        StoryNumberComparison.NotEqual => "noteq",
        StoryNumberComparison.Less => "lt",
        StoryNumberComparison.LessOrEqual => "lte",
        StoryNumberComparison.Greater => "gt",
        StoryNumberComparison.GreaterOrEqual => "gte",
        _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
    };

    /// <summary>Accepts only the exact lower-case stored tokens.</summary>
    public static bool TryParse(string? token, out StoryNumberComparison comparison)
    {
        foreach (var candidate in All)
            if (string.Equals(Token(candidate), token, StringComparison.Ordinal)) { comparison = candidate; return true; }
        comparison = default; return false;
    }

    public static string Symbol(StoryNumberComparison comparison) => comparison switch
    {
        StoryNumberComparison.Equal => "==",
        StoryNumberComparison.NotEqual => "!=",
        StoryNumberComparison.Less => "<",
        StoryNumberComparison.LessOrEqual => "<=",
        StoryNumberComparison.Greater => ">",
        StoryNumberComparison.GreaterOrEqual => ">=",
        _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
    };

    /// <summary>Spoken and visible wording, for example "is less than or equal to".</summary>
    public static string Words(StoryNumberComparison comparison) => comparison switch
    {
        StoryNumberComparison.Equal => "is equal to",
        StoryNumberComparison.NotEqual => "is not equal to",
        StoryNumberComparison.Less => "is less than",
        StoryNumberComparison.LessOrEqual => "is less than or equal to",
        StoryNumberComparison.Greater => "is greater than",
        StoryNumberComparison.GreaterOrEqual => "is greater than or equal to",
        _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
    };

    /// <summary>Compares two finite Numbers exactly, as Storyline compares stored values.</summary>
    public static bool Evaluate(StoryNumberComparison comparison, double value, double literal) => comparison switch
    {
        StoryNumberComparison.Equal => value == literal,
        StoryNumberComparison.NotEqual => value != literal,
        StoryNumberComparison.Less => value < literal,
        StoryNumberComparison.LessOrEqual => value <= literal,
        StoryNumberComparison.Greater => value > literal,
        StoryNumberComparison.GreaterOrEqual => value >= literal,
        _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
    };
}
