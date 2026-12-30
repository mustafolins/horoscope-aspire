using horoscope_aspire.Web.Models;
using horoscope_aspire.Web.Services;

namespace horoscope_aspire.Web.ViewModels;

public enum SidecarStatus
{
    Warming,
    Ready,
    Offline,
}

public sealed class SidecarReadinessViewModel : ViewModelBase, IAsyncDisposable
{
    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(2.5);

    private readonly IHoroscopeClient _horoscopeClient;
    private readonly TimeSpan _pollInterval;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _disposeCts = new();

    private SidecarStatus _status = SidecarStatus.Warming;
    private HoroscopeReadinessResponse? _readiness;
    private string? _detail;
    private bool _warmupRequested;
    private int _pollingState;
    private bool _isDisposed;

    public SidecarReadinessViewModel(
        IHoroscopeClient horoscopeClient,
        TimeSpan? pollInterval = null,
        TimeProvider? timeProvider = null)
    {
        _horoscopeClient = horoscopeClient ?? throw new ArgumentNullException(nameof(horoscopeClient));
        _pollInterval = pollInterval is { Ticks: > 0 } interval ? interval : DefaultPollInterval;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public SidecarStatus Status => _status;

    public HoroscopeReadinessResponse? Readiness => _readiness;

    public bool IsReady => _status == SidecarStatus.Ready;

    public string StatusClass => _status switch
    {
        SidecarStatus.Ready => "status-ready",
        SidecarStatus.Warming => "status-warming",
        _ => "status-offline",
    };

    public string StatusLabel => _status switch
    {
        SidecarStatus.Ready => "Ready",
        SidecarStatus.Warming => "Warming",
        _ => "Offline",
    };

    public string Subtext => _status switch
    {
        SidecarStatus.Ready => _readiness is not null
            ? $"{ShortModelName(_readiness.Model)} · {_readiness.Device}"
            : "Model loaded",
        SidecarStatus.Warming => _detail ?? "Loading Qwen2.5-3B-Instruct weights…",
        _ => _detail ?? "Waiting for Python sidecar…",
    };

    public void StartMonitoring()
    {
        if (_isDisposed || Interlocked.CompareExchange(ref _pollingState, 1, 0) != 0)
        {
            return;
        }

        _ = RunWarmupAndPollReadinessAsync(_disposeCts.Token);
    }

    public async Task RetryAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        UpdateState(SidecarStatus.Warming, "Reconnecting to sidecar…");

        try
        {
            await TryTriggerWarmupAsync(_disposeCts.Token);
            await PollReadinessOnceAsync(_disposeCts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!IsReady && !_isDisposed && Interlocked.CompareExchange(ref _pollingState, 1, 0) == 0)
        {
            _ = RunTimerLoopAsync(_disposeCts.Token);
        }
    }

    public void MarkReadyFromGeneration(string model, string device)
    {
        if (IsReady && _readiness is not null)
        {
            return;
        }

        UpdateState(
            SidecarStatus.Ready,
            detail: null,
            readiness: new HoroscopeReadinessResponse
            {
                Ready = true,
                Loading = false,
                Model = model,
                Device = device,
            },
            setReadiness: true);
    }

    public void MarkOffline(string detail)
    {
        UpdateState(SidecarStatus.Offline, detail);
    }

    public static string ShortModelName(string model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return string.Empty;
        }

        var slashIndex = model.LastIndexOf('/');
        var name = slashIndex >= 0 && slashIndex < model.Length - 1
            ? model[(slashIndex + 1)..]
            : model;

        const string ggufSuffix = "-GGUF";
        if (name.Length > ggufSuffix.Length &&
            name.EndsWith(ggufSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return name[..^ggufSuffix.Length];
        }

        return name;
    }

    private async Task RunWarmupAndPollReadinessAsync(CancellationToken cancellationToken)
    {
        try
        {
            await TryTriggerWarmupAsync(cancellationToken);
            await PollReadinessOnceAsync(cancellationToken);
            await PollUntilReadyAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Expected during disposal.
        }
        catch (Exception ex)
        {
            UpdateState(SidecarStatus.Offline, ex.Message);
        }
        finally
        {
            Volatile.Write(ref _pollingState, 0);
        }
    }

    private async Task RunTimerLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await PollUntilReadyAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Expected during disposal.
        }
        catch (Exception ex)
        {
            UpdateState(SidecarStatus.Offline, ex.Message);
        }
        finally
        {
            Volatile.Write(ref _pollingState, 0);
        }
    }

    private async Task PollUntilReadyAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_pollInterval, _timeProvider);
        while (!IsReady && !cancellationToken.IsCancellationRequested && await timer.WaitForNextTickAsync(cancellationToken))
        {
            if (!_warmupRequested)
            {
                await TryTriggerWarmupAsync(cancellationToken);
            }

            await PollReadinessOnceAsync(cancellationToken);
        }
    }

    private async Task TryTriggerWarmupAsync(CancellationToken cancellationToken)
    {
        try
        {
            var warmup = await _horoscopeClient.WarmupAsync(cancellationToken);
            _warmupRequested = true;

            if (string.Equals(warmup.Status, "ready", StringComparison.OrdinalIgnoreCase))
            {
                UpdateState(SidecarStatus.Ready, detail: null);
            }
            else if (_status != SidecarStatus.Ready)
            {
                UpdateState(SidecarStatus.Warming, "Warming Qwen2.5-3B-Instruct model…");
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            _warmupRequested = false;
            UpdateState(SidecarStatus.Offline, "Sidecar unreachable — retrying…");
        }
    }

    private async Task PollReadinessOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            var status = await _horoscopeClient.GetReadinessAsync(cancellationToken);

            if (status.Ready)
            {
                UpdateState(SidecarStatus.Ready, detail: null, readiness: status, setReadiness: true);
            }
            else if (!string.IsNullOrWhiteSpace(status.Error))
            {
                UpdateState(SidecarStatus.Offline, status.Error, readiness: status, setReadiness: true);
            }
            else if (status.Loading)
            {
                UpdateState(SidecarStatus.Warming, "Loading Qwen2.5-3B-Instruct weights…", readiness: status, setReadiness: true);
            }
            else
            {
                UpdateState(SidecarStatus.Warming, "Initializing horoscope model…", readiness: status, setReadiness: true);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            UpdateState(SidecarStatus.Offline, "Sidecar offline — retrying…");
        }
    }

    private void UpdateState(
        SidecarStatus status,
        string? detail,
        HoroscopeReadinessResponse? readiness = null,
        bool setReadiness = false)
    {
        var prevIsReady = IsReady;
        var prevStatusClass = StatusClass;
        var prevStatusLabel = StatusLabel;
        var prevSubtext = Subtext;

        SetProperty(ref _status, status, nameof(Status));

        if (setReadiness)
        {
            SetProperty(ref _readiness, readiness, nameof(Readiness));
        }

        _detail = detail;

        if (prevIsReady != IsReady)
        {
            OnPropertyChanged(nameof(IsReady));
        }

        if (!string.Equals(prevStatusClass, StatusClass, StringComparison.Ordinal))
        {
            OnPropertyChanged(nameof(StatusClass));
        }

        if (!string.Equals(prevStatusLabel, StatusLabel, StringComparison.Ordinal))
        {
            OnPropertyChanged(nameof(StatusLabel));
        }

        if (!string.Equals(prevSubtext, Subtext, StringComparison.Ordinal))
        {
            OnPropertyChanged(nameof(Subtext));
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

        _disposeCts.Dispose();
    }
}
