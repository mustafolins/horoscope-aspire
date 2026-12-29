using System.ComponentModel;
using Microsoft.AspNetCore.Components;

namespace horoscope_aspire.Web.Components.Shared;

public abstract class ViewModelComponentBase : ComponentBase, IDisposable
{
    private readonly HashSet<INotifyPropertyChanged> _observedViewModels = new(ReferenceEqualityComparer.Instance);
    private bool _isDisposed;

    protected void Observe(params INotifyPropertyChanged?[] viewModels)
    {
        if (_isDisposed || viewModels is null)
        {
            return;
        }

        foreach (var viewModel in viewModels)
        {
            if (viewModel is not null && _observedViewModels.Add(viewModel))
            {
                viewModel.PropertyChanged += HandleViewModelPropertyChanged;
            }
        }
    }

    private void HandleViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isDisposed)
        {
            return;
        }

        _ = SafeStateHasChangedAsync();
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
        catch (OperationCanceledException)
        {
            // Circuit closing.
        }
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        if (disposing)
        {
            foreach (var viewModel in _observedViewModels)
            {
                viewModel.PropertyChanged -= HandleViewModelPropertyChanged;
            }

            _observedViewModels.Clear();
        }
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
