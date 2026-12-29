using System.ComponentModel;
using horoscope_aspire.Web.Models;
using horoscope_aspire.Web.Services;

namespace horoscope_aspire.Web.ViewModels;

public sealed class HoroscopeObservatoryViewModel : ViewModelBase, IAsyncDisposable
{
    private static readonly TimeSpan CopyFeedbackDuration = TimeSpan.FromSeconds(2.2);

    private readonly IHoroscopeClient _horoscopeClient;
    private readonly IObservatoryInterop _interop;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _disposeCts = new();

    private CancellationTokenSource? _copyFeedbackCts;
    private bool _isGenerating;
    private string? _errorMessage;
    private bool _copiedRecently;
    private string? _copyFeedbackMessage;
    private bool _isDisposed;

    public HoroscopeObservatoryViewModel(
        IHoroscopeClient horoscopeClient,
        IObservatoryInterop interop,
        TimeProvider? timeProvider = null)
    {
        _horoscopeClient = horoscopeClient ?? throw new ArgumentNullException(nameof(horoscopeClient));
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _timeProvider = timeProvider ?? TimeProvider.System;

        Today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().Date);
        Readiness = new SidecarReadinessViewModel(_horoscopeClient, timeProvider: _timeProvider);
        Zodiac = new ZodiacSelectionViewModel(Today);
        Tuning = new OracleTuningViewModel();
        Journal = new ReadingJournalViewModel();
        OracleQuestion = new OracleQuestionViewModel(_horoscopeClient, _interop, Readiness, Zodiac, Tuning, _timeProvider);

