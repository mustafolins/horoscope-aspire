using System.Globalization;
using horoscope_aspire.Web.Models;
using horoscope_aspire.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace horoscope_aspire.Web.Components.Pages;

public partial class Home : IAsyncDisposable
{
    private const double MinTemperature = 0.4;
    private const double MaxTemperature = 1.3;
    private const double DefaultTemperature = 0.9;
    private const int MinMaxTokens = 80;
    private const int MaxMaxTokens = 240;
    private const int DefaultMaxTokens = 160;
    private const int MaxJournalEntries = 25;

    private static readonly (int Number, string Name)[] Months =
    [
        (1, "January"),
        (2, "February"),
        (3, "March"),
        (4, "April"),
        (5, "May"),
        (6, "June"),
        (7, "July"),
        (8, "August"),
        (9, "September"),
        (10, "October"),
        (11, "November"),
        (12, "December"),
    ];

    [Inject]
    private IHoroscopeClient HoroscopeClient { get; set; } = default!;

    [Inject]
    private IJSRuntime JsRuntime { get; set; } = default!;

    private readonly CancellationTokenSource _disposeCts = new();
    private readonly List<HoroscopeReadingEntry> _readingJournal = [];

    private CancellationTokenSource? _copyFeedbackCts;
    private IJSObjectReference? _jsModule;
    private bool _isDisposed;
    private bool _warmupRequested;
    private bool _isPollingReadiness;

    private DateOnly Today { get; } = DateOnly.FromDateTime(DateTime.Today);

    private SidecarStatus _sidecarStatus = SidecarStatus.Warming;
    private HoroscopeReadinessResponse? _readiness;
    private string? _sidecarDetail;

    private ZodiacSign _selectedSign = ZodiacCatalog.All[0];
    private HoroscopeCategory _selectedCategory = HoroscopeCatalog.Categories[0];

    private int _birthMonth;
    private int _birthDay;
    private string? _birthdayMatchMessage;

    private bool _isDailyMode = true;
    private bool _isTuningExpanded;
    private double _temperature = DefaultTemperature;
    private int _maxNewTokens = DefaultMaxTokens;

    private bool _isGenerating;
    private string? _errorMessage;
    private HoroscopeReadingEntry? _currentReading;

    private bool _copiedRecently;
    private string? _copyFeedbackMessage;

    private bool IsReady => _sidecarStatus == SidecarStatus.Ready;
    private int MaxDaysInBirthMonth => DateTime.DaysInMonth(2024, _birthMonth);

    private int PreviewDailySeed =>
        DailySeedCalculator.ComputeSeed(Today, _selectedSign.Id, _selectedCategory.Id);

    private string SidecarStatusClass => _sidecarStatus switch
    {
        SidecarStatus.Ready => "status-ready",
        SidecarStatus.Warming => "status-warming",
        _ => "status-offline",
    };

    private string SidecarStatusLabel => _sidecarStatus switch
    {
        SidecarStatus.Ready => "Ready",
        SidecarStatus.Warming => "Warming",
        _ => "Offline",
    };

    private string SidecarSubtext => _sidecarStatus switch
    {
        SidecarStatus.Ready => _readiness is not null
            ? $"{ShortModelName(_readiness.Model)} · {_readiness.Device}"
            : "Model loaded",
        SidecarStatus.Warming => _sidecarDetail ?? "Loading gpt2-horoscopes weights…",
        _ => _sidecarDetail ?? "Waiting for Python sidecar…",
    };

    protected override void OnInitialized()
    {
        _birthMonth = Today.Month;
        _birthDay = Today.Day;
        _selectedSign = ZodiacCatalog.FromBirthDate(Today);
        _selectedCategory = HoroscopeCatalog.Categories[0];
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || _isDisposed)
        {
            return;
        }

