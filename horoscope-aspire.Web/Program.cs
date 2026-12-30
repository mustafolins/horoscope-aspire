using horoscope_aspire.Web.Components;
using horoscope_aspire.Web.Models;
using horoscope_aspire.Web.Services;
using horoscope_aspire.Web.ViewModels;
using Microsoft.Extensions.Http.Resilience;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

// Allow generous timeouts for first-run Hugging Face model downloads and local inference.
builder.Services.ConfigureAll<HttpStandardResilienceOptions>(options =>
{
    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(120);
    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(180);
    options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(240);
    options.Retry.MaxRetryAttempts = 1;
});

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddHttpClient<IHoroscopeClient, HoroscopeClient>(httpClient =>
{
    httpClient.BaseAddress = new Uri("https+http://horoscopeservice");
    httpClient.Timeout = TimeSpan.FromSeconds(180);
});

builder.Services.AddScoped<IObservatoryInterop, ObservatoryInterop>();
builder.Services.AddScoped<HoroscopeObservatoryViewModel>();
builder.Services.AddScoped(sp => sp.GetRequiredService<HoroscopeObservatoryViewModel>().Readiness);
builder.Services.AddScoped(sp => sp.GetRequiredService<HoroscopeObservatoryViewModel>().Zodiac);
builder.Services.AddScoped(sp => sp.GetRequiredService<HoroscopeObservatoryViewModel>().Tuning);
builder.Services.AddScoped(sp => sp.GetRequiredService<HoroscopeObservatoryViewModel>().Journal);
builder.Services.AddScoped(sp => sp.GetRequiredService<HoroscopeObservatoryViewModel>().OracleQuestion);

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();
app.MapStaticAssets();

app.MapGet("/api/horoscope/ready", async Task<IResult> (
    IHoroscopeClient client,
    CancellationToken cancellationToken) =>
{
    var status = await client.GetReadinessAsync(cancellationToken);
    return Results.Json(status, statusCode: status.Ready ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
})
.WithName("GetHoroscopeReadiness");

app.MapPost("/api/horoscope/warmup", async Task<IResult> (
    IHoroscopeClient client,
    CancellationToken cancellationToken) =>
{
    var response = await client.WarmupAsync(cancellationToken);
    return Results.Json(response, statusCode: StatusCodes.Status202Accepted);
})
.DisableAntiforgery()
.WithName("WarmHoroscopeModel");

app.MapPost("/api/horoscope/generate", async Task<IResult> (
    HoroscopeGenerateRequest request,
    IHoroscopeClient client,
    CancellationToken cancellationToken) =>
{
    if (!HoroscopeCatalog.IsValidCategory(request.Category))
    {
        return Results.BadRequest(new
        {
            detail = $"Unsupported category '{request.Category}'. Choose one of: general, career, love, wellness, birthday."
        });
    }

    if (!string.IsNullOrWhiteSpace(request.Sign) && ZodiacCatalog.FindById(request.Sign) is null)
    {
        return Results.BadRequest(new
        {
            detail = $"Unsupported zodiac sign '{request.Sign}'."
        });
    }

    try
    {
        var result = await client.GenerateAsync(request, cancellationToken);
        return Results.Ok(result);
    }
    catch (HoroscopeServiceException ex)
    {
        return Results.Problem(
            detail: ex.Message,
            statusCode: (int)ex.StatusCode);
    }
})
.DisableAntiforgery()
.WithName("GenerateHoroscope");

app.MapPost("/api/horoscope/ask", async Task<IResult> (
    OracleAskRequest request,
    IHoroscopeClient client,
    CancellationToken cancellationToken) =>
{
    var trimmedQuestion = request.Question?.Trim() ?? string.Empty;
    if (trimmedQuestion.Length < OracleQuestionViewModel.MinQuestionLength ||
        trimmedQuestion.Length > OracleQuestionViewModel.MaxQuestionLength)
    {
        return Results.BadRequest(new
        {
            detail = $"Question must be between {OracleQuestionViewModel.MinQuestionLength} and {OracleQuestionViewModel.MaxQuestionLength} characters."
        });
    }

    var isAutoCategory = string.IsNullOrWhiteSpace(request.Category) ||
        string.Equals(request.Category.Trim(), OracleQuestionViewModel.AutoFocusMode, StringComparison.OrdinalIgnoreCase);

    if (!isAutoCategory && !HoroscopeCatalog.IsValidCategory(request.Category))
    {
        return Results.BadRequest(new
        {
            detail = $"Unsupported category '{request.Category}'. Choose 'auto' or one of: general, career, love, wellness, birthday."
        });
    }

    if (!string.IsNullOrWhiteSpace(request.Sign) && ZodiacCatalog.FindById(request.Sign) is null)
    {
        return Results.BadRequest(new
        {
            detail = $"Unsupported zodiac sign '{request.Sign}'."
        });
    }

    try
    {
        var result = await client.AskOracleAsync(request, cancellationToken);
        return Results.Ok(result);
    }
    catch (HoroscopeServiceException ex)
    {
        return Results.Problem(
            detail: ex.Message,
            statusCode: (int)ex.StatusCode);
    }
})
.DisableAntiforgery()
.WithName("AskHoroscopeOracle");

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapDefaultEndpoints();

app.Run();
