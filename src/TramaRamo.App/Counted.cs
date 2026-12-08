namespace TramaRamo.App;

/// <summary>Formats a count with the matching noun ("1 slide", "3 slides") so messages read correctly at 1.</summary>
internal static class Counted
{
    public static string Of(int count, string singular, string plural) =>
        count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) + " " + (count == 1 ? singular : plural);
}
