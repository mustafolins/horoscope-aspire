using Bunit;
using horoscope_aspire.Web.Components.Pages;
using horoscope_aspire.Web.Models;
using horoscope_aspire.Web.Services;
using horoscope_aspire.Web.ViewModels;

namespace horoscope_aspire.Tests;

public class ObservatoryComponentTests
{
    [Test]
    public async Task HomeRendersHeroAndReflectsLiveReadinessUpdates()
    {
        var client = new StubHoroscopeClient();
        var interop = new StubObservatoryInterop();

        await using var ctx = CreateContext(client, interop, out var viewModel);
        var cut = ctx.Render<Home>();

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("#observatory-title").TextContent, Is.EqualTo("Celestial Observatory"));
            Assert.That(cut.Find(".hero-lead").TextContent, Does.Contain("Qwen/Qwen2.5-3B-Instruct-GGUF"));
            Assert.That(cut.Find(".readiness-badge").ClassList, Contains.Item("status-warming"));
            Assert.That(cut.Find(".status-label").TextContent, Does.Contain("Warming"));
            Assert.That(cut.Find(".status-subtext").TextContent, Does.Contain("Qwen2.5-3B-Instruct"));
        });

        await cut.InvokeAsync(() =>
            viewModel.Readiness.MarkReadyFromGeneration("Qwen/Qwen2.5-3B-Instruct-GGUF", "cpu"));

        cut.WaitForAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(cut.Find(".readiness-badge").ClassList, Contains.Item("status-ready"));
                Assert.That(cut.Find(".status-label").TextContent, Does.Contain("Ready"));
                Assert.That(cut.Find(".status-subtext").TextContent, Is.EqualTo("Qwen2.5-3B-Instruct · cpu"));
            });
        });

        await cut.InvokeAsync(() => viewModel.Readiness.MarkOffline("Sidecar unreachable"));

        cut.WaitForAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(cut.Find(".readiness-badge").ClassList, Contains.Item("status-offline"));
                Assert.That(cut.Find(".status-label").TextContent, Does.Contain("Offline"));
                Assert.That(cut.Find(".status-retry").TextContent.Trim(), Is.EqualTo("Retry"));
            });
        });
    }

    [Test]
    public async Task ClickingZodiacCardUpdatesSignDossierAndReadingCardHeading()
    {
        await using var ctx = CreateContext(new StubHoroscopeClient(), new StubObservatoryInterop(), out var viewModel);
        var cut = ctx.Render<Home>();

        var scorpioButton = cut.FindAll(".zodiac-card")
            .Single(button => button.TextContent.Contains("Scorpio", StringComparison.Ordinal));

        scorpioButton.Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(viewModel.Zodiac.SelectedSign.Id, Is.EqualTo("scorpio"));
                Assert.That(cut.Find(".dossier-name").TextContent, Is.EqualTo("Scorpio"));
                Assert.That(cut.Find(".sign-dossier").ClassList, Contains.Item("element-water"));
                Assert.That(cut.Find(".reading-empty__title").TextContent, Is.EqualTo("Scorpio · General"));
            });
        });
    }

    [Test]
    public async Task ClickingCategoryPillUpdatesActiveCategoryAndPreviewDailySeed()
    {
        await using var ctx = CreateContext(new StubHoroscopeClient(), new StubObservatoryInterop(), out var viewModel);
        var cut = ctx.Render<Home>();

        var initialSeed = viewModel.PreviewDailySeed;
        Assert.That(cut.Find(".mode-option__detail").TextContent, Does.Contain($"#{initialSeed}"));

        var careerPill = cut.FindAll(".category-pill")
            .Single(button => button.TextContent.Contains("Career", StringComparison.Ordinal));

        careerPill.Click();

        var expectedSeed = DailySeedCalculator.ComputeSeed(viewModel.Today, viewModel.Zodiac.SelectedSign.Id, "career");

        cut.WaitForAssertion(() =>
        {
            var activeCareerPill = cut.FindAll(".category-pill")
                .Single(button => button.TextContent.Contains("Career", StringComparison.Ordinal));

            Assert.Multiple(() =>
            {
                Assert.That(viewModel.Tuning.SelectedCategory.Id, Is.EqualTo("career"));
                Assert.That(activeCareerPill.ClassList, Contains.Item("is-active"));
                Assert.That(activeCareerPill.HasAttribute("aria-pressed"), Is.True);
                Assert.That(cut.Find(".console-tag").TextContent, Does.Contain("Career"));
                Assert.That(cut.Find(".mode-option__detail").TextContent, Does.Contain($"#{expectedSeed}"));
                Assert.That(expectedSeed, Is.Not.EqualTo(initialSeed));
            });
        });
    }

    [Test]
    public async Task GenerateHoroscopeDisplaysReadingAddsJournalEntryAndCopiesToClipboard()
    {
        const string firstParagraph = "Quiet confidence opens an unexpected corridor today.";
        const string secondParagraph = "Follow the thread that rewards patience.";
        const string thirdParagraph = "By dusk, a steady decision anchors your momentum.";

        var client = new StubHoroscopeClient
        {
            GenerateHandler = request => Task.FromResult(new HoroscopeGenerateResponse
            {
                Horoscope = $"{firstParagraph}\n\n{secondParagraph}\n\n{thirdParagraph}",
                Category = request.Category,
                Sign = request.Sign,
                Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
                Device = "cpu",
                Seed = request.Seed ?? 9001,
                LatencyMs = 412.0,
            }),
        };
        var interop = new StubObservatoryInterop();

        await using var ctx = CreateContext(client, interop, out _);
        var cut = ctx.Render<Home>();

        await cut.InvokeAsync(() => cut.Find(".generate-button").Click());

        cut.WaitForAssertion(() =>
        {
            var paragraphs = cut.FindAll(".reading-paragraph").Select(p => p.TextContent).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(paragraphs, Is.EqualTo(new[] { firstParagraph, secondParagraph, thirdParagraph }));
                Assert.That(cut.Find(".reading-telemetry").TextContent, Does.Contain("Qwen/Qwen2.5-3B-Instruct-GGUF"));
                Assert.That(cut.Find(".journal-count").TextContent.Trim(), Is.EqualTo("1"));
                Assert.That(cut.FindAll(".journal-card"), Has.Count.EqualTo(1));
                Assert.That(cut.Find(".journal-card__snippet").TextContent, Does.Contain(firstParagraph));
            });
        });

        var copyButton = cut.FindAll(".reading-actions button")
            .Single(button => button.TextContent.Contains("Copy to Clipboard", StringComparison.Ordinal));

        await cut.InvokeAsync(() => copyButton.Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(interop.CopiedTexts, Has.Count.EqualTo(1));
                Assert.That(interop.CopiedTexts[0], Does.Contain(firstParagraph).And.Contain(secondParagraph));
                Assert.That(cut.Find(".copy-feedback").TextContent, Is.EqualTo("Copied to clipboard"));
            });
        });
    }

    [Test]
    public async Task ExpandingOracleTuningPanelShowsSlidersAndResetDefaultsRestoresValues()
    {
        await using var ctx = CreateContext(new StubHoroscopeClient(), new StubObservatoryInterop(), out var viewModel);
        var cut = ctx.Render<Home>();

        Assert.That(cut.FindAll("#oracle-tuning-panel"), Is.Empty);
        Assert.That(cut.Find(".tuning-toggle").HasAttribute("aria-expanded"), Is.False);

        cut.Find(".tuning-toggle").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(cut.Find(".tuning-toggle").HasAttribute("aria-expanded"), Is.True);
                Assert.That(cut.FindAll("#tuning-temperature"), Has.Count.EqualTo(1));
                Assert.That(cut.FindAll("#tuning-max-tokens"), Has.Count.EqualTo(1));
            });
        });

        cut.Find("#tuning-temperature").Input("1.25");
        cut.Find("#tuning-max-tokens").Input("400");

        cut.WaitForAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(viewModel.Tuning.Temperature, Is.EqualTo(1.25));
                Assert.That(viewModel.Tuning.MaxNewTokens, Is.EqualTo(400));
                Assert.That(cut.Find(".tuning-toggle__summary").TextContent, Does.Contain("Temp 1.25 · 400 tok"));
            });
        });

        var resetButton = cut.Find(".tuning-actions .text-action");
        resetButton.Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(viewModel.Tuning.Temperature, Is.EqualTo(OracleTuningViewModel.DefaultTemperature));
                Assert.That(viewModel.Tuning.MaxNewTokens, Is.EqualTo(OracleTuningViewModel.DefaultMaxTokens));
                Assert.That(cut.Find(".tuning-toggle__summary").TextContent, Does.Contain("Temp 0.80 · 320 tok"));
            });
        });
    }

    [Test]
    public async Task StarterPromptChipPopulatesQuestionTextareaAndEnablesAskButton()
    {
        await using var ctx = CreateContext(new StubHoroscopeClient(), new StubObservatoryInterop(), out var viewModel);
        var cut = ctx.Render<Home>();

        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("#oracle-ask-heading").TextContent, Is.EqualTo("Consult the Horoscope Oracle"));
            Assert.That(cut.Find(".ask-button").HasAttribute("disabled"), Is.True);
            Assert.That(cut.Find("#oracle-question-input").GetAttribute("value"), Is.EqualTo(string.Empty));
        });

        var expectedPrompt = OracleQuestionViewModel.SuggestedPrompts[0];
        cut.FindAll(".prompt-chip")[0].Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(viewModel.OracleQuestion.Question, Is.EqualTo(expectedPrompt));
                Assert.That(cut.Find("#oracle-question-input").GetAttribute("value"), Is.EqualTo(expectedPrompt));
                Assert.That(cut.Find(".ask-button").HasAttribute("disabled"), Is.False);
                Assert.That(
                    cut.Find(".oracle-char-count").TextContent,
                    Does.Contain($"{OracleQuestionViewModel.MaxQuestionLength - expectedPrompt.Length} characters left"));
            });
        });
    }

    [Test]
    public async Task AskOracleRendersQuotedQuestionAutoRoutedBadgeAnswerHistoryAndCopies()
    {
        const string firstParagraph = "A bold step opens a wider horizon.";
        const string secondParagraph = "Stay steady as momentum builds.";
        const string thirdParagraph = "Trust the quiet clarity that arrives tonight.";

        var client = new StubHoroscopeClient
        {
            AskHandler = request => Task.FromResult(new OracleAskResponse
            {
                Question = request.Question,
                Answer = $"{firstParagraph}\n\n{secondParagraph}\n\n{thirdParagraph}",
                ResolvedCategory = "career",
                CategoryInferred = true,
                Sign = request.Sign,
                Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
                Device = "cpu",
                Seed = 7070,
                LatencyMs = 345.0,
            }),
        };
        var interop = new StubObservatoryInterop();

        await using var ctx = CreateContext(client, interop, out _);
        var cut = ctx.Render<Home>();

        var prompt = OracleQuestionViewModel.SuggestedPrompts[0];
        cut.FindAll(".prompt-chip")[0].Click();
        await cut.InvokeAsync(() => cut.Find(".ask-button").Click());

        cut.WaitForAssertion(() =>
        {
            var paragraphs = cut.FindAll(".oracle-answer__paragraph").Select(p => p.TextContent).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(cut.Find(".oracle-answer__question").TextContent, Does.Contain(prompt));
                Assert.That(cut.Find(".answer-badge--category").TextContent, Does.Contain("Auto-routed → Career"));
                Assert.That(paragraphs, Is.EqualTo(new[] { firstParagraph, secondParagraph, thirdParagraph }));
                Assert.That(cut.Find(".oracle-telemetry").TextContent, Does.Contain("Qwen/Qwen2.5-3B-Instruct-GGUF"));
                Assert.That(cut.Find(".oracle-history__count").TextContent.Trim(), Is.EqualTo("1"));
                Assert.That(cut.FindAll(".oracle-history__card"), Has.Count.EqualTo(1));
                Assert.That(cut.Find(".oracle-history__question").TextContent, Does.Contain(prompt));
            });
        });

        var copyButton = cut.FindAll(".oracle-answer__actions button")
            .Single(button => button.TextContent.Contains("Copy Answer", StringComparison.Ordinal));

        await cut.InvokeAsync(() => copyButton.Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(interop.CopiedTexts, Has.Count.EqualTo(1));
                Assert.That(interop.CopiedTexts[0], Does.Contain(prompt).And.Contain(firstParagraph));
                Assert.That(cut.Find(".oracle-answer__actions .copy-feedback").TextContent, Is.EqualTo("Copied to clipboard"));
            });
        });
    }

    private static BunitContext CreateContext(
        IHoroscopeClient client,
        IObservatoryInterop interop,
        out HoroscopeObservatoryViewModel viewModel)
    {
        var ctx = new BunitContext();
        var timeProvider = new FixedTimeProvider(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
        var vm = new HoroscopeObservatoryViewModel(client, interop, timeProvider);

        ctx.Services.AddSingleton(client);
        ctx.Services.AddSingleton(interop);
        ctx.Services.AddSingleton(vm);

        viewModel = vm;
        return ctx;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class StubHoroscopeClient : IHoroscopeClient
    {
        public Func<HoroscopeGenerateRequest, Task<HoroscopeGenerateResponse>> GenerateHandler { get; set; } =
            request => Task.FromResult(new HoroscopeGenerateResponse
            {
                Horoscope = "Clear skies favor thoughtful momentum.",
                Category = request.Category,
                Sign = request.Sign,
                Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
                Device = "cpu",
                Seed = request.Seed ?? 1001,
                LatencyMs = 240.0,
            });

        public Func<OracleAskRequest, Task<OracleAskResponse>> AskHandler { get; set; } =
            request => Task.FromResult(new OracleAskResponse
            {
                Question = request.Question,
                Answer = "Patience and clarity reveal the next step.",
                ResolvedCategory = request.Category is null or "auto" ? "career" : request.Category,
                CategoryInferred = request.Category is null or "auto",
                Sign = request.Sign,
                Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
                Device = "cpu",
                Seed = request.Seed ?? 2002,
                LatencyMs = 280.0,
            });

        public Task<HoroscopeReadinessResponse> GetReadinessAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new HoroscopeReadinessResponse
            {
                Ready = false,
                Loading = true,
                Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
                Device = "cpu",
                Categories = ["general", "career", "love", "wellness", "birthday"],
            });

        public Task<HoroscopeWarmupResponse> WarmupAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new HoroscopeWarmupResponse { Status = "loading" });

        public Task<HoroscopeGenerateResponse> GenerateAsync(
            HoroscopeGenerateRequest request,
            CancellationToken cancellationToken = default) =>
            GenerateHandler(request);

        public Task<OracleAskResponse> AskOracleAsync(
            OracleAskRequest request,
            CancellationToken cancellationToken = default) =>
            AskHandler(request);
    }

    private sealed class StubObservatoryInterop : IObservatoryInterop
    {
        public List<string> CopiedTexts { get; } = [];
        public List<string> ScrolledElementIds { get; } = [];

        public Task<bool> CopyToClipboardAsync(string text, CancellationToken cancellationToken = default)
        {
            CopiedTexts.Add(text);
            return Task.FromResult(true);
        }

        public Task ScrollToElementAsync(string elementId, CancellationToken cancellationToken = default)
        {
            ScrolledElementIds.Add(elementId);
            return Task.CompletedTask;
        }
    }
}
