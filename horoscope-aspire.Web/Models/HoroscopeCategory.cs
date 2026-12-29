namespace horoscope_aspire.Web.Models;

public sealed record HoroscopeCategory(
    string Id,
    string Label,
    string Glyph,
    string Description);

public static class HoroscopeCatalog
{
    public static IReadOnlyList<HoroscopeCategory> Categories { get; } =
    [
        new("general", "General", "✦", "Overall cosmic weather and daily momentum"),
        new("career", "Career", "◈", "Work, ambition, and practical breakthroughs"),
        new("love", "Love", "♡", "Relationships, attraction, and heart alignment"),
        new("wellness", "Wellness", "✧", "Energy, rest, and mind-body balance"),
        new("birthday", "Birthday", "✺", "Solar-return themes for the year ahead"),
    ];

    public static bool IsValidCategory(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return false;
        }

        var normalized = category.Trim().ToLowerInvariant();
        return Categories.Any(item => item.Id == normalized);
    }

    public static HoroscopeCategory GetById(string? category)
    {
        var normalized = category?.Trim().ToLowerInvariant();
        return Categories.FirstOrDefault(item => item.Id == normalized) ?? Categories[0];
    }
}
