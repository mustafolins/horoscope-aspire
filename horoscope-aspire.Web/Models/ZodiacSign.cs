namespace horoscope_aspire.Web.Models;

public sealed record ZodiacSign(
    string Id,
    string Name,
    string Symbol,
    string DateRange,
    string Element,
    string Modality,
    string RulingPlanet,
    string Motto,
    int StartMonth,
    int StartDay,
    int EndMonth,
    int EndDay)
{
    public string ElementClass => $"element-{Element.ToLowerInvariant()}";
}

public static class ZodiacCatalog
{
    public static IReadOnlyList<ZodiacSign> All { get; } =
    [
        new("aries", "Aries", "♈", "Mar 21 – Apr 19", "Fire", "Cardinal", "Mars", "Bold initiative & spark", 3, 21, 4, 19),
        new("taurus", "Taurus", "♉", "Apr 20 – May 20", "Earth", "Fixed", "Venus", "Grounded devotion & craft", 4, 20, 5, 20),
        new("gemini", "Gemini", "♊", "May 21 – Jun 20", "Air", "Mutable", "Mercury", "Curiosity & quick wit", 5, 21, 6, 20),
        new("cancer", "Cancer", "♋", "Jun 21 – Jul 22", "Water", "Cardinal", "Moon", "Intuition & shelter", 6, 21, 7, 22),
        new("leo", "Leo", "♌", "Jul 23 – Aug 22", "Fire", "Fixed", "Sun", "Radiance & generous heart", 7, 23, 8, 22),
        new("virgo", "Virgo", "♍", "Aug 23 – Sep 22", "Earth", "Mutable", "Mercury", "Clarity & quiet precision", 8, 23, 9, 22),
        new("libra", "Libra", "♎", "Sep 23 – Oct 22", "Air", "Cardinal", "Venus", "Harmony & discerning grace", 9, 23, 10, 22),
        new("scorpio", "Scorpio", "♏", "Oct 23 – Nov 21", "Water", "Fixed", "Pluto", "Depth & transformation", 10, 23, 11, 21),
        new("sagittarius", "Sagittarius", "♐", "Nov 22 – Dec 21", "Fire", "Mutable", "Jupiter", "Horizon & candid spirit", 11, 22, 12, 21),
        new("capricorn", "Capricorn", "♑", "Dec 22 – Jan 19", "Earth", "Cardinal", "Saturn", "Resolve & enduring ascent", 12, 22, 1, 19),
        new("aquarius", "Aquarius", "♒", "Jan 20 – Feb 18", "Air", "Fixed", "Uranus", "Vision & original currents", 1, 20, 2, 18),
        new("pisces", "Pisces", "♓", "Feb 19 – Mar 20", "Water", "Mutable", "Neptune", "Empathy & dreaming tides", 2, 19, 3, 20),
    ];

    public static ZodiacSign? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var normalized = id.Trim().ToLowerInvariant();
        return All.FirstOrDefault(sign => sign.Id == normalized);
    }

    public static ZodiacSign FromBirthDate(int month, int day)
    {
        if (month is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month), "Month must be between 1 and 12.");
        }

        var maxDays = DateTime.DaysInMonth(2024, month);
        if (day < 1 || day > maxDays)
        {
            throw new ArgumentOutOfRangeException(nameof(day), $"Day must be between 1 and {maxDays} for month {month}.");
        }

        return (month, day) switch
        {
            (3, >= 21) or (4, <= 19) => All[0],
            (4, >= 20) or (5, <= 20) => All[1],
            (5, >= 21) or (6, <= 20) => All[2],
            (6, >= 21) or (7, <= 22) => All[3],
            (7, >= 23) or (8, <= 22) => All[4],
            (8, >= 23) or (9, <= 22) => All[5],
            (9, >= 23) or (10, <= 22) => All[6],
            (10, >= 23) or (11, <= 21) => All[7],
            (11, >= 22) or (12, <= 21) => All[8],
            (12, >= 22) or (1, <= 19) => All[9],
            (1, >= 20) or (2, <= 18) => All[10],
            _ => All[11],
        };
    }

    public static ZodiacSign FromBirthDate(DateOnly date) => FromBirthDate(date.Month, date.Day);
}
