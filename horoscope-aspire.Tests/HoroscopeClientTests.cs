using System.Text;
using System.Text.Json;
using horoscope_aspire.Web.Models;
using horoscope_aspire.Web.Services;

namespace horoscope_aspire.Tests;

public class HoroscopeClientTests
{
    private const string DefaultModelId = "Qwen/Qwen2.5-3B-Instruct-GGUF";

    [Test]
    public void RequestAndResponseDefaultsMatchQwenContract()
    {
        var generateRequest = new HoroscopeGenerateRequest();
        var askRequest = new OracleAskRequest();
        var generateResponse = new HoroscopeGenerateResponse();
        var readinessResponse = new HoroscopeReadinessResponse();
        var askResponse = new OracleAskResponse();

        Assert.Multiple(() =>
        {
            Assert.That(generateRequest.Temperature, Is.EqualTo(0.8));
            Assert.That(generateRequest.MaxNewTokens, Is.EqualTo(320));
            Assert.That(askRequest.Temperature, Is.EqualTo(0.8));
            Assert.That(askRequest.MaxNewTokens, Is.EqualTo(300));
            Assert.That(generateResponse.Model, Is.EqualTo(DefaultModelId));
            Assert.That(readinessResponse.Model, Is.EqualTo(DefaultModelId));
            Assert.That(askResponse.Model, Is.EqualTo(DefaultModelId));
        });
    }

