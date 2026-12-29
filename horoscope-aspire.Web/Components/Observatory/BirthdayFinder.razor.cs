using System.Globalization;
using horoscope_aspire.Web.ViewModels;
using Microsoft.AspNetCore.Components;

namespace horoscope_aspire.Web.Components.Observatory;

public partial class BirthdayFinder
{
    [Parameter, EditorRequired]
    public ZodiacSelectionViewModel ViewModel { get; set; } = default!;

    protected override void OnParametersSet()
    {
        Observe(ViewModel);
    }

    private void OnBirthMonthChanged(ChangeEventArgs args)
    {
        if (int.TryParse(args.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var month))
        {
            ViewModel.SetBirthMonth(month);
        }
    }

    private void OnBirthDayChanged(ChangeEventArgs args)
    {
        if (int.TryParse(args.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var day))
        {
            ViewModel.SetBirthDay(day);
        }
    }
}
