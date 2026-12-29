using System.Collections.ObjectModel;
using horoscope_aspire.Web.Models;
using horoscope_aspire.Web.Services;

namespace horoscope_aspire.Web.ViewModels;

public sealed class OracleQuestionViewModel : ViewModelBase, IAsyncDisposable
{
    public const int MinQuestionLength = 3;
    public const int MaxQuestionLength = 280;
    public const int MaxHistoryEntries = 15;
    public const string AutoFocusMode = "auto";

    private static readonly TimeSpan CopyFeedbackDuration = TimeSpan.FromSeconds(2.2);

    public static IReadOnlyList<string> SuggestedPrompts { get; } =
    [
        "Should I take the leap on a new career opportunity this month?",
        "What energy is guiding my relationships and heart right now?",
        "How can I restore my focus, rest, and emotional balance this week?",
        "What solar-return theme should I carry into my year ahead?",
        "Where should I direct my boldest energy over the next few days?",
    ];

    private readonly IHoroscopeClient _horoscopeClient;
    private readonly IObservatoryInterop _interop;
    private readonly SidecarReadinessViewModel _readiness;
    private readonly ZodiacSelectionViewModel _zodiac;
    private readonly OracleTuningViewModel _tuning;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _disposeCts = new();
    private readonly List<OracleConsultationEntry> _history = [];
    private readonly ReadOnlyCollection<OracleConsultationEntry> _readOnlyHistory;

    private CancellationTokenSource? _copyFeedbackCts;
    private string _question = string.Empty;
    private string _focusMode = AutoFocusMode;
    private bool _isAsking;
    private string? _errorMessage;
    private OracleConsultationEntry? _latestConsultation;
    private bool _copiedRecently;
    private string? _copyFeedbackMessage;
    private bool _isDisposed;

    public OracleQuestionViewModel(
        IHoroscopeClient horoscopeClient,
        IObservatoryInterop interop,
        SidecarReadinessViewModel readiness,
        ZodiacSelectionViewModel zodiac,
        OracleTuningViewModel tuning,
        TimeProvider? timeProvider = null)
    {
        _horoscopeClient = horoscopeClient ?? throw new ArgumentNullException(nameof(horoscopeClient));
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _readiness = readiness ?? throw new ArgumentNullException(nameof(readiness));
        _zodiac = zodiac ?? throw new ArgumentNullException(nameof(zodiac));
        _tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _readOnlyHistory = _history.AsReadOnly();
    }

    public string Question => _question;

    public int RemainingCharacters => Math.Max(0, MaxQuestionLength - _question.Length);

    public bool CanAsk =>
        !_isAsking &&
        !_isDisposed &&
        _question.Trim().Length is >= MinQuestionLength and <= MaxQuestionLength;

    public string FocusMode => _focusMode;

    public bool IsAsking => _isAsking;

    public string? ErrorMessage => _errorMessage;

    public OracleConsultationEntry? LatestConsultation => _latestConsultation;

    public IReadOnlyList<OracleConsultationEntry> History => _readOnlyHistory;

    public bool CopiedRecently => _copiedRecently;

    public string? CopyFeedbackMessage => _copyFeedbackMessage;

    public void SetQuestion(string? value)
    {
        var normalized = value ?? string.Empty;
        if (normalized.Length > MaxQuestionLength)
        {
            normalized = normalized[..MaxQuestionLength];
        }

        var previousRemaining = RemainingCharacters;
        var previousCanAsk = CanAsk;

        SetProperty(ref _question, normalized, nameof(Question));
        SetProperty(ref _errorMessage, null, nameof(ErrorMessage));

        if (previousRemaining != RemainingCharacters)
        {
            OnPropertyChanged(nameof(RemainingCharacters));
        }

        if (previousCanAsk != CanAsk)
        {
            OnPropertyChanged(nameof(CanAsk));
        }
    }

    public void UseSuggestedPrompt(string prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        SetQuestion(prompt);
    }

    public void SetFocusMode(string? focusMode)
    {
        string normalized;
        if (string.IsNullOrWhiteSpace(focusMode) ||
            string.Equals(focusMode.Trim(), AutoFocusMode, StringComparison.OrdinalIgnoreCase))
        {
            normalized = AutoFocusMode;
        }
        else if (HoroscopeCatalog.IsValidCategory(focusMode))
        {
            normalized = focusMode.Trim().ToLowerInvariant();
        }
        else
        {
            return;
        }

        SetProperty(ref _focusMode, normalized, nameof(FocusMode));
        SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
    }

