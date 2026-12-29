using horoscope_aspire.Web.ViewModels;
using Microsoft.AspNetCore.Components;

namespace horoscope_aspire.Web.Components.Observatory;

public partial class OracleQuestionBox
{
    [Parameter, EditorRequired]
    public OracleQuestionViewModel ViewModel { get; set; } = default!;

    [Parameter, EditorRequired]
    public ZodiacSelectionViewModel Zodiac { get; set; } = default!;

    [Parameter, EditorRequired]
    public SidecarReadinessViewModel Readiness { get; set; } = default!;

    protected override void OnParametersSet()
    {
        Observe(ViewModel, Zodiac, Readiness);
    }

    private void OnQuestionInput(ChangeEventArgs args)
    {
        ViewModel.SetQuestion(args.Value?.ToString());
    }
}