        await EnsureJsModuleAsync();
        _ = RunWarmupAndPollReadinessAsync(_disposeCts.Token);
    }

    private async Task EnsureJsModuleAsync()
    {
        if (_jsModule is not null || _isDisposed)
        {
            return;
        }

        try
        {
            _jsModule = await JsRuntime.InvokeAsync<IJSObjectReference>(
                "import",
                _disposeCts.Token,
                "./Components/Pages/Home.razor.js");
        }
        catch (OperationCanceledException)
        {
            // Component disposed while importing JS module.
        }
        catch (JSDisconnectedException)
        {
            // Circuit disconnected.
        }
        catch (JSException)
        {
            // Fallback gracefully if JS module fails to load.
        }
    }

    private async Task RunWarmupAndPollReadinessAsync(CancellationToken cancellationToken)
    {
        if (_isPollingReadiness)
        {
            return;
        }

        _isPollingReadiness = true;
        try
        {
            await TryTriggerWarmupAsync(cancellationToken);
            await PollReadinessOnceAsync(cancellationToken);

            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2.5));
            while (!IsReady && !cancellationToken.IsCancellationRequested && await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (!_warmupRequested)
                {
                    await TryTriggerWarmupAsync(cancellationToken);
                }

                await PollReadinessOnceAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected during disposal.
        }
        catch (Exception ex)
        {
            _sidecarStatus = SidecarStatus.Offline;
            _sidecarDetail = ex.Message;
            await SafeStateHasChangedAsync();
        }
        finally
        {
            _isPollingReadiness = false;
        }
    }

    private async Task TryTriggerWarmupAsync(CancellationToken cancellationToken)
    {
        try
        {
            var warmup = await HoroscopeClient.WarmupAsync(cancellationToken);
            _warmupRequested = true;

            if (string.Equals(warmup.Status, "ready", StringComparison.OrdinalIgnoreCase))
            {
                _sidecarStatus = SidecarStatus.Ready;
                _sidecarDetail = null;
            }
            else if (_sidecarStatus != SidecarStatus.Ready)
            {
                _sidecarStatus = SidecarStatus.Warming;
                _sidecarDetail = "Warming gpt2-horoscopes model…";
            }

            await SafeStateHasChangedAsync();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            _warmupRequested = false;
            _sidecarStatus = SidecarStatus.Offline;
            _sidecarDetail = "Sidecar unreachable — retrying…";
            await SafeStateHasChangedAsync();
        }
    }

    private async Task PollReadinessOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            var status = await HoroscopeClient.GetReadinessAsync(cancellationToken);
            _readiness = status;

            if (status.Ready)
            {
                _sidecarStatus = SidecarStatus.Ready;
                _sidecarDetail = null;
            }
            else if (!string.IsNullOrWhiteSpace(status.Error))
            {
                _sidecarStatus = SidecarStatus.Offline;
                _sidecarDetail = status.Error;
            }
            else if (status.Loading)
            {
                _sidecarStatus = SidecarStatus.Warming;
                _sidecarDetail = "Loading gpt2-horoscopes weights…";
            }
            else
            {
                _sidecarStatus = SidecarStatus.Warming;
                _sidecarDetail = "Initializing horoscope model…";
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            _sidecarStatus = SidecarStatus.Offline;
            _sidecarDetail = "Sidecar offline — retrying…";
        }

        await SafeStateHasChangedAsync();
    }

    private async Task RetryReadinessAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        _sidecarStatus = SidecarStatus.Warming;
        _sidecarDetail = "Reconnecting to sidecar…";
        StateHasChanged();

        if (!_isPollingReadiness)
        {
            _ = RunWarmupAndPollReadinessAsync(_disposeCts.Token);
            return;
        }

        try
        {
            await TryTriggerWarmupAsync(_disposeCts.Token);
            await PollReadinessOnceAsync(_disposeCts.Token);
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation on disposal.
        }
    }

    private void SelectSign(ZodiacSign sign)
    {
        _selectedSign = sign;
        _birthdayMatchMessage = null;
        _errorMessage = null;
    }

    private void OnBirthMonthChanged(ChangeEventArgs args)
    {
        if (!int.TryParse(args.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var month))
        {
            return;
        }

        _birthMonth = Math.Clamp(month, 1, 12);
        _birthDay = Math.Clamp(_birthDay, 1, MaxDaysInBirthMonth);
        ApplyBirthdayLookup();
    }

    private void OnBirthDayChanged(ChangeEventArgs args)
    {
        if (!int.TryParse(args.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var day))
        {
            return;
        }

        _birthDay = Math.Clamp(day, 1, MaxDaysInBirthMonth);
        ApplyBirthdayLookup();
    }

    private void ApplyBirthdayLookup()
    {
        var matched = ZodiacCatalog.FromBirthDate(_birthMonth, _birthDay);
        _selectedSign = matched;
        var monthLabel = CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(_birthMonth);
        _birthdayMatchMessage = $"{monthLabel} {_birthDay} aligns with {matched.Name} ({matched.Symbol})";
        _errorMessage = null;
    }

    private void SelectCategory(HoroscopeCategory category)
    {
        _selectedCategory = category;
        _errorMessage = null;
    }

    private void SetReadingMode(bool isDailyMode)
    {
        _isDailyMode = isDailyMode;
    }

    private void ToggleTuningPanel()
    {
        _isTuningExpanded = !_isTuningExpanded;
    }

    private void OnTemperatureInput(ChangeEventArgs args)
    {
        if (double.TryParse(args.Value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            _temperature = Math.Round(Math.Clamp(value, MinTemperature, MaxTemperature), 2);
        }
    }

    private void OnMaxTokensInput(ChangeEventArgs args)
    {
        if (int.TryParse(args.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            _maxNewTokens = Math.Clamp(value, MinMaxTokens, MaxMaxTokens);
        }
    }

    private void ResetTuningDefaults()
    {
        _temperature = DefaultTemperature;
        _maxNewTokens = DefaultMaxTokens;
    }

    private Task GeneratePrimaryAsync() => GenerateReadingAsync(forceFresh: false);

    private Task GenerateFreshAsync() => GenerateReadingAsync(forceFresh: true);

    private async Task GenerateReadingAsync(bool forceFresh)
    {
        if (_isGenerating || _isDisposed)
        {
            return;
        }

        _isGenerating = true;
        _errorMessage = null;
        _copiedRecently = false;
        _copyFeedbackMessage = null;

        var sign = _selectedSign;
        var category = _selectedCategory;
        var useDailySeed = !forceFresh && _isDailyMode;
        int? seed = useDailySeed
            ? DailySeedCalculator.ComputeSeed(Today, sign.Id, category.Id)
            : null;

        var request = new HoroscopeGenerateRequest
        {
            Category = category.Id,
            Sign = sign.Id,
            Temperature = _temperature,
            MaxNewTokens = _maxNewTokens,
            Seed = seed,
        };

        StateHasChanged();

        try
        {
            var response = await HoroscopeClient.GenerateAsync(request, _disposeCts.Token);

            var entry = new HoroscopeReadingEntry(
                Sign: sign,
                Category: category,
                ReadingDate: Today,
                IsDailySeeded: useDailySeed,
                GeneratedAt: DateTimeOffset.Now,
                Response: response);

            _currentReading = entry;
            _readingJournal.Insert(0, entry);
            if (_readingJournal.Count > MaxJournalEntries)
            {
                _readingJournal.RemoveAt(_readingJournal.Count - 1);
            }

            if (!IsReady)
            {
                _sidecarStatus = SidecarStatus.Ready;
                _readiness = new HoroscopeReadinessResponse
                {
                    Ready = true,
                    Loading = false,
                    Model = response.Model,
                    Device = response.Device,
                };
                _sidecarDetail = null;
            }
        }
        catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
        {
            // Component is disposing.
        }
        catch (OperationCanceledException)
        {
            _errorMessage = "The horoscope request timed out while waiting for the model. Please try again in a moment.";
        }
        catch (HoroscopeServiceException ex)
        {
            _errorMessage = ex.Message;
        }
        catch (HttpRequestException)
        {
            _sidecarStatus = SidecarStatus.Offline;
            _sidecarDetail = "Sidecar connection interrupted.";
            _errorMessage = "Could not reach the horoscope sidecar service. Verify the Python inference service is running and try again.";
        }
        catch (Exception ex)
        {
            _errorMessage = $"Unable to generate a horoscope reading: {ex.Message}";
        }
        finally
        {
            _isGenerating = false;
            await SafeStateHasChangedAsync();
        }
    }

    private async Task SelectJournalEntryAsync(HoroscopeReadingEntry entry)
    {
        _currentReading = entry;
        _selectedSign = entry.Sign;
        _selectedCategory = entry.Category;
        _errorMessage = null;
        _copiedRecently = false;
        _copyFeedbackMessage = null;

        await EnsureJsModuleAsync();
        if (_jsModule is not null)
        {
            try
            {
                await _jsModule.InvokeVoidAsync("scrollToElement", _disposeCts.Token, "reading-card");
            }
            catch (Exception)
            {
                // Ignore non-critical scroll errors.
            }
        }
    }

    private void ClearJournal()
    {
        _readingJournal.Clear();
    }

    private void DismissError()
    {
        _errorMessage = null;
    }

    private async Task CopyCurrentReadingAsync()
    {
        if (_currentReading is null || _isDisposed)
        {
            return;
        }

        await EnsureJsModuleAsync();
        if (_jsModule is null)
        {
            _copyFeedbackMessage = "Clipboard helper unavailable.";
            return;
        }

        var formatted = FormatReadingForClipboard(_currentReading);
        var copied = false;

        try
        {
            copied = await _jsModule.InvokeAsync<bool>("copyToClipboard", _disposeCts.Token, formatted);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (JSDisconnectedException)
        {
            return;
        }
        catch (JSException)
        {
            copied = false;
        }

        _copiedRecently = copied;
        _copyFeedbackMessage = copied ? "Copied to clipboard" : "Clipboard access denied by browser.";
        StateHasChanged();

        if (!copied)
        {
            return;
        }

        _copyFeedbackCts?.Cancel();
        _copyFeedbackCts?.Dispose();
        _copyFeedbackCts = CancellationTokenSource.CreateLinkedTokenSource(_disposeCts.Token);
        var token = _copyFeedbackCts.Token;

        _ = ResetCopyStateAfterDelayAsync(token);
    }

    private async Task ResetCopyStateAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2.2), cancellationToken);
            _copiedRecently = false;
            _copyFeedbackMessage = null;
            await SafeStateHasChangedAsync();
        }
        catch (OperationCanceledException)
        {
            // Superseded or disposed.
        }
    }

    private static string FormatReadingForClipboard(HoroscopeReadingEntry entry)
    {
        var mode = entry.IsDailySeeded ? "Daily Reading" : "Fresh Summoning";
        return $"{entry.Sign.Symbol} {entry.Sign.Name} — {entry.Category.Label} ({mode}, {entry.ReadingDate:MMMM d, yyyy})\n\n{entry.Response.Horoscope.Trim()}";
    }

    private static string[] SplitParagraphs(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        return text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static string BuildSnippet(string text, int maxLength = 128)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var normalized = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= maxLength
            ? normalized
            : $"{normalized[..(maxLength - 1)].TrimEnd()}…";
    }

    private static string FormatLatency(double latencyMs) =>
        latencyMs >= 1000
            ? $"{latencyMs / 1000.0:F2} s ({latencyMs:F0} ms)"
            : $"{latencyMs:F0} ms";

    private static string ShortModelName(string model)
    {
        var slashIndex = model.LastIndexOf('/');
        return slashIndex >= 0 && slashIndex < model.Length - 1
            ? model[(slashIndex + 1)..]
            : model;
    }

    private async Task SafeStateHasChangedAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        try
        {
            await InvokeAsync(StateHasChanged);
        }
        catch (ObjectDisposedException)
        {
            // Component already disposed.
        }
        catch (InvalidOperationException)
        {
            // Renderer detached.
        }
        catch (TaskCanceledException)
        {
            // Circuit closed.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        try
        {
            await _disposeCts.CancelAsync();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }

        _copyFeedbackCts?.Cancel();
        _copyFeedbackCts?.Dispose();
        _disposeCts.Dispose();

        if (_jsModule is not null)
        {
            try
            {
                await _jsModule.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // Circuit already closed.
            }
            catch (TaskCanceledException)
            {
                // Circuit closing.
            }
            catch (ObjectDisposedException)
            {
                // Runtime disposed.
            }
            finally
            {
                _jsModule = null;
            }
        }
    }

    private enum SidecarStatus
    {
        Warming,
        Ready,
        Offline,
    }
}
