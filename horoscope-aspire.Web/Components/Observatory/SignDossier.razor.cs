using horoscope_aspire.Web.Models;
using Microsoft.AspNetCore.Components;

namespace horoscope_aspire.Web.Components.Observatory;

public partial class SignDossier
{
    [Parameter, EditorRequired]
    public ZodiacSign Sign { get; set; } = default!;
}
