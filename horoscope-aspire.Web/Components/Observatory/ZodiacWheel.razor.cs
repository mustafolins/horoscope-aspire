using horoscope_aspire.Web.ViewModels;
using Microsoft.AspNetCore.Components;

namespace horoscope_aspire.Web.Components.Observatory;

public partial class ZodiacWheel
{
    [Parameter, EditorRequired]
    public ZodiacSelectionViewModel ViewModel { get; set; } = default!;

    protected override void OnParametersSet()
    {
        Observe(ViewModel);
    }
}
