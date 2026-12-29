using System.Globalization;
using horoscope_aspire.Web.ViewModels;
using Microsoft.AspNetCore.Components;

namespace horoscope_aspire.Web.Components.Observatory;

public partial class OracleTuningPanel
{
    [Parameter, EditorRequired]
    public OracleTuningViewModel ViewModel { get; set; } = default!;

    protected override void OnParametersSet()
    {
        Observe(ViewModel);
    }

    private void OnTemperatureInput(ChangeEventArgs args)
    {
        if (double.TryParse(args.Value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            ViewModel.SetTemperature(value);
        }
    }

    private void OnMaxTokensInput(ChangeEventArgs args)
    {
        if (int.TryParse(args.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            ViewModel.SetMaxNewTokens(value);
        }
    }
}