    [Test]
    public async Task GetReadinessAsyncDeserializesReadyPayload()
    {
        HttpRequestMessage? capturedRequest = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            capturedRequest = request;
            return JsonResponse(
                HttpStatusCode.OK,
                """
                {
                  "ready": true,
                  "loading": false,
                  "model": "Qwen/Qwen2.5-3B-Instruct-GGUF",
                  "device": "cpu",
                  "categories": ["general", "career", "love", "wellness", "birthday"],
                  "error": null
                }
                """);
        });

        using var httpClient = CreateHttpClient(handler);
        var client = new HoroscopeClient(httpClient);

        var readiness = await client.GetReadinessAsync(TestContext.CurrentContext.CancellationToken);

        Assert.Multiple(() =>
        {
            Assert.That(capturedRequest, Is.Not.Null);
            Assert.That(capturedRequest!.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(capturedRequest.RequestUri!.AbsolutePath, Is.EqualTo("/ready"));
            Assert.That(readiness.Ready, Is.True);
            Assert.That(readiness.Loading, Is.False);
            Assert.That(readiness.Model, Is.EqualTo("Qwen/Qwen2.5-3B-Instruct-GGUF"));
            Assert.That(readiness.Device, Is.EqualTo("cpu"));
            Assert.That(readiness.Categories, Has.Count.EqualTo(5));
            Assert.That(readiness.Error, Is.Null);
        });
    }

    [Test]
    public async Task GetReadinessAsyncReturnsPayloadOnServiceUnavailableWithoutThrowing()
    {
        var handler = new StubHttpMessageHandler(_ =>
            JsonResponse(
                HttpStatusCode.ServiceUnavailable,
                """
                {
                  "ready": false,
                  "loading": true,
                  "model": "Qwen/Qwen2.5-3B-Instruct-GGUF",
                  "device": "cpu",
                  "categories": ["general", "career", "love", "wellness", "birthday"],
                  "error": null
                }
                """));

        using var httpClient = CreateHttpClient(handler);
        var client = new HoroscopeClient(httpClient);

        var readiness = await client.GetReadinessAsync(TestContext.CurrentContext.CancellationToken);

        Assert.Multiple(() =>
        {
            Assert.That(readiness.Ready, Is.False);
            Assert.That(readiness.Loading, Is.True);
            Assert.That(readiness.Model, Is.EqualTo("Qwen/Qwen2.5-3B-Instruct-GGUF"));
        });
    }

    [Test]
    public async Task WarmupAsyncPostsToWarmupAndReturnsStatus()
    {
        HttpRequestMessage? capturedRequest = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            capturedRequest = request;
            return JsonResponse(HttpStatusCode.Accepted, """{"status":"loading"}""");
        });

        using var httpClient = CreateHttpClient(handler);
        var client = new HoroscopeClient(httpClient);

        var warmup = await client.WarmupAsync(TestContext.CurrentContext.CancellationToken);

        Assert.Multiple(() =>
        {
            Assert.That(capturedRequest, Is.Not.Null);
            Assert.That(capturedRequest!.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(capturedRequest.RequestUri!.AbsolutePath, Is.EqualTo("/warmup"));
            Assert.That(warmup.Status, Is.EqualTo("loading"));
        });
    }

    [Test]
    public async Task GenerateAsyncSerializesRequestAndDeserializesResponse()
    {
        HttpRequestMessage? capturedRequest = null;
        string? capturedBody = null;

        var handler = new StubHttpMessageHandler(async request =>
        {
            capturedRequest = request;
            capturedBody = await request.Content!.ReadAsStringAsync();
            return JsonResponse(
                HttpStatusCode.OK,
                """
                {
                  "horoscope": "A steady focus unlocks quiet momentum before evening.",
                  "category": "career",
                  "sign": "capricorn",
                  "model": "Qwen/Qwen2.5-3B-Instruct-GGUF",
                  "device": "cpu",
                  "seed": 4242,
                  "latencyMs": 312.5
                }
                """);
        });

        using var httpClient = CreateHttpClient(handler);
        var client = new HoroscopeClient(httpClient);

        var request = new HoroscopeGenerateRequest
        {
            Category = "career",
            Sign = "capricorn",
            Temperature = 0.85,
            TopP = 0.92,
            TopK = 50,
            MaxNewTokens = 140,
            Seed = 4242
        };

        var result = await client.GenerateAsync(request, TestContext.CurrentContext.CancellationToken);

        Assert.That(capturedRequest, Is.Not.Null);
        Assert.That(capturedBody, Is.Not.Null);

        using var requestJson = JsonDocument.Parse(capturedBody!);
        var root = requestJson.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(capturedRequest!.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(capturedRequest.RequestUri!.AbsolutePath, Is.EqualTo("/generate"));
            Assert.That(root.GetProperty("category").GetString(), Is.EqualTo("career"));
            Assert.That(root.GetProperty("sign").GetString(), Is.EqualTo("capricorn"));
            Assert.That(root.GetProperty("temperature").GetDouble(), Is.EqualTo(0.85).Within(0.0001));
            Assert.That(root.GetProperty("topP").GetDouble(), Is.EqualTo(0.92).Within(0.0001));
            Assert.That(root.GetProperty("topK").GetInt32(), Is.EqualTo(50));
            Assert.That(root.GetProperty("maxNewTokens").GetInt32(), Is.EqualTo(140));
            Assert.That(root.GetProperty("seed").GetInt32(), Is.EqualTo(4242));

            Assert.That(result.Horoscope, Is.EqualTo("A steady focus unlocks quiet momentum before evening."));
            Assert.That(result.Category, Is.EqualTo("career"));
            Assert.That(result.Sign, Is.EqualTo("capricorn"));
            Assert.That(result.Model, Is.EqualTo("Qwen/Qwen2.5-3B-Instruct-GGUF"));
            Assert.That(result.Device, Is.EqualTo("cpu"));
            Assert.That(result.Seed, Is.EqualTo(4242));
            Assert.That(result.LatencyMs, Is.EqualTo(312.5).Within(0.01));
        });
    }

    [TestCase(HttpStatusCode.BadRequest, "Unsupported category 'astro'.")]
    [TestCase(HttpStatusCode.ServiceUnavailable, "Horoscope generation failed: model still loading.")]
    public void GenerateAsyncThrowsHoroscopeServiceExceptionWithParsedDetail(
        HttpStatusCode statusCode,
        string expectedDetail)
    {
        var payload = JsonSerializer.Serialize(new { detail = expectedDetail });
        var handler = new StubHttpMessageHandler(_ => JsonResponse(statusCode, payload));

        using var httpClient = CreateHttpClient(handler);
        var client = new HoroscopeClient(httpClient);

        var exception = Assert.ThrowsAsync<HoroscopeServiceException>(() =>
            client.GenerateAsync(new HoroscopeGenerateRequest(), TestContext.CurrentContext.CancellationToken));

        Assert.Multiple(() =>
        {
            Assert.That(exception, Is.Not.Null);
            Assert.That(exception!.StatusCode, Is.EqualTo(statusCode));
            Assert.That(exception.Message, Is.EqualTo(expectedDetail));
        });
    }

    [Test]
    public void GenerateAsyncThrowsFallbackMessageWhenErrorBodyIsEmpty()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent(string.Empty)
        });

        using var httpClient = CreateHttpClient(handler);
        var client = new HoroscopeClient(httpClient);

        var exception = Assert.ThrowsAsync<HoroscopeServiceException>(() =>
            client.GenerateAsync(new HoroscopeGenerateRequest(), TestContext.CurrentContext.CancellationToken));

        Assert.Multiple(() =>
        {
            Assert.That(exception, Is.Not.Null);
            Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(exception.Message, Does.Contain("503"));
        });
    }

    [Test]
    public async Task AskOracleAsyncSerializesRequestAndDeserializesResponse()
    {
        HttpRequestMessage? capturedRequest = null;
        string? capturedBody = null;

        var handler = new StubHttpMessageHandler(async request =>
        {
            capturedRequest = request;
            capturedBody = await request.Content!.ReadAsStringAsync();
            return JsonResponse(
                HttpStatusCode.OK,
                """
                {
                  "question": "Should I take the new role?",
                  "answer": "Quiet confidence opens doors when you move deliberately.",
                  "resolvedCategory": "career",
                  "categoryInferred": true,
                  "sign": "scorpio",
                  "model": "Qwen/Qwen2.5-3B-Instruct-GGUF",
                  "device": "cpu",
                  "seed": 5150,
                  "latencyMs": 428.5
                }
                """);
        });

        using var httpClient = CreateHttpClient(handler);
        var client = new HoroscopeClient(httpClient);

        var request = new OracleAskRequest
        {
            Question = "Should I take the new role?",
            Sign = "scorpio",
            Category = "auto",
            Temperature = 0.85,
            TopP = 0.9,
            TopK = 35,
            MaxNewTokens = 150,
            Seed = 5150,
        };

        var result = await client.AskOracleAsync(request, TestContext.CurrentContext.CancellationToken);

        Assert.That(capturedRequest, Is.Not.Null);
        Assert.That(capturedBody, Is.Not.Null);

        using var requestJson = JsonDocument.Parse(capturedBody!);
        var root = requestJson.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(capturedRequest!.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(capturedRequest.RequestUri!.AbsolutePath, Is.EqualTo("/ask"));
            Assert.That(root.GetProperty("question").GetString(), Is.EqualTo("Should I take the new role?"));
            Assert.That(root.GetProperty("sign").GetString(), Is.EqualTo("scorpio"));
            Assert.That(root.GetProperty("category").GetString(), Is.EqualTo("auto"));
            Assert.That(root.GetProperty("temperature").GetDouble(), Is.EqualTo(0.85).Within(0.0001));
            Assert.That(root.GetProperty("topP").GetDouble(), Is.EqualTo(0.9).Within(0.0001));
            Assert.That(root.GetProperty("topK").GetInt32(), Is.EqualTo(35));
            Assert.That(root.GetProperty("maxNewTokens").GetInt32(), Is.EqualTo(150));
            Assert.That(root.GetProperty("seed").GetInt32(), Is.EqualTo(5150));

            Assert.That(result.Question, Is.EqualTo("Should I take the new role?"));
            Assert.That(result.Answer, Is.EqualTo("Quiet confidence opens doors when you move deliberately."));
            Assert.That(result.ResolvedCategory, Is.EqualTo("career"));
            Assert.That(result.CategoryInferred, Is.True);
            Assert.That(result.Sign, Is.EqualTo("scorpio"));
            Assert.That(result.Model, Is.EqualTo("Qwen/Qwen2.5-3B-Instruct-GGUF"));
            Assert.That(result.Device, Is.EqualTo("cpu"));
            Assert.That(result.Seed, Is.EqualTo(5150));
            Assert.That(result.LatencyMs, Is.EqualTo(428.5).Within(0.01));
        });
    }

    [TestCase(HttpStatusCode.BadRequest, "Question must be at least 3 characters long.")]
    [TestCase(HttpStatusCode.ServiceUnavailable, "Horoscope generation failed: model still loading.")]
    public void AskOracleAsyncThrowsHoroscopeServiceExceptionWithParsedDetail(
        HttpStatusCode statusCode,
        string expectedDetail)
    {
        var payload = JsonSerializer.Serialize(new { detail = expectedDetail });
        var handler = new StubHttpMessageHandler(_ => JsonResponse(statusCode, payload));

        using var httpClient = CreateHttpClient(handler);
        var client = new HoroscopeClient(httpClient);

        var exception = Assert.ThrowsAsync<HoroscopeServiceException>(() =>
            client.AskOracleAsync(new OracleAskRequest { Question = "hi" }, TestContext.CurrentContext.CancellationToken));

        Assert.Multiple(() =>
        {
            Assert.That(exception, Is.Not.Null);
            Assert.That(exception!.StatusCode, Is.EqualTo(statusCode));
            Assert.That(exception.Message, Is.EqualTo(expectedDetail));
        });
    }

    private static HttpClient CreateHttpClient(HttpMessageHandler handler) =>
        new(handler)
        {
            BaseAddress = new Uri("http://horoscopeservice.test/")
        };

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json) =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            : this(request => Task.FromResult(responder(request)))
        {
        }

        public StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            _responder(request);
    }
}
