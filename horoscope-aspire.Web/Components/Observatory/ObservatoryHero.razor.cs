using horoscope_aspire.Web.ViewModels;
using Microsoft.AspNetCore.Components;

namespace horoscope_aspire.Web.Components.Observatory;

public partial class ObservatoryHero
{
    [Parameter, EditorRequired]
    public DateOnly Today { get; set; }

    [Parameter, EditorRequired]
    public SidecarReadinessViewModel ViewModel { get; set; } = default!;

    protected override void OnParametersSet()
    {
        Observe(ViewModel);
    }
}