    public async Task AskAsync()
    {
        if (_isAsking || _isDisposed)
        {
            return;
        }

        var trimmed = _question.Trim();
        if (trimmed.Length < MinQuestionLength)
        {
            SetProperty(
                ref _errorMessage,
                $"Please enter a question of at least {MinQuestionLength} characters.",
                nameof(ErrorMessage));
            return;
        }

        if (trimmed.Length > MaxQuestionLength)
        {
            SetProperty(
                ref _errorMessage,
                $"Please keep your question under {MaxQuestionLength} characters.",
                nameof(ErrorMessage));
            return;
        }

        var previousCanAsk = CanAsk;
        SetProperty(ref _isAsking, true, nameof(IsAsking));
        if (previousCanAsk != CanAsk)
        {
            OnPropertyChanged(nameof(CanAsk));
        }

        SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
        ResetCopyFeedback();

        var selectedSign = _zodiac.SelectedSign;
        var request = new OracleAskRequest
        {
            Question = trimmed,
            Sign = selectedSign.Id,
            Category = _focusMode,
            Temperature = _tuning.Temperature,
            MaxNewTokens = _tuning.MaxNewTokens,
        };

        try
        {
            var response = await _horoscopeClient.AskOracleAsync(request, _disposeCts.Token);

            var resolvedCategory = HoroscopeCatalog.GetById(response.ResolvedCategory);
            var entrySign = ZodiacCatalog.FindById(response.Sign) ?? selectedSign;
            var entry = new OracleConsultationEntry(
                Question: string.IsNullOrWhiteSpace(response.Question) ? trimmed : response.Question,
                Sign: entrySign,
                ResolvedCategory: resolvedCategory,
                CategoryInferred: response.CategoryInferred,
                AskedAt: _timeProvider.GetLocalNow(),
                Response: response);

            _history.Insert(0, entry);
            if (_history.Count > MaxHistoryEntries)
            {
                _history.RemoveAt(_history.Count - 1);
            }

            SetProperty(ref _latestConsultation, entry, nameof(LatestConsultation));
            OnPropertyChanged(nameof(History));

            if (!_readiness.IsReady)
            {
                _readiness.MarkReadyFromGeneration(response.Model, response.Device);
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
                "The oracle request timed out while waiting for the model. Please try again in a moment.",
                nameof(ErrorMessage));
        }
        catch (HoroscopeServiceException ex)
        {
            SetProperty(ref _errorMessage, ex.Message, nameof(ErrorMessage));
        }
        catch (HttpRequestException)
        {
            _readiness.MarkOffline("Sidecar connection interrupted.");
            SetProperty(
                ref _errorMessage,
                "Could not reach the horoscope sidecar service. Verify the Python inference service is running and try again.",
                nameof(ErrorMessage));
        }
        catch (Exception ex)
        {
            SetProperty(ref _errorMessage, $"Unable to consult the oracle: {ex.Message}", nameof(ErrorMessage));
        }
        finally
        {
            var canAskBeforeReset = CanAsk;
            SetProperty(ref _isAsking, false, nameof(IsAsking));
            if (canAskBeforeReset != CanAsk)
            {
                OnPropertyChanged(nameof(CanAsk));
            }
        }
    }

    public void SelectConsultation(OracleConsultationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        SetProperty(ref _latestConsultation, entry, nameof(LatestConsultation));
        SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
        ResetCopyFeedback();
    }

    public bool IsActive(OracleConsultationEntry entry) => ReferenceEquals(entry, _latestConsultation);

    public async Task CopyLatestAnswerAsync()
    {
        var current = _latestConsultation;
        if (current is null || _isDisposed)
        {
            return;
        }

        var formatted = FormatConsultationForClipboard(current);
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

    public void ClearHistory()
    {
        if (_history.Count == 0)
        {
            return;
        }

        _history.Clear();
        OnPropertyChanged(nameof(History));
    }

    public void DismissError()
    {
        SetProperty(ref _errorMessage, null, nameof(ErrorMessage));
    }

    public static string FormatConsultationForClipboard(OracleConsultationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var focusNote = entry.CategoryInferred
            ? $"{entry.ResolvedCategory.Label} · Auto-routed"
            : entry.ResolvedCategory.Label;
        return $"{entry.Sign.Symbol} {entry.Sign.Name} — Ask the Oracle ({focusNote})\nQ: {entry.Question.Trim()}\n\n{entry.Response.Answer.Trim()}";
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

        CancelCopyFeedbackTimer();
        _disposeCts.Dispose();
    }
}
