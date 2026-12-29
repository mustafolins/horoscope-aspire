using horoscope_aspire.Web.Models;
using horoscope_aspire.Web.Services;

namespace horoscope_aspire.Tests;

public class ZodiacCatalogTests
{
    [Test]
    public void CatalogContainsAllTwelveDistinctZodiacSigns()
    {
        var signs = ZodiacCatalog.All;

        Assert.Multiple(() =>
        {
            Assert.That(signs, Has.Count.EqualTo(12));
            Assert.That(signs.Select(s => s.Id), Is.Unique);
            Assert.That(signs.Select(s => s.Name), Is.Unique);
            Assert.That(signs.Select(s => s.Symbol), Is.Unique);

            foreach (var sign in signs)
            {
                Assert.That(sign.Id, Is.Not.Empty);
                Assert.That(sign.Name, Is.Not.Empty);
                Assert.That(sign.Symbol, Is.Not.Empty);
                Assert.That(sign.DateRange, Is.Not.Empty);
                Assert.That(sign.Element, Is.AnyOf("Fire", "Earth", "Air", "Water"));
                Assert.That(sign.Modality, Is.AnyOf("Cardinal", "Fixed", "Mutable"));
                Assert.That(sign.RulingPlanet, Is.Not.Empty);
                Assert.That(sign.Motto, Is.Not.Empty);
                Assert.That(sign.ElementClass, Is.EqualTo($"element-{sign.Element.ToLowerInvariant()}"));
            }
        });
    }

    [TestCase("aries", "Aries")]
    [TestCase("  Leo  ", "Leo")]
    [TestCase("CAPRICORN", "Capricorn")]
    [TestCase("pisces", "Pisces")]
    public void FindByIdNormalizesCaseAndWhitespace(string input, string expectedName)
    {
        var sign = ZodiacCatalog.FindById(input);

        Assert.That(sign, Is.Not.Null);
        Assert.That(sign!.Name, Is.EqualTo(expectedName));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("ophiuchus")]
    public void FindByIdReturnsNullForUnknownOrBlankInput(string? input)
    {
        Assert.That(ZodiacCatalog.FindById(input), Is.Null);
    }

    [TestCase(3, 21, "aries")]
    [TestCase(4, 19, "aries")]
    [TestCase(4, 20, "taurus")]
    [TestCase(5, 20, "taurus")]
    [TestCase(5, 21, "gemini")]
    [TestCase(6, 20, "gemini")]
    [TestCase(6, 21, "cancer")]
    [TestCase(7, 22, "cancer")]
    [TestCase(7, 23, "leo")]
    [TestCase(8, 22, "leo")]
    [TestCase(8, 23, "virgo")]
    [TestCase(9, 22, "virgo")]
    [TestCase(9, 23, "libra")]
    [TestCase(10, 22, "libra")]
    [TestCase(10, 23, "scorpio")]
    [TestCase(11, 21, "scorpio")]
    [TestCase(11, 22, "sagittarius")]
    [TestCase(12, 21, "sagittarius")]
    [TestCase(12, 22, "capricorn")]
    [TestCase(12, 31, "capricorn")]
    [TestCase(1, 1, "capricorn")]
    [TestCase(1, 19, "capricorn")]
    [TestCase(1, 20, "aquarius")]
    [TestCase(2, 18, "aquarius")]
    [TestCase(2, 19, "pisces")]
    [TestCase(2, 29, "pisces")]
    [TestCase(3, 20, "pisces")]
    public void FromBirthDateResolvesAllBoundaryDatesAndLeapDay(int month, int day, string expectedSignId)
    {
        var fromMonthDay = ZodiacCatalog.FromBirthDate(month, day);
        var fromDateOnly = ZodiacCatalog.FromBirthDate(new DateOnly(2024, month, day));

        Assert.Multiple(() =>
        {
            Assert.That(fromMonthDay.Id, Is.EqualTo(expectedSignId));
            Assert.That(fromDateOnly, Is.EqualTo(fromMonthDay));
        });
    }

    [TestCase(0, 15)]
    [TestCase(13, 1)]
    [TestCase(1, 0)]
    [TestCase(1, 32)]
    [TestCase(2, 30)]
    [TestCase(4, 31)]
    [TestCase(11, 31)]
    public void FromBirthDateThrowsOnInvalidMonthOrDay(int month, int day)
    {
        Assert.That(() => ZodiacCatalog.FromBirthDate(month, day), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void HoroscopeCatalogExposesExpectedCategoriesAndLookup()
    {
        var expectedIds = new[] { "general", "career", "love", "wellness", "birthday" };

        Assert.Multiple(() =>
        {
            Assert.That(HoroscopeCatalog.Categories.Select(c => c.Id), Is.EqualTo(expectedIds));
            foreach (var category in HoroscopeCatalog.Categories)
            {
                Assert.That(category.Label, Is.Not.Empty);
                Assert.That(category.Glyph, Is.Not.Empty);
                Assert.That(category.Description, Is.Not.Empty);
                Assert.That(HoroscopeCatalog.IsValidCategory(category.Id), Is.True);
            }

            Assert.That(HoroscopeCatalog.IsValidCategory("  LOVE  "), Is.True);
            Assert.That(HoroscopeCatalog.IsValidCategory(null), Is.False);
            Assert.That(HoroscopeCatalog.IsValidCategory(""), Is.False);
            Assert.That(HoroscopeCatalog.IsValidCategory("finance"), Is.False);

            Assert.That(HoroscopeCatalog.GetById("CAREER").Id, Is.EqualTo("career"));
            Assert.That(HoroscopeCatalog.GetById("unknown").Id, Is.EqualTo("general"));
            Assert.That(HoroscopeCatalog.GetById(null).Id, Is.EqualTo("general"));
        });
    }

    [Test]
    public void DailySeedCalculatorIsDeterministicAndCaseInsensitive()
    {
        var date = new DateOnly(2026, 6, 15);

        var seedA = DailySeedCalculator.ComputeSeed(date, "scorpio", "love");
        var seedB = DailySeedCalculator.ComputeSeed(date, "  SCORPIO ", " Love ");

        Assert.Multiple(() =>
        {
            Assert.That(seedA, Is.GreaterThan(0));
            Assert.That(seedB, Is.EqualTo(seedA));
        });
    }

    [Test]
    public void DailySeedCalculatorProducesDistinctSeedsAcrossSignsCategoriesAndDates()
    {
        var date = new DateOnly(2026, 6, 15);

        var signSeeds = ZodiacCatalog.All
            .Select(sign => DailySeedCalculator.ComputeSeed(date, sign.Id, "general"))
            .ToList();

        var categorySeeds = HoroscopeCatalog.Categories
            .Select(category => DailySeedCalculator.ComputeSeed(date, "aries", category.Id))
            .ToList();

        var dateSeeds = Enumerable.Range(0, 14)
            .Select(offset => DailySeedCalculator.ComputeSeed(date.AddDays(offset), "aries", "general"))
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(signSeeds, Is.Unique);
            Assert.That(signSeeds, Has.All.GreaterThan(0));
            Assert.That(categorySeeds, Is.Unique);
            Assert.That(categorySeeds, Has.All.GreaterThan(0));
            Assert.That(dateSeeds, Is.Unique);
            Assert.That(dateSeeds, Has.All.GreaterThan(0));
        });
    }
}
