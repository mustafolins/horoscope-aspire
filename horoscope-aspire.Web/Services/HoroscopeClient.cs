using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using horoscope_aspire.Web.Models;

namespace horoscope_aspire.Web.Services;

public interface IHoroscopeClient
{
    Task<HoroscopeReadinessResponse> GetReadinessAsync(CancellationToken cancellationToken = default);
    Task<HoroscopeWarmupResponse> WarmupAsync(CancellationToken cancellationToken = default);
    Task<HoroscopeGenerateResponse> GenerateAsync(HoroscopeGenerateRequest request, CancellationToken cancellationToken = default);
    Task<OracleAskResponse> AskOracleAsync(OracleAskRequest request, CancellationToken cancellationToken = default);
}

public sealed class HoroscopeServiceException(string message, HttpStatusCode statusCode)
    : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}

public static class DailySeedCalculator
{
    public static int ComputeSeed(DateOnly date, string signId, string categoryId)
    {
        var input = $"{date:yyyy-MM-dd}:{signId.Trim().ToLowerInvariant()}:{categoryId.Trim().ToLowerInvariant()}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        var raw = BitConverter.ToInt32(hash, 0) & int.MaxValue;
        return raw == 0 ? 1 : raw;
    }
}

public sealed class HoroscopeClient(HttpClient httpClient) : IHoroscopeClient
{
    public async Task<HoroscopeReadinessResponse> GetReadinessAsync(CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.GetAsync("ready", cancellationToken);
        var payload = await response.Content.ReadFromJsonAsync<HoroscopeReadinessResponse>(cancellationToken);
        return payload ?? new HoroscopeReadinessResponse
        {
            Ready = response.IsSuccessStatusCode,
            Error = response.IsSuccessStatusCode ? null : $"Unexpected readiness status {(int)response.StatusCode}."
        };
    }

    public async Task<HoroscopeWarmupResponse> WarmupAsync(CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsync("warmup", content: null, cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<HoroscopeWarmupResponse>(cancellationToken);
        return payload ?? new HoroscopeWarmupResponse { Status = "loading" };
    }

    public async Task<HoroscopeGenerateResponse> GenerateAsync(
        HoroscopeGenerateRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync("generate", request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await TryReadErrorDetailAsync(response, cancellationToken);
            throw new HoroscopeServiceException(
                detail ?? $"Horoscope service returned HTTP {(int)response.StatusCode}.",
                response.StatusCode);
        }

        var payload = await response.Content.ReadFromJsonAsync<HoroscopeGenerateResponse>(cancellationToken);
        return payload ?? throw new HoroscopeServiceException(
            "Horoscope service returned an empty response.",
            HttpStatusCode.BadGateway);
    }

    public async Task<OracleAskResponse> AskOracleAsync(
        OracleAskRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync("ask", request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await TryReadErrorDetailAsync(response, cancellationToken);
            throw new HoroscopeServiceException(
                detail ?? $"Horoscope service returned HTTP {(int)response.StatusCode}.",
                response.StatusCode);
        }

        var payload = await response.Content.ReadFromJsonAsync<OracleAskResponse>(cancellationToken);
        return payload ?? throw new HoroscopeServiceException(
            "Horoscope service returned an empty response.",
            HttpStatusCode.BadGateway);
    }

    private static async Task<string?> TryReadErrorDetailAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            using var document = JsonDocument.Parse(raw);
            if (document.RootElement.TryGetProperty("detail", out var detail) &&
                detail.ValueKind == JsonValueKind.String)
            {
                return detail.GetString();
            }

            return raw;
        }
        catch
        {
            return null;
        }
    }
}
