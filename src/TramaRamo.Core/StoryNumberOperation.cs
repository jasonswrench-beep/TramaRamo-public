namespace TramaRamo.Core;

/// <summary>How a stored Number Adjust Variable action changes its variable with its literal.</summary>
public enum StoryNumberOperation
{
    Add,
    Subtract,
    Assign,
}

/// <summary>
/// Storyline's stored <c>adjustVar</c> operator tokens for Number literals. In the 27 readable corpus courses, Number
/// variables use <c>add</c> (150 actions), <c>minus</c> (21) and <c>ass</c> (15), each with <c>useVar="false"</c> and the
/// literal in <c>dblVal</c>. Other tokens, variable operands and random values stay outside this closed set.
/// </summary>
public static class StoryNumberOperations
{
    public static IReadOnlyList<StoryNumberOperation> All { get; } =
        [StoryNumberOperation.Add, StoryNumberOperation.Subtract, StoryNumberOperation.Assign];

    public static string Token(StoryNumberOperation operation) => operation switch
    {
        StoryNumberOperation.Add => "add",
        StoryNumberOperation.Subtract => "minus",
        StoryNumberOperation.Assign => "ass",
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    /// <summary>Accepts only the exact lower-case stored tokens.</summary>
    public static bool TryParse(string? token, out StoryNumberOperation operation)
    {
        foreach (var candidate in All)
            if (string.Equals(Token(candidate), token, StringComparison.Ordinal)) { operation = candidate; return true; }
        operation = StoryNumberOperation.Add;
        return false;
    }

    /// <summary>The verb shown to authors: Add, Subtract or Set.</summary>
    public static string Verb(StoryNumberOperation operation) => operation switch
    {
        StoryNumberOperation.Add => "Add",
        StoryNumberOperation.Subtract => "Subtract",
        StoryNumberOperation.Assign => "Set",
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    /// <summary>Applies the operation; the caller rejects a non-finite result.</summary>
    public static double Apply(StoryNumberOperation operation, double value, double literal) => operation switch
    {
        StoryNumberOperation.Add => value + literal,
        StoryNumberOperation.Subtract => value - literal,
        StoryNumberOperation.Assign => literal,
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };
}
