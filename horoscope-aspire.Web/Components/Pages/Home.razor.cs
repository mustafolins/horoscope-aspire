using horoscope_aspire.Web.ViewModels;
using Microsoft.AspNetCore.Components;

namespace horoscope_aspire.Web.Components.Pages;

public partial class Home
{
    [Inject]
    private HoroscopeObservatoryViewModel ViewModel { get; set; } = default!;

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            ViewModel.Initialize();
        }

        return Task.CompletedTask;
    }
}
