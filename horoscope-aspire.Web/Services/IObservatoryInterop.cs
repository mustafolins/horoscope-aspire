namespace horoscope_aspire.Web.Services;

public interface IObservatoryInterop
{
    Task<bool> CopyToClipboardAsync(string text, CancellationToken cancellationToken = default);
    Task ScrollToElementAsync(string elementId, CancellationToken cancellationToken = default);
}
