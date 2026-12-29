using horoscope_aspire.Web.ViewModels;
using Microsoft.AspNetCore.Components;

namespace horoscope_aspire.Web.Components.Observatory;

public partial class ReadingCard
{
    [Parameter, EditorRequired]
    public HoroscopeObservatoryViewModel ViewModel { get; set; } = default!;

    protected override void OnParametersSet()
    {
        Observe(ViewModel, ViewModel.Journal, ViewModel.Readiness, ViewModel.Zodiac, ViewModel.Tuning);
    }
}
