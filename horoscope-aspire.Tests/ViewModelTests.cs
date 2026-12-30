using System.ComponentModel;
using horoscope_aspire.Web.Models;
using horoscope_aspire.Web.Services;
using horoscope_aspire.Web.ViewModels;

namespace horoscope_aspire.Tests;

public class ViewModelTests
{
    [Test]
    public void ZodiacSelectionInitializesFromDateAndSelectSignClearsBirthdayMessage()
    {
        var vm = new ZodiacSelectionViewModel(new DateOnly(2026, 7, 25));
        var changedProperties = new List<string?>();
        vm.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        Assert.Multiple(() =>
        {
            Assert.That(vm.SelectedSign.Id, Is.EqualTo("leo"));
            Assert.That(vm.BirthMonth, Is.EqualTo(7));
            Assert.That(vm.BirthDay, Is.EqualTo(25));
            Assert.That(vm.MaxDaysInBirthMonth, Is.EqualTo(31));
            Assert.That(vm.BirthdayMatchMessage, Is.Null);
        });

        vm.ApplyBirthdayLookup();
        Assert.That(vm.BirthdayMatchMessage, Does.Contain("Jul 25").And.Contain("Leo"));

        changedProperties.Clear();
        var pisces = ZodiacCatalog.FindById("pisces")!;
        vm.SelectSign(pisces);

        Assert.Multiple(() =>
        {
            Assert.That(vm.SelectedSign, Is.EqualTo(pisces));
            Assert.That(vm.BirthdayMatchMessage, Is.Null);
            Assert.That(changedProperties, Contains.Item(nameof(ZodiacSelectionViewModel.SelectedSign)));
            Assert.That(changedProperties, Contains.Item(nameof(ZodiacSelectionViewModel.BirthdayMatchMessage)));
        });
    }

    [Test]
    public void ZodiacSelectionSetBirthMonthClampsDayAndRaisesNotifications()
    {
        var vm = new ZodiacSelectionViewModel(new DateOnly(2026, 1, 31));
        var changedProperties = new List<string?>();
        vm.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        vm.SetBirthMonth(2);

        Assert.Multiple(() =>
        {
            Assert.That(vm.BirthMonth, Is.EqualTo(2));
            Assert.That(vm.MaxDaysInBirthMonth, Is.EqualTo(29));
            Assert.That(vm.BirthDay, Is.EqualTo(29));
            Assert.That(vm.SelectedSign.Id, Is.EqualTo("pisces"));
            Assert.That(vm.BirthdayMatchMessage, Does.Contain("Feb 29").And.Contain("Pisces"));
            Assert.That(changedProperties, Contains.Item(nameof(ZodiacSelectionViewModel.BirthMonth)));
            Assert.That(changedProperties, Contains.Item(nameof(ZodiacSelectionViewModel.MaxDaysInBirthMonth)));
            Assert.That(changedProperties, Contains.Item(nameof(ZodiacSelectionViewModel.BirthDay)));
            Assert.That(changedProperties, Contains.Item(nameof(ZodiacSelectionViewModel.SelectedSign)));
            Assert.That(changedProperties, Contains.Item(nameof(ZodiacSelectionViewModel.BirthdayMatchMessage)));
        });

        vm.SetBirthDay(99);
        Assert.That(vm.BirthDay, Is.EqualTo(29));

        vm.SetBirthMonth(12);
        vm.SetBirthDay(25);
        Assert.Multiple(() =>
        {
            Assert.That(vm.SelectedSign.Id, Is.EqualTo("capricorn"));
            Assert.That(vm.BirthdayMatchMessage, Does.Contain("Dec 25").And.Contain("Capricorn"));
        });
    }

