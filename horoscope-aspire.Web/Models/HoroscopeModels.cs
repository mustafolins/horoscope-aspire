using System.Text.Json.Serialization;

namespace horoscope_aspire.Web.Models;

public sealed record HoroscopeGenerateRequest
{
    [JsonPropertyName("category")]
    public string Category { get; init; } = "general";

    [JsonPropertyName("sign")]
    public string? Sign { get; init; }

    [JsonPropertyName("temperature")]
    public double Temperature { get; init; } = 0.8;

    [JsonPropertyName("topP")]
    public double TopP { get; init; } = 0.95;

    [JsonPropertyName("topK")]
    public int TopK { get; init; } = 40;

    [JsonPropertyName("maxNewTokens")]
    public int MaxNewTokens { get; init; } = 320;

    [JsonPropertyName("seed")]
    public int? Seed { get; init; }
}

public sealed record HoroscopeGenerateResponse
{
    [JsonPropertyName("horoscope")]
    public string Horoscope { get; init; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; init; } = "general";

    [JsonPropertyName("sign")]
    public string? Sign { get; init; }

    [JsonPropertyName("model")]
    public string Model { get; init; } = "Qwen/Qwen2.5-3B-Instruct-GGUF";

    [JsonPropertyName("device")]
    public string Device { get; init; } = "cpu";

    [JsonPropertyName("seed")]
    public int Seed { get; init; }

    [JsonPropertyName("latencyMs")]
    public double LatencyMs { get; init; }
}

public sealed record HoroscopeReadinessResponse
{
    [JsonPropertyName("ready")]
    public bool Ready { get; init; }

    [JsonPropertyName("loading")]
    public bool Loading { get; init; }

    [JsonPropertyName("model")]
    public string Model { get; init; } = "Qwen/Qwen2.5-3B-Instruct-GGUF";

    [JsonPropertyName("device")]
    public string Device { get; init; } = "cpu";

    [JsonPropertyName("categories")]
    public IReadOnlyList<string> Categories { get; init; } = [];

    [JsonPropertyName("error")]
    public string? Error { get; init; }
}

public sealed record HoroscopeWarmupResponse
{
    [JsonPropertyName("status")]
    public string Status { get; init; } = "loading";
}

public sealed record HoroscopeReadingEntry(
    ZodiacSign Sign,
    HoroscopeCategory Category,
    DateOnly ReadingDate,
    bool IsDailySeeded,
    DateTimeOffset GeneratedAt,
    HoroscopeGenerateResponse Response);

public sealed record OracleAskRequest
{
    [JsonPropertyName("question")]
    public string Question { get; init; } = string.Empty;

    [JsonPropertyName("sign")]
    public string? Sign { get; init; }

    [JsonPropertyName("category")]
    public string? Category { get; init; } = "auto";

    [JsonPropertyName("temperature")]
    public double Temperature { get; init; } = 0.8;

    [JsonPropertyName("topP")]
    public double TopP { get; init; } = 0.95;

    [JsonPropertyName("topK")]
    public int TopK { get; init; } = 40;

    [JsonPropertyName("maxNewTokens")]
    public int MaxNewTokens { get; init; } = 300;

    [JsonPropertyName("seed")]
    public int? Seed { get; init; }
}

public sealed record OracleAskResponse
{
    [JsonPropertyName("question")]
    public string Question { get; init; } = string.Empty;

    [JsonPropertyName("answer")]
    public string Answer { get; init; } = string.Empty;

    [JsonPropertyName("resolvedCategory")]
    public string ResolvedCategory { get; init; } = "general";

    [JsonPropertyName("categoryInferred")]
    public bool CategoryInferred { get; init; }

    [JsonPropertyName("sign")]
    public string? Sign { get; init; }

    [JsonPropertyName("model")]
    public string Model { get; init; } = "Qwen/Qwen2.5-3B-Instruct-GGUF";

    [JsonPropertyName("device")]
    public string Device { get; init; } = "cpu";

    [JsonPropertyName("seed")]
    public int Seed { get; init; }

    [JsonPropertyName("latencyMs")]
    public double LatencyMs { get; init; }
}

public sealed record OracleConsultationEntry(
    string Question,
    ZodiacSign Sign,
    HoroscopeCategory ResolvedCategory,
    bool CategoryInferred,
    DateTimeOffset AskedAt,
    OracleAskResponse Response);
