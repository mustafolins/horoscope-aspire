using Microsoft.JSInterop;

namespace horoscope_aspire.Web.Services;

public sealed class ObservatoryInterop(IJSRuntime jsRuntime) : IObservatoryInterop, IAsyncDisposable
{
    private const string ModulePath = "./js/observatoryInterop.js";

    private readonly SemaphoreSlim _moduleLock = new(1, 1);
    private IJSObjectReference? _jsModule;
    private bool _isDisposed;

    public async Task<bool> CopyToClipboardAsync(string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(text) || _isDisposed)
        {
            return false;
        }

        var module = await GetModuleAsync(cancellationToken);
        if (module is null)
        {
            return false;
        }

        try
        {
            return await module.InvokeAsync<bool>("copyToClipboard", cancellationToken, text);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (JSDisconnectedException)
        {
            return false;
        }
        catch (JSException)
        {
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    public async Task ScrollToElementAsync(string elementId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(elementId) || _isDisposed)
        {
            return;
        }

        var module = await GetModuleAsync(cancellationToken);
        if (module is null)
        {
            return;
        }

        try
        {
            await module.InvokeVoidAsync("scrollToElement", cancellationToken, elementId);
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation during navigation or disposal.
        }
        catch (JSDisconnectedException)
        {
            // Circuit disconnected.
        }
        catch (JSException)
        {
            // Ignore non-critical scroll errors.
        }
        catch (ObjectDisposedException)
        {
            // Runtime disposed.
        }
    }

    private async Task<IJSObjectReference?> GetModuleAsync(CancellationToken cancellationToken)
    {
        if (_jsModule is not null || _isDisposed)
        {
            return _jsModule;
        }

        try
        {
            await _moduleLock.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (ObjectDisposedException)
        {
            return null;
        }

        try
        {
            if (_jsModule is not null || _isDisposed)
            {
                return _jsModule;
            }

            _jsModule = await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);
            return _jsModule;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (JSDisconnectedException)
        {
            return null;
        }
        catch (JSException)
        {
            return null;
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        finally
        {
            try
            {
                _moduleLock.Release();
            }
            catch (ObjectDisposedException)
            {
                // Lock already disposed.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        var module = _jsModule;
        _jsModule = null;

        if (module is not null)
        {
            try
            {
                await module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // Circuit already closed.
            }
            catch (TaskCanceledException)
            {
                // Circuit closing.
            }
            catch (OperationCanceledException)
            {
                // Cancelled during disposal.
            }
            catch (ObjectDisposedException)
            {
                // Runtime disposed.
            }
            catch (JSException)
            {
                // Ignore JS disposal errors.
            }
        }

        _moduleLock.Dispose();
    }
}