        Zodiac.PropertyChanged += OnZodiacPropertyChanged;
        Tuning.PropertyChanged += OnTuningPropertyChanged;
    }

    public SidecarReadinessViewModel Readiness { get; }

    public ZodiacSelectionViewModel Zodiac { get; }

    public OracleTuningViewModel Tuning { get; }

    public ReadingJournalViewModel Journal { get; }

    public OracleQuestionViewModel OracleQuestion { get; }

    public DateOnly Today { get; }

    public int PreviewDailySeed =>
        DailySeedCalculator.ComputeSeed(Today, Zodiac.SelectedSign.Id, Tuning.SelectedCategory.Id);

    public bool IsGenerating => _isGenerating;

    public string? ErrorMessage => _errorMessage;

    public bool CopiedRecently => _copiedRecently;

    public string? CopyFeedbackMessage => _copyFeedbackMessage;

    public void Initialize()
    {
        if (_isDisposed)
        {
            return;
        }

        Readiness.StartMonitoring();
    }

    public Task GeneratePrimaryAsync() => GenerateReadingAsync(forceFresh: false);

    public Task GenerateFreshAsync() => GenerateReadingAsync(forceFresh: true);

    public async Task SelectJournalEntryAsync(HoroscopeReadingEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (_isDisposed)
        {
            return;
        }

        Journal.SelectEntry(entry);
        Zodiac.SelectSign(entry.Sign);
        Tuning.SelectCategory(entry.Category);
        SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
        ResetCopyFeedback();

        await _interop.ScrollToElementAsync("reading-card", _disposeCts.Token);
    }

    public async Task CopyCurrentReadingAsync()
    {
        var current = Journal.CurrentReading;
        if (current is null || _isDisposed)
        {
            return;
        }

        var formatted = FormatReadingForClipboard(current);
        var copied = await _interop.CopyToClipboardAsync(formatted, _disposeCts.Token);

        if (_isDisposed)
        {
            return;
        }

        SetProperty(ref _copiedRecently, copied, nameof(CopiedRecently));
        SetProperty(
            ref _copyFeedbackMessage,
            copied ? "Copied to clipboard" : "Clipboard access denied by browser.",
            nameof(CopyFeedbackMessage));

        if (!copied)
        {
            return;
        }

        CancelCopyFeedbackTimer();
        _copyFeedbackCts = CancellationTokenSource.CreateLinkedTokenSource(_disposeCts.Token);
        var token = _copyFeedbackCts.Token;

        _ = ResetCopyStateAfterDelayAsync(token);
    }

    public void DismissError()
    {
        SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
    }

    public void ClearJournal()
    {
        Journal.Clear();
    }

    public static string[] SplitParagraphs(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        return text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static string FormatLatency(double latencyMs) =>
        latencyMs >= 1000
            ? $"{latencyMs / 1000.0:F2} s ({latencyMs:F0} ms)"
            : $"{latencyMs:F0} ms";

    public static string FormatReadingForClipboard(HoroscopeReadingEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var mode = entry.IsDailySeeded ? "Daily Reading" : "Fresh Summoning";
        return $"{entry.Sign.Symbol} {entry.Sign.Name} — {entry.Category.Label} ({mode}, {entry.ReadingDate:MMMM d, yyyy})\n\n{entry.Response.Horoscope.Trim()}";
    }

    private async Task GenerateReadingAsync(bool forceFresh)
    {
        if (_isGenerating || _isDisposed)
        {
            return;
        }

        SetProperty(ref _isGenerating, true, nameof(IsGenerating));
        SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
        ResetCopyFeedback();

        var sign = Zodiac.SelectedSign;
        var category = Tuning.SelectedCategory;
        var useDailySeed = !forceFresh && Tuning.IsDailyMode;
        int? seed = useDailySeed
            ? DailySeedCalculator.ComputeSeed(Today, sign.Id, category.Id)
            : null;

        var request = new HoroscopeGenerateRequest
        {
            Category = category.Id,
            Sign = sign.Id,
            Temperature = Tuning.Temperature,
            MaxNewTokens = Tuning.MaxNewTokens,
            Seed = seed,
        };

        try
        {
            var response = await _horoscopeClient.GenerateAsync(request, _disposeCts.Token);

            var entry = new HoroscopeReadingEntry(
                Sign: sign,
                Category: category,
                ReadingDate: Today,
                IsDailySeeded: useDailySeed,
                GeneratedAt: _timeProvider.GetLocalNow(),
                Response: response);

            Journal.RecordReading(entry);

            if (!Readiness.IsReady)
            {
                Readiness.MarkReadyFromGeneration(response.Model, response.Device);
            }
        }
        catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
        {
            // ViewModel is disposing.
        }
        catch (OperationCanceledException)
        {
            SetProperty(
                ref _errorMessage,
                "The horoscope request timed out while waiting for the model. Please try again in a moment.",
                nameof(ErrorMessage));
        }
        catch (HoroscopeServiceException ex)
        {
            SetProperty(ref _errorMessage, ex.Message, nameof(ErrorMessage));
        }
        catch (HttpRequestException)
        {
            Readiness.MarkOffline("Sidecar connection interrupted.");
            SetProperty(
                ref _errorMessage,
                "Could not reach the horoscope sidecar service. Verify the Python inference service is running and try again.",
                nameof(ErrorMessage));
        }
        catch (Exception ex)
        {
            SetProperty(ref _errorMessage, $"Unable to generate a horoscope reading: {ex.Message}", nameof(ErrorMessage));
        }
        finally
        {
            SetProperty(ref _isGenerating, false, nameof(IsGenerating));
        }
    }

    private async Task ResetCopyStateAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(CopyFeedbackDuration, _timeProvider, cancellationToken);
            if (_isDisposed)
            {
                return;
            }

            SetProperty(ref _copiedRecently, false, nameof(CopiedRecently));
            SetProperty(ref _copyFeedbackMessage, null, nameof(CopyFeedbackMessage));
        }
        catch (OperationCanceledException)
        {
            // Superseded or disposed.
        }
    }

    private void ResetCopyFeedback()
    {
        CancelCopyFeedbackTimer();
        SetProperty(ref _copiedRecently, false, nameof(CopiedRecently));
        SetProperty(ref _copyFeedbackMessage, null, nameof(CopyFeedbackMessage));
    }

    private void CancelCopyFeedbackTimer()
    {
        if (_copyFeedbackCts is null)
        {
            return;
        }

        try
        {
            _copyFeedbackCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }

        _copyFeedbackCts.Dispose();
        _copyFeedbackCts = null;
    }

    private void OnZodiacPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ZodiacSelectionViewModel.SelectedSign))
        {
            OnPropertyChanged(nameof(PreviewDailySeed));
            SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
        }
        else if (e.PropertyName == nameof(ZodiacSelectionViewModel.BirthdayMatchMessage) &&
                 !string.IsNullOrWhiteSpace(Zodiac.BirthdayMatchMessage))
        {
            SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
        }
    }

    private void OnTuningPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OracleTuningViewModel.SelectedCategory))
        {
            OnPropertyChanged(nameof(PreviewDailySeed));
            SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        Zodiac.PropertyChanged -= OnZodiacPropertyChanged;
        Tuning.PropertyChanged -= OnTuningPropertyChanged;

        try
        {
            await _disposeCts.CancelAsync();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }

        CancelCopyFeedbackTimer();
        _disposeCts.Dispose();

        await OracleQuestion.DisposeAsync();
        await Readiness.DisposeAsync();
    }
}