    [Test]
    public void OracleTuningManagesDefaultsClampingTogglesAndReset()
    {
        var vm = new OracleTuningViewModel();
        var changedProperties = new List<string?>();
        vm.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        Assert.Multiple(() =>
        {
            Assert.That(OracleTuningViewModel.DefaultTemperature, Is.EqualTo(0.8));
            Assert.That(OracleTuningViewModel.MinMaxTokens, Is.EqualTo(120));
            Assert.That(OracleTuningViewModel.MaxMaxTokens, Is.EqualTo(480));
            Assert.That(OracleTuningViewModel.DefaultMaxTokens, Is.EqualTo(320));
            Assert.That(vm.SelectedCategory.Id, Is.EqualTo("general"));
            Assert.That(vm.IsDailyMode, Is.True);
            Assert.That(vm.IsTuningExpanded, Is.False);
            Assert.That(vm.Temperature, Is.EqualTo(OracleTuningViewModel.DefaultTemperature));
            Assert.That(vm.MaxNewTokens, Is.EqualTo(OracleTuningViewModel.DefaultMaxTokens));
        });

        var love = HoroscopeCatalog.GetById("love");
        vm.SelectCategory(love);
        vm.SetReadingMode(false);
        vm.ToggleTuningPanel();
        vm.SetTemperature(0.1);
        Assert.That(vm.Temperature, Is.EqualTo(OracleTuningViewModel.MinTemperature));

        vm.SetTemperature(2.5);
        Assert.That(vm.Temperature, Is.EqualTo(OracleTuningViewModel.MaxTemperature));

        vm.SetTemperature(double.NaN);
        Assert.That(vm.Temperature, Is.EqualTo(OracleTuningViewModel.MaxTemperature));

        vm.SetMaxNewTokens(20);
        Assert.That(vm.MaxNewTokens, Is.EqualTo(OracleTuningViewModel.MinMaxTokens));

        vm.SetMaxNewTokens(500);
        Assert.That(vm.MaxNewTokens, Is.EqualTo(OracleTuningViewModel.MaxMaxTokens));

        Assert.Multiple(() =>
        {
            Assert.That(vm.SelectedCategory, Is.EqualTo(love));
            Assert.That(vm.IsDailyMode, Is.False);
            Assert.That(vm.IsTuningExpanded, Is.True);
            Assert.That(changedProperties, Contains.Item(nameof(OracleTuningViewModel.SelectedCategory)));
            Assert.That(changedProperties, Contains.Item(nameof(OracleTuningViewModel.IsDailyMode)));
            Assert.That(changedProperties, Contains.Item(nameof(OracleTuningViewModel.IsTuningExpanded)));
            Assert.That(changedProperties, Contains.Item(nameof(OracleTuningViewModel.Temperature)));
            Assert.That(changedProperties, Contains.Item(nameof(OracleTuningViewModel.MaxNewTokens)));
        });

        vm.ResetDefaults();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Temperature, Is.EqualTo(OracleTuningViewModel.DefaultTemperature));
            Assert.That(vm.MaxNewTokens, Is.EqualTo(OracleTuningViewModel.DefaultMaxTokens));
        });
    }

    [Test]
    public void ReadingJournalRecordsPrependsCapsAtMaxEntriesSelectsAndClears()
    {
        var vm = new ReadingJournalViewModel();
        var entries = Enumerable.Range(1, ReadingJournalViewModel.MaxEntries + 3)
            .Select(i => CreateReadingEntry($"Reading #{i}", i))
            .ToList();

        foreach (var entry in entries)
        {
            vm.RecordReading(entry);
        }

        Assert.Multiple(() =>
        {
            Assert.That(vm.Count, Is.EqualTo(ReadingJournalViewModel.MaxEntries));
            Assert.That(vm.Entries, Has.Count.EqualTo(ReadingJournalViewModel.MaxEntries));
            Assert.That(vm.CurrentReading, Is.SameAs(entries[^1]));
            Assert.That(vm.Entries[0], Is.SameAs(entries[^1]));
            Assert.That(vm.Entries[^1], Is.SameAs(entries[3]));
            Assert.That(vm.IsActive(entries[^1]), Is.True);
            Assert.That(vm.IsActive(entries[^2]), Is.False);
        });

        var older = entries[^5];
        vm.SelectEntry(older);

        Assert.Multiple(() =>
        {
            Assert.That(vm.CurrentReading, Is.SameAs(older));
            Assert.That(vm.IsActive(older), Is.True);
            Assert.That(vm.IsActive(entries[^1]), Is.False);
        });

        var clearedNotifications = new List<string?>();
        vm.PropertyChanged += (_, args) => clearedNotifications.Add(args.PropertyName);
        vm.Clear();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Count, Is.EqualTo(0));
            Assert.That(vm.Entries, Is.Empty);
            Assert.That(clearedNotifications, Contains.Item(nameof(ReadingJournalViewModel.Entries)));
            Assert.That(clearedNotifications, Contains.Item(nameof(ReadingJournalViewModel.Count)));
        });
    }

    [Test]
    public void ReadingJournalBuildSnippetNormalizesAndTruncatesLongText()
    {
        var shortText = "  Stars   align\n\ttonight.  ";
        var longText = new string('a', 40) + " " + new string('b', 40);

        var normalizedShort = ReadingJournalViewModel.BuildSnippet(shortText, maxLength: 64);
        var truncated = ReadingJournalViewModel.BuildSnippet(longText, maxLength: 25);

        Assert.Multiple(() =>
        {
            Assert.That(ReadingJournalViewModel.BuildSnippet("   "), Is.EqualTo(string.Empty));
            Assert.That(normalizedShort, Is.EqualTo("Stars align tonight."));
            Assert.That(truncated, Does.EndWith("…"));
            Assert.That(truncated.Length, Is.LessThanOrEqualTo(25));
        });
    }

    [Test]
    public async Task SidecarReadinessTransitionsAcrossWarmingReadyAndOfflineStates()
    {
        var readyResponse = new HoroscopeReadinessResponse
        {
            Ready = true,
            Loading = false,
            Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
            Device = "cpu",
            Categories = ["general", "career", "love", "wellness", "birthday"],
        };

        var client = new FakeHoroscopeClient
        {
            WarmupHandler = _ => Task.FromResult(new HoroscopeWarmupResponse { Status = "loading" }),
            ReadinessHandler = _ => Task.FromResult(readyResponse),
        };

        await using var vm = new SidecarReadinessViewModel(client, TimeSpan.FromMinutes(5), new FixedTimeProvider());

        Assert.Multiple(() =>
        {
            Assert.That(vm.Status, Is.EqualTo(SidecarStatus.Warming));
            Assert.That(vm.IsReady, Is.False);
            Assert.That(vm.StatusClass, Is.EqualTo("status-warming"));
            Assert.That(vm.StatusLabel, Is.EqualTo("Warming"));
            Assert.That(vm.Subtext, Does.Contain("Qwen2.5-3B-Instruct"));
        });

        await vm.RetryAsync();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Status, Is.EqualTo(SidecarStatus.Ready));
            Assert.That(vm.IsReady, Is.True);
            Assert.That(vm.Readiness, Is.EqualTo(readyResponse));
            Assert.That(vm.StatusClass, Is.EqualTo("status-ready"));
            Assert.That(vm.StatusLabel, Is.EqualTo("Ready"));
            Assert.That(vm.Subtext, Is.EqualTo("Qwen2.5-3B-Instruct · cpu"));
        });

        vm.MarkOffline("Sidecar unreachable.");
        Assert.Multiple(() =>
        {
            Assert.That(vm.Status, Is.EqualTo(SidecarStatus.Offline));
            Assert.That(vm.IsReady, Is.False);
            Assert.That(vm.StatusClass, Is.EqualTo("status-offline"));
            Assert.That(vm.StatusLabel, Is.EqualTo("Offline"));
            Assert.That(vm.Subtext, Is.EqualTo("Sidecar unreachable."));
        });

        vm.MarkReadyFromGeneration("Qwen/Qwen2.5-3B-Instruct-GGUF", "cuda");
        Assert.Multiple(() =>
        {
            Assert.That(vm.Status, Is.EqualTo(SidecarStatus.Ready));
            Assert.That(vm.IsReady, Is.True);
            Assert.That(vm.Subtext, Is.EqualTo("Qwen2.5-3B-Instruct · cuda"));
            Assert.That(SidecarReadinessViewModel.ShortModelName("Qwen/Qwen2.5-3B-Instruct-GGUF"), Is.EqualTo("Qwen2.5-3B-Instruct"));
            Assert.That(SidecarReadinessViewModel.ShortModelName("Qwen2.5-3B-Instruct-GGUF"), Is.EqualTo("Qwen2.5-3B-Instruct"));
            Assert.That(SidecarReadinessViewModel.ShortModelName("Qwen2.5-3B-Instruct"), Is.EqualTo("Qwen2.5-3B-Instruct"));
        });

        // Double dispose must remain safe.
        await vm.DisposeAsync();
        await vm.DisposeAsync();
    }

    [Test]
    public async Task SidecarReadinessMarksOfflineWhenReadinessReportsErrorOrThrows()
    {
        var client = new FakeHoroscopeClient
        {
            WarmupHandler = _ => Task.FromResult(new HoroscopeWarmupResponse { Status = "loading" }),
            ReadinessHandler = _ => Task.FromResult(new HoroscopeReadinessResponse
            {
                Ready = false,
                Loading = false,
                Error = "Weights download failed",
            }),
        };

        await using var vm = new SidecarReadinessViewModel(client, TimeSpan.FromMinutes(5), new FixedTimeProvider());
        await vm.RetryAsync();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Status, Is.EqualTo(SidecarStatus.Offline));
            Assert.That(vm.Subtext, Is.EqualTo("Weights download failed"));
        });

        client.ReadinessHandler = _ => throw new HttpRequestException("Connection refused");
        await vm.RetryAsync();

        Assert.Multiple(() =>
        {
            Assert.That(vm.Status, Is.EqualTo(SidecarStatus.Offline));
            Assert.That(vm.Subtext, Does.Contain("offline"));
        });
    }

    [Test]
    public async Task ObservatoryPreviewDailySeedTracksSignAndCategoryChanges()
    {
        var timeProvider = new FixedTimeProvider(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
        await using var vm = new HoroscopeObservatoryViewModel(
            new FakeHoroscopeClient(),
            new FakeObservatoryInterop(),
            timeProvider);

        var seedNotifications = 0;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(HoroscopeObservatoryViewModel.PreviewDailySeed))
            {
                seedNotifications++;
            }
        };

        var initialSeed = vm.PreviewDailySeed;
        Assert.That(initialSeed, Is.EqualTo(DailySeedCalculator.ComputeSeed(vm.Today, vm.Zodiac.SelectedSign.Id, vm.Tuning.SelectedCategory.Id)));

        vm.Zodiac.SelectSign(ZodiacCatalog.FindById("scorpio")!);
        var afterSignSeed = vm.PreviewDailySeed;

        vm.Tuning.SelectCategory(HoroscopeCatalog.GetById("career"));
        var afterCategorySeed = vm.PreviewDailySeed;

        Assert.Multiple(() =>
        {
            Assert.That(afterSignSeed, Is.EqualTo(DailySeedCalculator.ComputeSeed(vm.Today, "scorpio", "general")));
            Assert.That(afterCategorySeed, Is.EqualTo(DailySeedCalculator.ComputeSeed(vm.Today, "scorpio", "career")));
            Assert.That(afterSignSeed, Is.Not.EqualTo(initialSeed));
            Assert.That(afterCategorySeed, Is.Not.EqualTo(afterSignSeed));
            Assert.That(seedNotifications, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task ObservatoryGeneratePrimaryAndFreshRespectDailySeedMode()
    {
        var fixedNow = new DateTimeOffset(2026, 9, 10, 15, 30, 0, TimeSpan.Zero);
        var client = new FakeHoroscopeClient
        {
            GenerateHandler = request => Task.FromResult(new HoroscopeGenerateResponse
            {
                Horoscope = $"Guidance for {request.Sign} ({request.Category}).",
                Category = request.Category,
                Sign = request.Sign,
                Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
                Device = "cpu",
                Seed = request.Seed ?? 7777,
                LatencyMs = 420.0,
            }),
        };

        await using var vm = new HoroscopeObservatoryViewModel(
            client,
            new FakeObservatoryInterop(),
            new FixedTimeProvider(fixedNow));

        vm.Zodiac.SelectSign(ZodiacCatalog.FindById("virgo")!);
        vm.Tuning.SelectCategory(HoroscopeCatalog.GetById("career"));
        vm.Tuning.SetTemperature(1.1);
        vm.Tuning.SetMaxNewTokens(120);

        // Daily mode -> sends deterministic seed.
        await vm.GeneratePrimaryAsync();

        var expectedDailySeed = DailySeedCalculator.ComputeSeed(new DateOnly(2026, 9, 10), "virgo", "career");
        Assert.Multiple(() =>
        {
            Assert.That(client.GenerateRequests, Has.Count.EqualTo(1));
            Assert.That(client.GenerateRequests[0].Seed, Is.EqualTo(expectedDailySeed));
            Assert.That(client.GenerateRequests[0].Temperature, Is.EqualTo(1.1));
            Assert.That(client.GenerateRequests[0].MaxNewTokens, Is.EqualTo(120));
            Assert.That(vm.Journal.Count, Is.EqualTo(1));
            Assert.That(vm.Journal.CurrentReading!.IsDailySeeded, Is.True);
            Assert.That(vm.Journal.CurrentReading.GeneratedAt, Is.EqualTo(fixedNow));
            Assert.That(vm.Readiness.IsReady, Is.True);
            Assert.That(vm.IsGenerating, Is.False);
        });

        // GenerateFreshAsync forces null seed even while IsDailyMode is true.
        await vm.GenerateFreshAsync();

        Assert.Multiple(() =>
        {
            Assert.That(client.GenerateRequests, Has.Count.EqualTo(2));
            Assert.That(client.GenerateRequests[1].Seed, Is.Null);
            Assert.That(vm.Journal.Count, Is.EqualTo(2));
            Assert.That(vm.Journal.CurrentReading!.IsDailySeeded, Is.False);
        });

        // Switching to Fresh mode causes GeneratePrimaryAsync to send null seed too.
        vm.Tuning.SetReadingMode(false);
        await vm.GeneratePrimaryAsync();

        Assert.Multiple(() =>
        {
            Assert.That(client.GenerateRequests, Has.Count.EqualTo(3));
            Assert.That(client.GenerateRequests[2].Seed, Is.Null);
            Assert.That(vm.Journal.CurrentReading!.IsDailySeeded, Is.False);
        });
    }

    [Test]
    public async Task ObservatoryHandlesServiceAndNetworkErrorsAndDismissError()
    {
        var client = new FakeHoroscopeClient
        {
            GenerateHandler = _ => throw new HoroscopeServiceException("Model warming up.", HttpStatusCode.ServiceUnavailable),
        };

        await using var vm = new HoroscopeObservatoryViewModel(
            client,
            new FakeObservatoryInterop(),
            new FixedTimeProvider());

        await vm.GeneratePrimaryAsync();

        Assert.Multiple(() =>
        {
            Assert.That(vm.ErrorMessage, Is.EqualTo("Model warming up."));
            Assert.That(vm.IsGenerating, Is.False);
        });

        vm.DismissError();
        Assert.That(vm.ErrorMessage, Is.Null);

        client.GenerateHandler = _ => throw new HttpRequestException("Sidecar down");
        await vm.GeneratePrimaryAsync();

        Assert.Multiple(() =>
        {
            Assert.That(vm.ErrorMessage, Does.Contain("Could not reach the horoscope sidecar"));
            Assert.That(vm.Readiness.Status, Is.EqualTo(SidecarStatus.Offline));
        });

        // Changing sign clears the active error banner.
        vm.Zodiac.SelectSign(ZodiacCatalog.FindById("aries")!);
        Assert.That(vm.ErrorMessage, Is.Null);
    }

    [Test]
    public async Task ObservatorySelectJournalEntrySyncsSelectionAndScrollsToReadingCard()
    {
        var interop = new FakeObservatoryInterop();
        await using var vm = new HoroscopeObservatoryViewModel(
            new FakeHoroscopeClient(),
            interop,
            new FixedTimeProvider());

        var ariesLove = CreateReadingEntry("Aries love guidance.", 11, signId: "aries", categoryId: "love");
        var taurusWellness = CreateReadingEntry("Taurus wellness guidance.", 22, signId: "taurus", categoryId: "wellness");
        vm.Journal.RecordReading(ariesLove);
        vm.Journal.RecordReading(taurusWellness);

        await vm.SelectJournalEntryAsync(ariesLove);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Journal.CurrentReading, Is.SameAs(ariesLove));
            Assert.That(vm.Zodiac.SelectedSign.Id, Is.EqualTo("aries"));
            Assert.That(vm.Tuning.SelectedCategory.Id, Is.EqualTo("love"));
            Assert.That(interop.ScrolledElementIds, Is.EqualTo(new[] { "reading-card" }));
        });
    }

    [Test]
    public async Task ObservatoryCopyCurrentReadingInvokesInteropAndUpdatesFeedback()
    {
        var interop = new FakeObservatoryInterop { CopyResult = true };
        await using var vm = new HoroscopeObservatoryViewModel(
            new FakeHoroscopeClient(),
            interop,
            new FixedTimeProvider());

        var entry = CreateReadingEntry("Steady effort rewards patience.", 99, signId: "capricorn", categoryId: "career");
        vm.Journal.RecordReading(entry);

        await vm.CopyCurrentReadingAsync();

        Assert.Multiple(() =>
        {
            Assert.That(interop.CopiedTexts, Has.Count.EqualTo(1));
            Assert.That(interop.CopiedTexts[0], Does.Contain("Capricorn").And.Contain("Career").And.Contain("Steady effort rewards patience."));
            Assert.That(vm.CopiedRecently, Is.True);
            Assert.That(vm.CopyFeedbackMessage, Is.EqualTo("Copied to clipboard"));
        });

        interop.CopyResult = false;
        await vm.CopyCurrentReadingAsync();

        Assert.Multiple(() =>
        {
            Assert.That(vm.CopiedRecently, Is.False);
            Assert.That(vm.CopyFeedbackMessage, Does.Contain("denied"));
        });
    }

    [Test]
    public void ObservatoryStaticFormattingHelpersSplitParagraphsAndFormatLatency()
    {
        var paragraphs = HoroscopeObservatoryViewModel.SplitParagraphs("First paragraph.\n\n  Second paragraph.  \r\n\r\nThird paragraph.\r\n");

        Assert.Multiple(() =>
        {
            Assert.That(paragraphs, Is.EqualTo(new[] { "First paragraph.", "Second paragraph.", "Third paragraph." }));
            Assert.That(HoroscopeObservatoryViewModel.SplitParagraphs("   "), Is.Empty);
            Assert.That(HoroscopeObservatoryViewModel.FormatLatency(315.4), Is.EqualTo("315 ms"));
            Assert.That(HoroscopeObservatoryViewModel.FormatLatency(1850.0), Is.EqualTo("1.85 s (1850 ms)"));
        });
    }

    [Test]
    public async Task OracleQuestionTracksBoundsTruncationCanAskAndFocusMode()
    {
        await using var observatory = new HoroscopeObservatoryViewModel(
            new FakeHoroscopeClient(),
            new FakeObservatoryInterop(),
            new FixedTimeProvider());

        var vm = observatory.OracleQuestion;
        var changedProperties = new List<string?>();
        vm.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Question, Is.EqualTo(string.Empty));
            Assert.That(vm.RemainingCharacters, Is.EqualTo(OracleQuestionViewModel.MaxQuestionLength));
            Assert.That(vm.CanAsk, Is.False);
            Assert.That(vm.FocusMode, Is.EqualTo(OracleQuestionViewModel.AutoFocusMode));
            Assert.That(OracleQuestionViewModel.SuggestedPrompts, Has.Count.GreaterThanOrEqualTo(4));
        });

        vm.SetQuestion("  hi  ");
        Assert.That(vm.CanAsk, Is.False);

        var oversized = new string('x', OracleQuestionViewModel.MaxQuestionLength + 40);
        vm.SetQuestion(oversized);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Question.Length, Is.EqualTo(OracleQuestionViewModel.MaxQuestionLength));
            Assert.That(vm.RemainingCharacters, Is.EqualTo(0));
            Assert.That(vm.CanAsk, Is.True);
            Assert.That(changedProperties, Contains.Item(nameof(OracleQuestionViewModel.Question)));
            Assert.That(changedProperties, Contains.Item(nameof(OracleQuestionViewModel.RemainingCharacters)));
            Assert.That(changedProperties, Contains.Item(nameof(OracleQuestionViewModel.CanAsk)));
        });

        var prompt = OracleQuestionViewModel.SuggestedPrompts[0];
        vm.UseSuggestedPrompt(prompt);
        Assert.Multiple(() =>
        {
            Assert.That(vm.Question, Is.EqualTo(prompt));
            Assert.That(vm.RemainingCharacters, Is.EqualTo(OracleQuestionViewModel.MaxQuestionLength - prompt.Length));
            Assert.That(vm.CanAsk, Is.True);
        });

        vm.SetFocusMode("CAREER");
        Assert.That(vm.FocusMode, Is.EqualTo("career"));

        vm.SetFocusMode("invalid-focus");
        Assert.That(vm.FocusMode, Is.EqualTo("career"));

        vm.SetFocusMode("AUTO");
        Assert.That(vm.FocusMode, Is.EqualTo(OracleQuestionViewModel.AutoFocusMode));
    }

    [Test]
    public async Task OracleQuestionAskAsyncRecordsConsultationCapsHistoryAndMarksReadiness()
    {
        var fixedNow = new DateTimeOffset(2026, 9, 10, 18, 0, 0, TimeSpan.Zero);
        var sequence = 0;
        var client = new FakeHoroscopeClient
        {
            AskHandler = request => Task.FromResult(new OracleAskResponse
            {
                Question = request.Question,
                Answer = $"Oracle guidance #{++sequence}.",
                ResolvedCategory = request.Category == "auto" ? "career" : request.Category!,
                CategoryInferred = request.Category == "auto",
                Sign = request.Sign,
                Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
                Device = "cpu",
                Seed = 3000 + sequence,
                LatencyMs = 310.0,
            }),
        };

        await using var observatory = new HoroscopeObservatoryViewModel(
            client,
            new FakeObservatoryInterop(),
            new FixedTimeProvider(fixedNow));

        observatory.Zodiac.SelectSign(ZodiacCatalog.FindById("scorpio")!);
        observatory.Tuning.SetTemperature(1.05);
        observatory.Tuning.SetMaxNewTokens(140);

        var vm = observatory.OracleQuestion;
        for (var i = 1; i <= OracleQuestionViewModel.MaxHistoryEntries + 2; i++)
        {
            vm.SetQuestion($"  Should I pursue opportunity #{i}?  ");
            await vm.AskAsync();
        }

        Assert.Multiple(() =>
        {
            Assert.That(client.AskRequests, Has.Count.EqualTo(OracleQuestionViewModel.MaxHistoryEntries + 2));
            Assert.That(client.AskRequests[0].Question, Is.EqualTo("Should I pursue opportunity #1?"));
            Assert.That(client.AskRequests[0].Sign, Is.EqualTo("scorpio"));
            Assert.That(client.AskRequests[0].Category, Is.EqualTo(OracleQuestionViewModel.AutoFocusMode));
            Assert.That(client.AskRequests[0].Temperature, Is.EqualTo(1.05));
            Assert.That(client.AskRequests[0].MaxNewTokens, Is.EqualTo(140));

            Assert.That(vm.History, Has.Count.EqualTo(OracleQuestionViewModel.MaxHistoryEntries));
            Assert.That(vm.LatestConsultation, Is.Not.Null);
            Assert.That(vm.LatestConsultation, Is.SameAs(vm.History[0]));
            Assert.That(vm.LatestConsultation!.Question, Is.EqualTo($"Should I pursue opportunity #{OracleQuestionViewModel.MaxHistoryEntries + 2}?"));
            Assert.That(vm.LatestConsultation.ResolvedCategory.Id, Is.EqualTo("career"));
            Assert.That(vm.LatestConsultation.CategoryInferred, Is.True);
            Assert.That(vm.LatestConsultation.AskedAt, Is.EqualTo(fixedNow));
            Assert.That(vm.IsAsking, Is.False);
            Assert.That(observatory.Readiness.IsReady, Is.True);
        });
    }

    [Test]
    public async Task OracleQuestionHandlesValidationServiceAndNetworkErrorsAndDismiss()
    {
        var client = new FakeHoroscopeClient
        {
            AskHandler = _ => throw new HoroscopeServiceException("Model warming up.", HttpStatusCode.ServiceUnavailable),
        };

        await using var observatory = new HoroscopeObservatoryViewModel(
            client,
            new FakeObservatoryInterop(),
            new FixedTimeProvider());

        var vm = observatory.OracleQuestion;
        vm.SetQuestion("hi");
        await vm.AskAsync();

        Assert.Multiple(() =>
        {
            Assert.That(client.AskRequests, Is.Empty);
            Assert.That(vm.ErrorMessage, Does.Contain("at least 3"));
        });

        vm.SetQuestion("What awaits my career this week?");
        Assert.That(vm.ErrorMessage, Is.Null);

        await vm.AskAsync();
        Assert.Multiple(() =>
        {
            Assert.That(vm.ErrorMessage, Is.EqualTo("Model warming up."));
            Assert.That(vm.IsAsking, Is.False);
        });

        vm.DismissError();
        Assert.That(vm.ErrorMessage, Is.Null);

        client.AskHandler = _ => throw new HttpRequestException("Sidecar down");
        await vm.AskAsync();

        Assert.Multiple(() =>
        {
            Assert.That(vm.ErrorMessage, Does.Contain("Could not reach the horoscope sidecar"));
            Assert.That(observatory.Readiness.Status, Is.EqualTo(SidecarStatus.Offline));
        });
    }

    [Test]
    public async Task OracleQuestionSelectConsultationClearHistoryAndCopyLatestAnswer()
    {
        var interop = new FakeObservatoryInterop { CopyResult = true };
        var client = new FakeHoroscopeClient
        {
            AskHandler = request => Task.FromResult(new OracleAskResponse
            {
                Question = request.Question,
                Answer = $"Answer for: {request.Question}",
                ResolvedCategory = "love",
                CategoryInferred = true,
                Sign = request.Sign,
                Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
                Device = "cpu",
                Seed = 8080,
                LatencyMs = 225.0,
            }),
        };

        await using var observatory = new HoroscopeObservatoryViewModel(
            client,
            interop,
            new FixedTimeProvider());

        var vm = observatory.OracleQuestion;
        vm.SetQuestion("Will love bloom this spring?");
        await vm.AskAsync();
        var first = vm.LatestConsultation!;

        vm.SetQuestion("How can I deepen trust right now?");
        await vm.AskAsync();
        var second = vm.LatestConsultation!;

        Assert.Multiple(() =>
        {
            Assert.That(vm.IsActive(second), Is.True);
            Assert.That(vm.IsActive(first), Is.False);
        });

        vm.SelectConsultation(first);
        Assert.Multiple(() =>
        {
            Assert.That(vm.LatestConsultation, Is.SameAs(first));
            Assert.That(vm.IsActive(first), Is.True);
            Assert.That(vm.IsActive(second), Is.False);
        });

        await vm.CopyLatestAnswerAsync();
        Assert.Multiple(() =>
        {
            Assert.That(interop.CopiedTexts, Has.Count.EqualTo(1));
            Assert.That(interop.CopiedTexts[0], Does.Contain("Will love bloom this spring?").And.Contain("Auto-routed"));
            Assert.That(vm.CopiedRecently, Is.True);
            Assert.That(vm.CopyFeedbackMessage, Is.EqualTo("Copied to clipboard"));
        });

        interop.CopyResult = false;
        await vm.CopyLatestAnswerAsync();
        Assert.Multiple(() =>
        {
            Assert.That(vm.CopiedRecently, Is.False);
            Assert.That(vm.CopyFeedbackMessage, Does.Contain("denied"));
        });

        vm.ClearHistory();
        Assert.That(vm.History, Is.Empty);
    }

    private static HoroscopeReadingEntry CreateReadingEntry(
        string text,
        int seed,
        string signId = "leo",
        string categoryId = "general") =>
        new(
            Sign: ZodiacCatalog.FindById(signId)!,
            Category: HoroscopeCatalog.GetById(categoryId),
            ReadingDate: new DateOnly(2026, 6, 15),
            IsDailySeeded: true,
            GeneratedAt: new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero),
            Response: new HoroscopeGenerateResponse
            {
                Horoscope = text,
                Category = categoryId,
                Sign = signId,
                Model = "Qwen/Qwen2.5-3B-Instruct-GGUF",
                Device = "cpu",
                Seed = seed,
                LatencyMs = 250.0,
            });

    private sealed class FixedTimeProvider(DateTimeOffset? utcNow = null) : TimeProvider
    {
        private readonly DateTimeOffset _utcNow = utcNow ?? new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class FakeHoroscopeClient : IHoroscopeClient
    {
        public List<HoroscopeGenerateRequest> GenerateRequests { get; } = [];
        public List<OracleAskRequest> AskRequests { get; } = [];

        public Func<CancellationToken, Task<HoroscopeReadinessResponse>> ReadinessHandler { get; set; } =
            _ => Task.FromResult(new HoroscopeReadinessResponse { Ready = false, Loading = true });

        public Func<CancellationToken, Task<HoroscopeWarmupResponse>> WarmupHandler { get; set; } =
            _ => Task.FromResult(new HoroscopeWarmupResponse { Status = "loading" });

        public Func<HoroscopeGenerateRequest, Task<HoroscopeGenerateResponse>> GenerateHandler { get; set; } =
            request => Task.FromResult(new HoroscopeGenerateResponse
            {
                Horoscope = "Clear skies encourage bold steps.",
                Category = request.Category,
                Sign = request.Sign,
                Seed = request.Seed ?? 101,
                LatencyMs = 200.0,
            });

        public Func<OracleAskRequest, Task<OracleAskResponse>> AskHandler { get; set; } =
            request => Task.FromResult(new OracleAskResponse
            {
                Question = request.Question,
                Answer = "Trust steady instinct when crossroads appear.",
                ResolvedCategory = request.Category is null or "auto" ? "general" : request.Category,
                CategoryInferred = request.Category is null or "auto",
                Sign = request.Sign,
                Seed = request.Seed ?? 202,
                LatencyMs = 210.0,
            });

        public Task<HoroscopeReadinessResponse> GetReadinessAsync(CancellationToken cancellationToken = default) =>
            ReadinessHandler(cancellationToken);

        public Task<HoroscopeWarmupResponse> WarmupAsync(CancellationToken cancellationToken = default) =>
            WarmupHandler(cancellationToken);

        public Task<HoroscopeGenerateResponse> GenerateAsync(
            HoroscopeGenerateRequest request,
            CancellationToken cancellationToken = default)
        {
            GenerateRequests.Add(request);
            return GenerateHandler(request);
        }

        public Task<OracleAskResponse> AskOracleAsync(
            OracleAskRequest request,
            CancellationToken cancellationToken = default)
        {
            AskRequests.Add(request);
            return AskHandler(request);
        }
    }

    private sealed class FakeObservatoryInterop : IObservatoryInterop
    {
        public bool CopyResult { get; set; } = true;

        public List<string> CopiedTexts { get; } = [];

        public List<string> ScrolledElementIds { get; } = [];

        public Task<bool> CopyToClipboardAsync(string text, CancellationToken cancellationToken = default)
        {
            CopiedTexts.Add(text);
            return Task.FromResult(CopyResult);
        }

        public Task ScrollToElementAsync(string elementId, CancellationToken cancellationToken = default)
        {
            ScrolledElementIds.Add(elementId);
            return Task.CompletedTask;
        }
    }
}
