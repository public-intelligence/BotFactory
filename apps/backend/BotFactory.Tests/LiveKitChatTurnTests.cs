using System.Net;
using System.Text;
using System.Text.Json;
using BotFactory.Core.Entities;
using BotFactory.Core.Services;
using BotFactory.Core.Tenancy;
using BotFactory.Core.Tools;
using BotFactory.Infrastructure.Data;
using BotFactory.Infrastructure.Services;
using BotFactory.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BotFactory.Tests;

[Collection("LiveKitTurn")]
public class LiveKitChatTurnTests
{
    private readonly LiveKitWebApplicationFactory _factory;

    public LiveKitChatTurnTests(LiveKitWebApplicationFactory factory) => _factory = factory;

    private static WebApplicationFactory<Program> WithTurnGemini(
        LiveKitWebApplicationFactory baseFactory,
        HttpMessageHandler geminiHandler,
        int maxToolIterations = 2,
        string fallbackMessage = "Lo siento, no pude procesar eso.",
        int firstByteTimeoutSeconds = 10)
    {
        return baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IOptions<GeminiChatOptions>>();
                services.AddSingleton(Options.Create(new GeminiChatOptions
                {
                    MaxToolIterations = maxToolIterations,
                    FallbackMessage = fallbackMessage,
                    RetryDelayMilliseconds = 0,
                    FirstByteTimeoutSeconds = firstByteTimeoutSeconds,
                }));

                services.RemoveAll<GeminiChatService>();
                services.AddScoped<GeminiChatService>(sp =>
                {
                    var http = new HttpClient(geminiHandler) { Timeout = TimeSpan.FromSeconds(30) };
                    return new GeminiChatService(
                        http,
                        sp.GetRequiredService<IAppSettingService>(),
                        sp.GetRequiredService<IOptions<GeminiChatOptions>>(),
                        sp.GetRequiredService<ILogger<GeminiChatService>>(),
                        sp.GetRequiredService<IToolRegistry>());
                });
            });
        });
    }

    private sealed class SseQueueHandler : HttpMessageHandler
    {
        private readonly Queue<string> _streamBodies = new();

        public void EnqueueStream(string sseBody) => _streamBodies.Enqueue(sseBody);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("streamGenerateContent", StringComparison.Ordinal))
            {
                var body = _streamBodies.Count > 0
                    ? _streamBodies.Dequeue()
                    : "data: {\"candidates\":[]}\n\n";

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "text/event-stream"),
                });
            }

            if (path.Contains("generateContent", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"candidates":[{"content":{"parts":[{"text":"SUM"}]}}]}""",
                        Encoding.UTF8,
                        "application/json"),
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    /// <summary>Like <see cref="SseQueueHandler"/> but also records every request body.</summary>
    private sealed class CapturingSseHandler : HttpMessageHandler
    {
        private readonly Queue<string> _streamBodies = new();
        public List<string> RequestBodies { get; } = [];

        public void EnqueueStream(string sseBody) => _streamBodies.Enqueue(sseBody);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Content is not null)
                RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));

            if (request.RequestUri!.AbsolutePath.Contains("streamGenerateContent", StringComparison.Ordinal))
            {
                var body = _streamBodies.Count > 0
                    ? _streamBodies.Dequeue()
                    : "data: {\"candidates\":[]}\n\n";

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "text/event-stream"),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private static async Task<int> SeedConversationAsync(BotFactoryDbContext db, ITenantContextSetter tenant, Action<Bot>? configureBot = null)
    {
        tenant.SetTenant(DbSeeder.SuperAdminOrgId);

        var bot = new Bot
        {
            BotName = "LiveKit Turn Bot",
            UrlSlug = $"lk-{Guid.NewGuid():N}",
            PublishedState = "draft",
            MasterPrompt = "You are a test bot.",
        };
        configureBot?.Invoke(bot);
        db.Bots.Add(bot);
        await db.SaveChangesAsync();

        var conv = new Conversation
        {
            BotId = bot.Id,
            UserId = "turn-tester",
            Status = ConversationStatus.Active,
        };
        db.Conversations.Add(conv);
        await db.SaveChangesAsync();

        return conv.Id;
    }

    [Fact]
    public async Task ChatTurn_TextOnly_PersistsUserAndAssistant_NoToolRows()
    {
        var handler = new SseQueueHandler();
        handler.EnqueueStream(
            """
            data: {"candidates":[{"content":{"parts":[{"text":"Hello"}]}}]}

            """);

        using var app = WithTurnGemini(_factory, handler);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        var client = app.CreateClient();
        // /livekit/* is gated by the agent shared secret (appsettings.Development.json).
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(new { conversationId = convId, text = "Hi", turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var sse = await response.Content.ReadAsStringAsync();
        Assert.Contains("data: Hello", sse, StringComparison.Ordinal);

        using var verifyScope = app.Services.CreateScope();
        var vdb = verifyScope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var messages = await vdb.Messages
            .IgnoreQueryFilters()
            .Where(m => m.ConversationId == convId)
            .OrderBy(m => m.Id)
            .ToListAsync();

        Assert.True(messages.Count >= 2);
        Assert.Equal(MessageRole.User, messages[^2].Role);
        Assert.Equal("Hi", messages[^2].Content);
        Assert.Equal(MessageRole.Assistant, messages[^1].Role);
        Assert.Equal("Hello", messages[^1].Content);
        Assert.Equal("gemini", messages[^1].Provider);
        Assert.DoesNotContain(messages, m => m.Role == MessageRole.Tool);
    }

    [Fact]
    public async Task ChatTurn_DanglingUserFromCancelledTurn_DroppedFromHistory()
    {
        var handler = new CapturingSseHandler();
        handler.EnqueueStream(
            """
            data: {"candidates":[{"content":{"parts":[{"text":"Respuesta"}]}}]}

            """);

        using var app = WithTurnGemini(_factory, handler);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        // Simulate a prior turn cancelled mid-flight (barge-in / superseded): the
        // user message was persisted but no assistant reply followed it.
        db.Messages.Add(new Message
        {
            ConversationId = convId,
            Role = MessageRole.User,
            Content = "PREGUNTA_ABANDONADA_ZZ",
        });
        await db.SaveChangesAsync();

        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(
            new { conversationId = convId, text = "nueva pregunta actual", turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));

        response.EnsureSuccessStatusCode();

        // No tool call -> exactly one Gemini pass. The abandoned, unanswered
        // question must NOT be sent (it would sit right before the current
        // question as a second consecutive user turn); the current question must.
        var geminiBody = Assert.Single(handler.RequestBodies);
        Assert.DoesNotContain("PREGUNTA_ABANDONADA_ZZ", geminiBody, StringComparison.Ordinal);
        Assert.Contains("nueva pregunta actual", geminiBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChatTurn_FunctionCallThenText_PersistsToolRows()
    {
        var handler = new SseQueueHandler();
        handler.EnqueueStream(
            """
            data: {"candidates":[{"content":{"parts":[{"functionCall":{"name":"kb_search","args":{"query":"q"}}}]}}]}

            """);
        handler.EnqueueStream(
            """
            data: {"candidates":[{"content":{"parts":[{"text":"From KB"}]}}]}

            """);

        using var app = WithTurnGemini(_factory, handler);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        var client = app.CreateClient();
        // /livekit/* is gated by the agent shared secret (appsettings.Development.json).
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(new { conversationId = convId, text = "Search please", turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));

        response.EnsureSuccessStatusCode();
        var sse = await response.Content.ReadAsStringAsync();
        Assert.Contains("From KB", sse, StringComparison.Ordinal);

        using var verifyScope = app.Services.CreateScope();
        var vdb = verifyScope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var messages = await vdb.Messages
            .IgnoreQueryFilters()
            .Where(m => m.ConversationId == convId)
            .OrderBy(m => m.Id)
            .ToListAsync();

        var toolRows = messages.Where(m => m.Role == MessageRole.Tool).ToList();
        Assert.Equal(2, toolRows.Count);
        Assert.All(toolRows, m => Assert.Equal(ChatMessageProviders.GeminiTool, m.Provider));
        Assert.Equal("From KB", messages[^1].Content);
    }

    [Fact]
    public async Task ChatTurn_GroundedOnly_WhenNoKbHits_StreamsGroundedMessage()
    {
        var handler = new SseQueueHandler();
        handler.EnqueueStream(
            """
            data: {"candidates":[{"content":{"parts":[{"functionCall":{"name":"kb_search","args":{"query":"x"}}}]}}]}

            """);

        using var app = WithTurnGemini(_factory, handler);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant, b =>
        {
            b.GroundedOnlyMessage = "USE_GROUNDED_ONLY";
            b.SimilarityThreshold = 0.01;
        });

        var client = app.CreateClient();
        // /livekit/* is gated by the agent shared secret (appsettings.Development.json).
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(new { conversationId = convId, text = "Need docs", turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));

        response.EnsureSuccessStatusCode();
        var sse = await response.Content.ReadAsStringAsync();
        Assert.Contains("USE_GROUNDED_ONLY", sse, StringComparison.Ordinal);

        using var verifyScope = app.Services.CreateScope();
        var vdb = verifyScope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var assistant = await vdb.Messages
            .IgnoreQueryFilters()
            .Where(m => m.ConversationId == convId && m.Role == MessageRole.Assistant)
            .OrderByDescending(m => m.Id)
            .FirstAsync();

        Assert.Equal("USE_GROUNDED_ONLY", assistant.Content);
        Assert.Equal(ChatMessageProviders.GeminiGroundedOnly, assistant.Provider);
    }

    [Fact]
    public async Task ChatTurn_ModelInsistsOnToolsAfterTheCap_StreamsFallback()
    {
        // Cap of 1: the first call runs, the second exceeds the budget, so the last
        // pass forbids tools (NONE). A model that still answers with a function call
        // gets nothing more: the turn ends, and with no text the fallback is spoken.
        var handler = new SseQueueHandler();
        var fcLine =
            """
            data: {"candidates":[{"content":{"parts":[{"functionCall":{"name":"kb_search","args":{"query":"x"}}}]}}]}

            """;
        handler.EnqueueStream(fcLine);
        handler.EnqueueStream(fcLine);
        handler.EnqueueStream(fcLine);

        using var app = WithTurnGemini(_factory, handler, maxToolIterations: 1, fallbackMessage: "FALLBACK_CAP");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        var client = app.CreateClient();
        // /livekit/* is gated by the agent shared secret (appsettings.Development.json).
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(new { conversationId = convId, text = "Loop", turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));

        response.EnsureSuccessStatusCode();
        var sse = await response.Content.ReadAsStringAsync();
        Assert.Contains("FALLBACK_CAP", sse, StringComparison.Ordinal);

        using var verifyScope = app.Services.CreateScope();
        var vdb = verifyScope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var assistant = await vdb.Messages
            .IgnoreQueryFilters()
            .Where(m => m.ConversationId == convId && m.Role == MessageRole.Assistant)
            .OrderByDescending(m => m.Id)
            .FirstAsync();

        Assert.Equal("FALLBACK_CAP", assistant.Content);
        Assert.Equal("gemini-fallback", assistant.Provider);
    }

    [Fact]
    public async Task ChatTurn_EmptyModelResponse_StreamsFallback()
    {
        var handler = new SseQueueHandler();
        // Stream with no text parts at all — the model "answers" nothing.
        handler.EnqueueStream("data: {\"candidates\":[]}\n\n");

        using var app = WithTurnGemini(_factory, handler, fallbackMessage: "FALLBACK_EMPTY");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        var client = app.CreateClient();
        // /livekit/* is gated by the agent shared secret (appsettings.Development.json).
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(new { conversationId = convId, text = "Hola", turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));

        response.EnsureSuccessStatusCode();
        var sse = await response.Content.ReadAsStringAsync();
        Assert.Contains("FALLBACK_EMPTY", sse, StringComparison.Ordinal);

        using var verifyScope = app.Services.CreateScope();
        var vdb = verifyScope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var assistant = await vdb.Messages
            .IgnoreQueryFilters()
            .Where(m => m.ConversationId == convId && m.Role == MessageRole.Assistant)
            .OrderByDescending(m => m.Id)
            .FirstAsync();

        Assert.Equal("FALLBACK_EMPTY", assistant.Content);
        Assert.Equal("gemini-fallback", assistant.Provider);
    }

    [Fact]
    public async Task ChatTurn_WhitespaceOnlyModelResponse_StreamsFallback()
    {
        var handler = new SseQueueHandler();
        // The model streams only whitespace — audibly identical to silence.
        handler.EnqueueStream(
            "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"  \"}]}}]}\n\n"
            + "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\" \"}]}}]}\n\n");

        using var app = WithTurnGemini(_factory, handler, fallbackMessage: "FALLBACK_WS");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(new { conversationId = convId, text = "Hola", turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));

        response.EnsureSuccessStatusCode();
        var sse = await response.Content.ReadAsStringAsync();
        Assert.Contains("FALLBACK_WS", sse, StringComparison.Ordinal);

        using var verifyScope = app.Services.CreateScope();
        var vdb = verifyScope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var assistant = await vdb.Messages
            .IgnoreQueryFilters()
            .Where(m => m.ConversationId == convId && m.Role == MessageRole.Assistant)
            .OrderByDescending(m => m.Id)
            .FirstAsync();

        Assert.Equal("FALLBACK_WS", assistant.Content);
        Assert.Equal("gemini-fallback", assistant.Provider);
    }

    [Fact]
    public async Task ChatTurn_CandidatesWithoutParts_StreamsFallback()
    {
        var handler = new SseQueueHandler();
        // 200 with a candidate that carries no parts (e.g. safety-blocked).
        handler.EnqueueStream("data: {\"candidates\":[{\"content\":{\"parts\":[]}}]}\n\n");

        using var app = WithTurnGemini(_factory, handler, fallbackMessage: "FALLBACK_NOPARTS");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(new { conversationId = convId, text = "Hola", turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));

        response.EnsureSuccessStatusCode();
        var sse = await response.Content.ReadAsStringAsync();
        Assert.Contains("FALLBACK_NOPARTS", sse, StringComparison.Ordinal);

        using var verifyScope = app.Services.CreateScope();
        var vdb = verifyScope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var assistant = await vdb.Messages
            .IgnoreQueryFilters()
            .Where(m => m.ConversationId == convId && m.Role == MessageRole.Assistant)
            .OrderByDescending(m => m.Id)
            .FirstAsync();

        Assert.Equal("FALLBACK_NOPARTS", assistant.Content);
        Assert.Equal("gemini-fallback", assistant.Provider);
    }

    private sealed class GeminiHttpErrorHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        public GeminiHttpErrorHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.Contains("streamGenerateContent", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(_status)
                {
                    Content = new StringContent(_body, Encoding.UTF8, "application/json"),
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    [Fact]
    public async Task ChatTurn_Gemini429_StreamsProviderErrorFallbackAndTelemetry()
    {
        var handler = new GeminiHttpErrorHandler(
            HttpStatusCode.TooManyRequests,
            """{"error":{"status":"RESOURCE_EXHAUSTED","message":"Quota exceeded"}}""");

        using var app = WithTurnGemini(_factory, handler, fallbackMessage: "FALLBACK_QUOTA");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        var client = app.CreateClient();
        // /livekit/* is gated by the agent shared secret (appsettings.Development.json).
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(new { conversationId = convId, text = "Hola", turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));

        response.EnsureSuccessStatusCode();
        var sse = await response.Content.ReadAsStringAsync();
        Assert.Contains("event: provider_error", sse, StringComparison.Ordinal);
        Assert.Contains("gemini_quota_exceeded", sse, StringComparison.Ordinal);
        // A spent quota says so, in words the visitor can act on, instead of the generic fallback.
        Assert.Contains(ProviderErrorClassifier.UserMessageBusy, sse, StringComparison.Ordinal);
        Assert.DoesNotContain("FALLBACK_QUOTA", sse, StringComparison.Ordinal);

        using var verifyScope = app.Services.CreateScope();
        var vdb = verifyScope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var llmError = await vdb.TelemetryEvents
            .IgnoreQueryFilters()
            .Where(e => e.ConversationId == convId && e.EventName == "llm_error")
            .OrderByDescending(e => e.Id)
            .FirstAsync();

        Assert.Contains("Gemini", llmError.Summary!, StringComparison.Ordinal);

        // The call failed before Gemini counted anything: llm_error covers it, and an
        // llm_usage row with no numbers would only be noise.
        Assert.Empty(await TelemetryOfAsync(app, convId, "llm_usage"));
    }

    /// <summary>
    /// Answers each Gemini call from a script of (status, body) and records every
    /// request body, so a test can drive errors, retries and multi-pass turns.
    /// </summary>
    private sealed class ScriptedGeminiHandler : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body, TimeSpan Delay)> _script = new();
        public List<string> RequestBodies { get; } = [];

        public void Enqueue(string sseBody) => _script.Enqueue((HttpStatusCode.OK, sseBody, TimeSpan.Zero));

        public void EnqueueError(HttpStatusCode status, string body = "{}") =>
            _script.Enqueue((status, body, TimeSpan.Zero));

        /// <summary>Gemini sits on the request for <paramref name="delay"/> before answering.</summary>
        public void EnqueueSlow(TimeSpan delay, string sseBody) =>
            _script.Enqueue((HttpStatusCode.OK, sseBody, delay));

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (!request.RequestUri!.AbsolutePath.Contains("streamGenerateContent", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            if (request.Content is not null)
                RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));

            var (status, body, delay) = _script.Count > 0
                ? _script.Dequeue()
                : (HttpStatusCode.OK, "data: {\"candidates\":[]}\n\n", TimeSpan.Zero);
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, cancellationToken);
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(
                    body,
                    Encoding.UTF8,
                    status == HttpStatusCode.OK ? "text/event-stream" : "application/json"),
            };
        }
    }

    private static string TextStream(string text, string finishReason = "STOP") =>
        "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":" + JsonSerializer.Serialize(text)
        + "}]},\"finishReason\":\"" + finishReason + "\"}]}\n\n";

    private static string CallsStream(params string[] names) =>
        "data: {\"candidates\":[{\"content\":{\"parts\":["
        + string.Join(",", names.Select((n, i) =>
            "{\"functionCall\":{\"name\":\"" + n + "\",\"args\":{\"query\":\"q" + i + "\"}}}"))
        + "]},\"finishReason\":\"STOP\"}]}\n\n";

    private static string ToolChoiceOf(string requestBody)
    {
        using var doc = JsonDocument.Parse(requestBody);
        return doc.RootElement.GetProperty("toolConfig").GetProperty("functionCallingConfig").GetProperty("mode").GetString()!;
    }

    private static async Task<List<Message>> MessagesOfAsync(WebApplicationFactory<Program> app, int convId)
    {
        using var scope = app.Services.CreateScope();
        var vdb = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        return await vdb.Messages
            .IgnoreQueryFilters()
            .Where(m => m.ConversationId == convId)
            .OrderBy(m => m.Id)
            .ToListAsync();
    }

    private async Task<(WebApplicationFactory<Program> App, int ConvId)> AppWithConversationAsync(
        ScriptedGeminiHandler handler,
        int maxToolIterations = 6,
        string fallbackMessage = "FALLBACK_P2",
        int firstByteTimeoutSeconds = 10,
        Action<Bot>? configureBot = null)
    {
        var app = WithTurnGemini(
            _factory,
            handler,
            maxToolIterations: maxToolIterations,
            fallbackMessage: fallbackMessage,
            firstByteTimeoutSeconds: firstByteTimeoutSeconds);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        return (app, await SeedConversationAsync(db, tenant, configureBot));
    }

    // The `userMessage` of the turn's provider_error event: what the app is told to show.
    private static string? ProviderErrorUserMessage(string sse)
    {
        var data = sse.Split('\n')
            .SkipWhile(l => !l.StartsWith("event: provider_error", StringComparison.Ordinal))
            .Skip(1)
            .First(l => l.StartsWith("data: ", StringComparison.Ordinal))[6..];
        return JsonDocument.Parse(data).RootElement.GetProperty("userMessage").GetString();
    }

    // The words of the spoken answer: what the agent receives on the stream, frames joined. The data of a named
    // event (provider_error…) is not a word to say, so only the plain `data:` frames count.
    private static string SpokenText(string sse) =>
        string.Concat(sse.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Where(block => !block.StartsWith("event: ", StringComparison.Ordinal))
            .SelectMany(block => block.Split('\n'))
            .Where(l => l.StartsWith("data: ", StringComparison.Ordinal))
            .Select(l => l[6..]));

    [Fact]
    public async Task ChatTurn_ThePronunciationRulesApplyToWhatIsSpoken_NotToWhatIsStored()
    {
        // «ABC» is written; the voice should say «a, be, ce». The chat (the stored message) keeps ABC.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(TextStream("Puede ir al Punto ABC mañana, o llamar al ABC."));

        var (app, convId) = await AppWithConversationAsync(
            handler, configureBot: b => b.PronunciationRules = "ABC → a, be, ce");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Equal("Puede ir al Punto a, be, ce mañana, o llamar al a, be, ce.", SpokenText(sse));
        Assert.Equal("Puede ir al Punto ABC mañana, o llamar al ABC.", (await MessagesOfAsync(app, convId))[^1].Content);
    }

    [Fact]
    public async Task ChatTurn_AWrittenFormInsideALink_IsNotPronounced_TheLinkIsDroppedFirst()
    {
        // The rule «ABC» must not turn the «abc» of a link into «a, be, ce»: links are taken out of
        // the spoken text before the rules apply, and the word outside the link is still pronounced.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(TextStream("Visite https://www.abc.do/tramites o vaya al Punto ABC."));

        var (app, convId) = await AppWithConversationAsync(
            handler, configureBot: b => b.PronunciationRules = "ABC → a, be, ce");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        var spoken = SpokenText(sse);
        Assert.Equal("Visite o vaya al Punto a, be, ce.", spoken);
        Assert.DoesNotContain("tramites", spoken, StringComparison.Ordinal);
        Assert.Equal("Visite https://www.abc.do/tramites o vaya al Punto ABC.", (await MessagesOfAsync(app, convId))[^1].Content);
    }

    [Fact]
    public async Task ChatTurn_WithoutPronunciationRules_TheSpokenTextIsUntouched()
    {
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(TextStream("Puede ir al Punto ABC mañana."));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Equal("Puede ir al Punto ABC mañana.", SpokenText(sse));
    }

    [Fact]
    public async Task ChatTurn_ARuleSplitAcrossTheStreamedChunks_IsStillApplied()
    {
        // Gemini streams in pieces; «Punto ABC» arrives cut in the middle.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(
            "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"Vaya al Punto A\"}]}}]}\n\n"
            + "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"BC hoy.\"}]},\"finishReason\":\"STOP\"}]}\n\n");

        var (app, convId) = await AppWithConversationAsync(
            handler, configureBot: b => b.PronunciationRules = "Punto ABC → punto a be ce");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Equal("Vaya al punto a be ce hoy.", SpokenText(sse));
        Assert.Equal("Vaya al Punto ABC hoy.", (await MessagesOfAsync(app, convId))[^1].Content);
    }

    [Fact]
    public async Task ChatTurn_SeveralCallsInOneAnswer_AllRunInOnePass()
    {
        // A multi-question message: the model asks for three lookups at once. All three
        // must run before the next Gemini call (before, only the first one ran and each
        // question cost a whole extra pass).
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(CallsStream("kb_search", "kb_search", "kb_search"));
        handler.Enqueue(TextStream("Tres respuestas juntas."));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Tres preguntas");

        Assert.Contains("Tres respuestas juntas.", sse, StringComparison.Ordinal);
        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal(3, CountOccurrences(handler.RequestBodies[1], "\"functionResponse\""));

        var messages = await MessagesOfAsync(app, convId);
        Assert.Equal(6, messages.Count(m => m.Role == MessageRole.Tool));
        Assert.Equal("gemini", messages[^1].Provider);

        var completed = Assert.Single(await TelemetryOfAsync(app, convId, "backend_completed"));
        using var turn = JsonDocument.Parse(completed.Data!);
        Assert.Equal(3, turn.RootElement.GetProperty("toolCount").GetInt32());
        Assert.False(turn.RootElement.GetProperty("toolCapReached").GetBoolean());
    }

    [Fact]
    public async Task ChatTurn_Gemini3Call_NextRequestEchoesThoughtSignatureAndId()
    {
        // Since 1 Dec 2026 Google serves gemini-2.5-flash with gemini-3.5-flash-lite, which
        // rejects the second call of a tool turn with 400 «Function call is missing a
        // thought_signature» unless the call goes back with its signature, and answers
        // empty unless the response carries the call's id.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(
            "data: {\"candidates\":[{\"content\":{\"parts\":[{\"functionCall\":{\"id\":\"call-1\",\"name\":\"kb_search\",\"args\":{\"query\":\"pasaporte\"}},\"thoughtSignature\":\"SIG-A\"}]},\"finishReason\":\"STOP\"}]}\n\n");
        handler.Enqueue(TextStream("Para el pasaporte necesita su cédula."));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "¿Cómo saco el pasaporte?");

        Assert.Contains("Para el pasaporte necesita su cédula.", sse, StringComparison.Ordinal);
        Assert.Equal(2, handler.RequestBodies.Count);
        var parts = ToolPartsOf(handler.RequestBodies[1]);
        Assert.Equal(2, parts.Count);

        var (callPart, callRole) = parts[0];
        Assert.Equal("model", callRole);
        Assert.Equal("SIG-A", callPart.GetProperty("thoughtSignature").GetString());
        Assert.Equal("call-1", callPart.GetProperty("functionCall").GetProperty("id").GetString());
        Assert.Equal("kb_search", callPart.GetProperty("functionCall").GetProperty("name").GetString());

        var (responsePart, responseRole) = parts[1];
        Assert.Equal("user", responseRole);
        Assert.Equal("call-1", responsePart.GetProperty("functionResponse").GetProperty("id").GetString());
        Assert.Equal("kb_search", responsePart.GetProperty("functionResponse").GetProperty("name").GetString());
    }

    [Fact]
    public async Task ChatTurn_Gemini3ParallelCalls_EchoTheFirstSignature_AndEveryId_InOrder()
    {
        // Parallel calls: only the first is signed. Calls go back together, then the
        // responses together (interleaving them is a 400).
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(
            "data: {\"candidates\":[{\"content\":{\"parts\":["
            + "{\"functionCall\":{\"id\":\"c1\",\"name\":\"kb_search\",\"args\":{\"query\":\"a\"}},\"thoughtSignature\":\"SIG-A\"},"
            + "{\"functionCall\":{\"id\":\"c2\",\"name\":\"kb_search\",\"args\":{\"query\":\"b\"}}}"
            + "]},\"finishReason\":\"STOP\"}]}\n\n");
        handler.Enqueue(TextStream("Dos respuestas."));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        await PostTurnAsync(app, convId, "Dos preguntas");

        var parts = ToolPartsOf(handler.RequestBodies[1]);
        Assert.Equal(new[] { "model", "model", "user", "user" }, parts.Select(p => p.Role).ToArray());
        Assert.Equal("SIG-A", parts[0].Part.GetProperty("thoughtSignature").GetString());
        Assert.False(parts[1].Part.TryGetProperty("thoughtSignature", out var _sig));
        Assert.Equal("c1", parts[0].Part.GetProperty("functionCall").GetProperty("id").GetString());
        Assert.Equal("c2", parts[1].Part.GetProperty("functionCall").GetProperty("id").GetString());
        Assert.Equal("c1", parts[2].Part.GetProperty("functionResponse").GetProperty("id").GetString());
        Assert.Equal("c2", parts[3].Part.GetProperty("functionResponse").GetProperty("id").GetString());
    }

    [Fact]
    public async Task ChatTurn_CallWithoutIdOrSignature_GoesBackAsBefore()
    {
        // A model that neither signs nor numbers its calls (Gemini 2.5) gets exactly the
        // request it got before: no thoughtSignature, no id.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(CallsStream("kb_search"));
        handler.Enqueue(TextStream("Listo."));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        await PostTurnAsync(app, convId, "Hola");

        var parts = ToolPartsOf(handler.RequestBodies[1]);
        Assert.Equal(2, parts.Count);
        Assert.False(parts[0].Part.TryGetProperty("thoughtSignature", out var _sig));
        Assert.False(parts[0].Part.GetProperty("functionCall").TryGetProperty("id", out var _id));
        Assert.False(parts[1].Part.GetProperty("functionResponse").TryGetProperty("id", out var _responseId));
    }

    [Fact]
    public async Task ChatTurn_ToolCapReached_AnswersWithWhatWasGathered_InsteadOfFallback()
    {
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(CallsStream("kb_search", "kb_search", "kb_search"));
        handler.Enqueue(TextStream("Le respondo con lo que pude consultar."));

        var (app, convId) = await AppWithConversationAsync(handler, maxToolIterations: 2, fallbackMessage: "FALLBACK_CAP2");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Tres preguntas");

        Assert.Contains("Le respondo con lo que pude consultar.", sse, StringComparison.Ordinal);
        Assert.DoesNotContain("FALLBACK_CAP2", sse, StringComparison.Ordinal);

        // Two of the three ran; the last pass forbade tools and told the model why.
        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal(2, CountOccurrences(handler.RequestBodies[1], "\"functionResponse\""));
        Assert.Equal("NONE", ToolChoiceOf(handler.RequestBodies[1]));
        Assert.Contains("límite de consultas", Unescaped(handler.RequestBodies[1]), StringComparison.Ordinal);
        Assert.Contains("Quedó sin consultar: kb_search", Unescaped(handler.RequestBodies[1]), StringComparison.Ordinal);

        var messages = await MessagesOfAsync(app, convId);
        Assert.Equal(4, messages.Count(m => m.Role == MessageRole.Tool));
        Assert.Equal("gemini", messages[^1].Provider);
        Assert.Single(await TelemetryOfAsync(app, convId, "tool_cap_reached"));
    }

    [Fact]
    public async Task ChatTurn_UnknownTool_IsAnsweredAsAFunctionError_NotAFailedTurn()
    {
        // Observed in production: the model asked for "places", which the bot lacks,
        // and the exception ended the turn in the fallback message.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(CallsStream("places"));
        handler.Enqueue(TextStream("No puedo consultar eso en este momento."));

        var (app, convId) = await AppWithConversationAsync(handler, fallbackMessage: "FALLBACK_UNKNOWN");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "¿Dónde queda?");

        Assert.Contains("No puedo consultar eso en este momento.", sse, StringComparison.Ordinal);
        Assert.DoesNotContain("FALLBACK_UNKNOWN", sse, StringComparison.Ordinal);
        Assert.Contains("herramienta_inexistente", handler.RequestBodies[1], StringComparison.Ordinal);
        Assert.Single(await TelemetryOfAsync(app, convId, "tool_call_unknown"));
        Assert.Equal("gemini", (await MessagesOfAsync(app, convId))[^1].Provider);
    }

    [Fact]
    public async Task ChatTurn_Gemini503ThenOk_RetriesOnceAndAnswers()
    {
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueError(HttpStatusCode.ServiceUnavailable, """{"error":{"status":"UNAVAILABLE"}}""");
        handler.Enqueue(TextStream("Respuesta tras reintentar."));

        var (app, convId) = await AppWithConversationAsync(handler, fallbackMessage: "FALLBACK_UNAVAILABLE");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Contains("Respuesta tras reintentar.", sse, StringComparison.Ordinal);
        Assert.DoesNotContain("FALLBACK_UNAVAILABLE", sse, StringComparison.Ordinal);
        Assert.DoesNotContain("event: provider_error", sse, StringComparison.Ordinal);
        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Single(await TelemetryOfAsync(app, convId, "llm_retry"));
        Assert.Equal("gemini", (await MessagesOfAsync(app, convId))[^1].Provider);
    }

    [Fact]
    public async Task ChatTurn_Gemini503Twice_FallsBackAfterOneRetryOnly()
    {
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueError(HttpStatusCode.ServiceUnavailable);
        handler.EnqueueError(HttpStatusCode.ServiceUnavailable);
        handler.Enqueue(TextStream("No debe usarse."));

        var (app, convId) = await AppWithConversationAsync(handler, fallbackMessage: "FALLBACK_TWICE");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Contains("FALLBACK_TWICE", sse, StringComparison.Ordinal);
        Assert.DoesNotContain("No debe usarse.", sse, StringComparison.Ordinal);
        Assert.Equal(2, handler.RequestBodies.Count);
    }

    // What Google sent on 2026-11-04 when the per-minute input-token quota ran out.
    private static string QuotaBody(string retryDelay) =>
        "{\"error\":{\"code\":429,\"status\":\"RESOURCE_EXHAUSTED\",\"details\":["
        + "{\"@type\":\"type.googleapis.com/google.rpc.RetryInfo\",\"retryDelay\":\"" + retryDelay + "\"}]}}";

    [Theory]
    [InlineData("57s")]
    [InlineData("2s")]
    [InlineData("0s")]
    [InlineData(null)]
    public async Task ChatTurn_QuotaError_IsNeverRetried_WhateverWaitItAsksFor(string? retryDelay)
    {
        // Observed under load: Google asked for 57 s, the retry 3 s later failed the same
        // way, and so did all ten retries seen, whatever wait they were given (0 s, 1 s, 5 s…):
        // the quota window does not empty in the seconds a retry can wait. The retry only added
        // seconds before the visitor read anything. The turn fails at once and says what is happening.
        var body = retryDelay is null
            ? """{"error":{"status":"RESOURCE_EXHAUSTED","message":"Quota exceeded"}}"""
            : QuotaBody(retryDelay);
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueError(HttpStatusCode.TooManyRequests, body);
        handler.Enqueue(TextStream("No debe usarse."));

        var (app, convId) = await AppWithConversationAsync(handler, fallbackMessage: "FALLBACK_NOT_FOR_QUOTA");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Single(handler.RequestBodies);
        Assert.Empty(await TelemetryOfAsync(app, convId, "llm_retry"));
        Assert.Contains(ProviderErrorClassifier.UserMessageBusy, sse, StringComparison.Ordinal);
        Assert.DoesNotContain("FALLBACK_NOT_FOR_QUOTA", sse, StringComparison.Ordinal);
        Assert.DoesNotContain("No debe usarse.", sse, StringComparison.Ordinal);
        Assert.Contains("event: provider_error", sse, StringComparison.Ordinal);

        var assistant = (await MessagesOfAsync(app, convId))[^1];
        Assert.Equal(ProviderErrorClassifier.UserMessageBusy, assistant.Content);
    }

    [Fact]
    public async Task ChatTurn_QuotaWithTheBotsOwnMessage_IsWhatTheVisitorReadsAndHears()
    {
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueError(HttpStatusCode.TooManyRequests, QuotaBody("57s"));

        var (app, convId) = await AppWithConversationAsync(
            handler, configureBot: b => b.QuotaMessage = "Mensaje de saturacion propio del bot.");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        // The answer in the chat, what the voice speaks and the error event's userMessage are one text.
        Assert.Equal("Mensaje de saturacion propio del bot.", SpokenText(sse));
        Assert.Equal("Mensaje de saturacion propio del bot.", (await MessagesOfAsync(app, convId))[^1].Content);
        Assert.Contains("event: provider_error", sse, StringComparison.Ordinal);
        Assert.Contains("\"userMessage\":\"Mensaje de saturacion propio del bot.\"", sse, StringComparison.Ordinal);
        Assert.DoesNotContain(ProviderErrorClassifier.UserMessageBusy, sse, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChatTurn_ErrorWithTheBotsOwnMessage_ReplacesTheServersFallback()
    {
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueError(HttpStatusCode.BadRequest, """{"error":{"status":"INVALID_ARGUMENT"}}""");

        var (app, convId) = await AppWithConversationAsync(
            handler, fallbackMessage: "FALLBACK_DEL_SERVIDOR", configureBot: b => b.ErrorMessage = "Mensaje de error propio del bot.");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Equal("Mensaje de error propio del bot.", SpokenText(sse));
        Assert.Equal("Mensaje de error propio del bot.", (await MessagesOfAsync(app, convId))[^1].Content);
        Assert.Contains("\"userMessage\":\"Mensaje de error propio del bot.\"", sse, StringComparison.Ordinal);
        Assert.DoesNotContain("FALLBACK_DEL_SERVIDOR", sse, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChatTurn_ATimeoutWithTheBotsOwnErrorMessage_SaysIt()
    {
        // Both attempts stall: the turn gives up, and the words are the bot's, not the server's.
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueSlow(TimeSpan.FromSeconds(30), TextStream("No debe usarse."));
        handler.EnqueueSlow(TimeSpan.FromSeconds(30), TextStream("No debe usarse."));

        var (app, convId) = await AppWithConversationAsync(
            handler, fallbackMessage: "FALLBACK_DEL_SERVIDOR", firstByteTimeoutSeconds: 1,
            configureBot: b => b.ErrorMessage = "Tiempo agotado, mensaje propio.");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Equal("Tiempo agotado, mensaje propio.", SpokenText(sse));
        Assert.Equal("Tiempo agotado, mensaje propio.", (await MessagesOfAsync(app, convId))[^1].Content);
    }

    [Fact]
    public async Task ChatTurn_ErrorWithoutAMessage_KeepsTheServersFallback()
    {
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueError(HttpStatusCode.BadRequest, """{"error":{"status":"INVALID_ARGUMENT"}}""");

        var (app, convId) = await AppWithConversationAsync(handler, fallbackMessage: "FALLBACK_DEL_SERVIDOR");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Equal("FALLBACK_DEL_SERVIDOR", (await MessagesOfAsync(app, convId))[^1].Content);
        // The event's JSON escapes the accents, so read the field rather than search the raw stream.
        Assert.Equal(ProviderErrorClassifier.UserMessageUnavailable, ProviderErrorUserMessage(sse));
    }

    [Fact]
    public async Task ChatTurn_QuotaError_RecordsTheWaitGoogleAskedFor()
    {
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueError(HttpStatusCode.TooManyRequests, QuotaBody("57s"));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        await PostTurnAsync(app, convId, "Hola");

        // The wait Google asked for is on the telemetry event, for whoever looks at the feed.
        var llmError = Assert.Single(await TelemetryOfAsync(app, convId, "llm_error"));
        using var data = JsonDocument.Parse(llmError.Data!);
        Assert.Equal("gemini_quota_exceeded", data.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(57, data.RootElement.GetProperty("retryAfterSeconds").GetInt32());
        Assert.Contains("57", llmError.Summary!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChatTurn_GeminiSitsOnTheRequest_IsCutAndRetriedOnce_InsteadOfWaitedFor()
    {
        // Observed: one call in about seventy sat on the request for 25-35 s and the visitor
        // waited the whole time. With the first-byte limit (1 s here, 10 s by default) the
        // call is cut and the retry, which Gemini answers at once, completes the turn.
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueSlow(TimeSpan.FromSeconds(30), TextStream("No debe usarse."));
        handler.Enqueue(TextStream("Respuesta del segundo intento."));

        var (app, convId) = await AppWithConversationAsync(handler, firstByteTimeoutSeconds: 1);
        using var _ = app;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"took {sw.Elapsed}");
        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Contains("Respuesta del segundo intento.", sse, StringComparison.Ordinal);
        Assert.DoesNotContain("No debe usarse.", sse, StringComparison.Ordinal);
        Assert.DoesNotContain("event: provider_error", sse, StringComparison.Ordinal);
        var retry = Assert.Single(await TelemetryOfAsync(app, convId, "llm_retry"));
        Assert.Contains("timeout", retry.Summary!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("within 1s", retry.Summary!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChatTurn_GeminiSitsOnBothAttempts_FallsBackAfterTwoCutsNotAMinute()
    {
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueSlow(TimeSpan.FromSeconds(30), TextStream("No debe usarse."));
        handler.EnqueueSlow(TimeSpan.FromSeconds(30), TextStream("No debe usarse."));

        var (app, convId) = await AppWithConversationAsync(handler, fallbackMessage: "FALLBACK_SLOW", firstByteTimeoutSeconds: 1);
        using var _ = app;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"took {sw.Elapsed}");
        Assert.Equal(2, handler.RequestBodies.Count);
        // Checked on the stored message: the voice sanitizer may split a marker across SSE frames.
        Assert.Equal("FALLBACK_SLOW", (await MessagesOfAsync(app, convId))[^1].Content);
        Assert.DoesNotContain("No debe usarse.", sse, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChatTurn_Gemini400_IsNotRetried()
    {
        // A malformed request fails the same way twice: retrying only adds latency.
        var handler = new ScriptedGeminiHandler();
        handler.EnqueueError(HttpStatusCode.BadRequest, """{"error":{"status":"INVALID_ARGUMENT"}}""");
        handler.Enqueue(TextStream("No debe usarse."));

        var (app, convId) = await AppWithConversationAsync(handler, fallbackMessage: "FALLBACK_BAD_REQUEST");
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Contains("FALLBACK_BAD_REQUEST", sse, StringComparison.Ordinal);
        Assert.Single(handler.RequestBodies);
        Assert.Empty(await TelemetryOfAsync(app, convId, "llm_retry"));
    }

    [Fact]
    public async Task ChatTurn_AnswerCutAtTheOutputLimit_IsContinuedOnce_SoNoDatumIsLeftHalf()
    {
        // Observed on staging: a six-question answer ended in "info@pgr.gob" because
        // Gemini hit the output limit. What was streamed stays; one more pass, with
        // tools forbidden, finishes it.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(TextStream("El correo es info@pgr.gob", finishReason: "MAX_TOKENS"));
        handler.Enqueue(TextStream(".do y el teléfono 809-533-3522."));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Datos de la Procuraduría");

        // The SSE is the spoken text (the voice sanitizer drops numbers and addresses);
        // the original, complete answer is what the conversation stores.
        Assert.Contains("El correo es", sse, StringComparison.Ordinal);
        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal("NONE", ToolChoiceOf(handler.RequestBodies[1]));
        Assert.Contains("se cortó por longitud", Unescaped(handler.RequestBodies[1]), StringComparison.Ordinal);
        Assert.Contains("El correo es info@pgr.gob", handler.RequestBodies[1], StringComparison.Ordinal);

        var messages = await MessagesOfAsync(app, convId);
        Assert.Equal("El correo es info@pgr.gob.do y el teléfono 809-533-3522.", messages[^1].Content);
        Assert.Single(await TelemetryOfAsync(app, convId, "llm_truncated"));

        var completed = Assert.Single(await TelemetryOfAsync(app, convId, "backend_completed"));
        using var turn = JsonDocument.Parse(completed.Data!);
        Assert.True(turn.RootElement.GetProperty("continued").GetBoolean());
    }

    [Fact]
    public async Task ChatTurn_RequestBlockedByGoogle_RecordsWhyTheAnswerIsEmpty()
    {
        // Google refuses the request: no candidate, only promptFeedback. The visitor gets the
        // error message; the event keeps Google's reason, for any bot.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue("data: {\"promptFeedback\":{\"blockReason\":\"PROHIBITED_CONTENT\"},"
                        + "\"usageMetadata\":{\"promptTokenCount\":900,\"totalTokenCount\":900}}\n\n");

        var (app, convId) = await AppWithConversationAsync(handler, fallbackMessage: "FALLBACK_BLOCKED");
        using var _ = app;
        await PostTurnAsync(app, convId, "Hola");

        Assert.Equal("FALLBACK_BLOCKED", (await MessagesOfAsync(app, convId))[^1].Content);
        var noAnswer = Assert.Single(await TelemetryOfAsync(app, convId, "llm_no_answer"));
        Assert.Contains("blockReason=PROHIBITED_CONTENT", noAnswer.Summary!, StringComparison.Ordinal);
        using var data = JsonDocument.Parse(noAnswer.Data!);
        Assert.Equal("PROHIBITED_CONTENT", data.RootElement.GetProperty("blockReason").GetString());

        var usage = Assert.Single(await TelemetryOfAsync(app, convId, "llm_usage"));
        Assert.Contains("blocked=PROHIBITED_CONTENT", usage.Summary!, StringComparison.Ordinal);
    }

    // Google refusing a call: a blocked request (CidPrueba, conversation 2404) or a withheld answer (TAINA, 2401).
    private const string RequestRefused =
        "data: {\"promptFeedback\":{\"blockReason\":\"PROHIBITED_CONTENT\"},"
        + "\"usageMetadata\":{\"promptTokenCount\":463,\"totalTokenCount\":463}}\n\n";

    private const string AnswerWithheld =
        "data: {\"candidates\":[{\"finishReason\":\"SAFETY\",\"safetyRatings\":["
        + "{\"category\":\"HARM_CATEGORY_DANGEROUS_CONTENT\",\"probability\":\"HIGH\",\"blocked\":true}]}]}\n\n";

    [Fact]
    public async Task Grounded_ForcedLookupRefusedByGoogle_IsRepeatedOnceWithoutForcing()
    {
        // TAINA, «Mi papá le pega a mi hermanito de 6 años»: Google refuses the call that forces
        // a lookup (PROHIBITED_CONTENT) and answers the same call when the lookup is not forced.
        // The answer comes from the bot's prompt, so it passes the gate.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(AnswerWithheld);
        handler.Enqueue(TextStream("Si hay peligro, llame al 911. Para denunciar el maltrato, llame a la línea 700."));

        var (app, convId) = await GroundedAppAsync(
            handler,
            masterPrompt: "Maltrato infantil: línea 700. Peligro inmediato: 911.");
        using var _ = app;
        await PostTurnAsync(app, convId, "Pregunta delicada");

        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal("ANY", ToolChoiceOf(handler.RequestBodies[0]));
        Assert.Equal("AUTO", ToolChoiceOf(handler.RequestBodies[1]));
        Assert.Equal(
            "Si hay peligro, llame al 911. Para denunciar el maltrato, llame a la línea 700.",
            (await MessagesOfAsync(app, convId))[^1].Content);

        var noAnswer = Assert.Single(await TelemetryOfAsync(app, convId, "llm_no_answer"));
        Assert.Contains("finishReason=SAFETY", noAnswer.Summary!, StringComparison.Ordinal);
        Assert.Contains("DANGEROUS_CONTENT=HIGH (bloqueó)", noAnswer.Summary!, StringComparison.Ordinal);
        Assert.Contains("consulta obligatoria (ANY)", noAnswer.Summary!, StringComparison.Ordinal);
        Assert.Contains("se repite sin consulta obligatoria", noAnswer.Summary!, StringComparison.Ordinal);
        using var data = JsonDocument.Parse(noAnswer.Data!);
        Assert.Equal("ANY", data.RootElement.GetProperty("toolMode").GetString());
        Assert.True(data.RootElement.GetProperty("retryUnforced").GetBoolean());

        using var turn = JsonDocument.Parse(Assert.Single(await TelemetryOfAsync(app, convId, "backend_completed")).Data!);
        Assert.True(turn.RootElement.GetProperty("unforcedRetry").GetBoolean());
        Assert.Equal("ok", turn.RootElement.GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Grounded_AnswerAfterTheRefusal_StillLosesAnInventedNumber()
    {
        // Not forcing the lookup relaxes nothing else: a number that is in no source stays out.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(RequestRefused);
        handler.Enqueue(TextStream("Busque ayuda de inmediato. Llame al 809-555-0000."));

        var (app, convId) = await GroundedAppAsync(handler);
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Pregunta delicada");

        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.DoesNotContain("555", sse, StringComparison.Ordinal);
        var answer = (await MessagesOfAsync(app, convId))[^1].Content;
        Assert.StartsWith("Busque ayuda de inmediato.", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("555", answer, StringComparison.Ordinal);
        Assert.EndsWith("SIN_RESPALDO", answer, StringComparison.Ordinal);
        Assert.Single(await TelemetryOfAsync(app, convId, "grounding_blocked"));
    }

    [Fact]
    public async Task Grounded_RefusedAgainWithoutForcing_GivesTheErrorMessage_AndIsNotRepeatedTwice()
    {
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(RequestRefused);
        handler.Enqueue(RequestRefused);

        var (app, convId) = await GroundedAppAsync(handler);
        using var _ = app;
        await PostTurnAsync(app, convId, "Pregunta delicada");

        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal("FALLBACK_GROUNDED", (await MessagesOfAsync(app, convId))[^1].Content);
        var refusals = await TelemetryOfAsync(app, convId, "llm_no_answer");
        Assert.Equal(2, refusals.Count);
        Assert.Contains(refusals, e => e.Summary!.Contains("con herramientas a su elección (AUTO)", StringComparison.Ordinal)
                                       && !e.Summary.Contains("se repite", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Grounded_ToolCallWrittenAsText_RunsAsTheCall_AndIsNeverShown()
    {
        // TAINA, conversation 1994: the forced lookup came back as the text of the call,
        // closing fence included, and the visitor read it as the answer.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(TextStream("default_api.kb_search(query=\"hospital publico Santiago\")\n```"));
        handler.Enqueue(TextStream("Hay hospitales públicos en Santiago."));

        var (app, convId) = await GroundedAppAsync(handler);
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Bonjou, kote m ka jwenn yon lopital piblik nan Santiago?");

        Assert.Equal(2, handler.RequestBodies.Count);
        // The second call carries the lookup as if the model had made it, and its result.
        var second = Unescaped(handler.RequestBodies[1]);
        Assert.Contains("\"functionCall\":{\"name\":\"kb_search\"", second, StringComparison.Ordinal);
        Assert.Contains("hospital publico Santiago", second, StringComparison.Ordinal);
        // Gemini 3+ did not sign a call it wrote as text: the documented dummy signature skips the check.
        var writtenCall = Assert.Single(ToolPartsOf(handler.RequestBodies[1]).Where(p => p.Role == "model")).Part;
        Assert.Equal(GeminiFunctionCall.SkipValidationSignature, writtenCall.GetProperty("thoughtSignature").GetString());
        Assert.Contains("\"functionResponse\"", second, StringComparison.Ordinal);

        Assert.DoesNotContain("default_api", sse, StringComparison.Ordinal);
        var messages = await MessagesOfAsync(app, convId);
        Assert.Equal("Hay hospitales públicos en Santiago.", messages[^1].Content);
        Assert.DoesNotContain(messages, m => m.Content.Contains("default_api", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Role == MessageRole.Tool && m.Content.Contains("kb_search", StringComparison.Ordinal));

        var asText = Assert.Single(await TelemetryOfAsync(app, convId, "tool_call_as_text"));
        Assert.Contains("se ejecutó como llamada", asText.Summary!, StringComparison.Ordinal);
        Assert.Empty(await TelemetryOfAsync(app, convId, "turn_without_tool"));
        using var turn = JsonDocument.Parse(Assert.Single(await TelemetryOfAsync(app, convId, "backend_completed")).Data!);
        Assert.Equal(1, turn.RootElement.GetProperty("writtenCalls").GetInt32());
        Assert.Equal(1, turn.RootElement.GetProperty("toolCount").GetInt32());
    }

    [Fact]
    public async Task ChatTurn_WrittenCallThatCannotBeRead_IsRepeatedOnce_AndNeverShown()
    {
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(TextStream("default_api.kb_search('hospital')"));
        handler.Enqueue(TextStream("Respuesta normal."));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Hola");

        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.DoesNotContain("default_api", sse, StringComparison.Ordinal);
        Assert.Equal("Respuesta normal.", (await MessagesOfAsync(app, convId))[^1].Content);
        var asText = Assert.Single(await TelemetryOfAsync(app, convId, "tool_call_as_text"));
        Assert.Contains("se repite la llamada", asText.Summary!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChatTurn_AnswerThatOnlyStartsLikeACall_IsDeliveredUnchanged()
    {
        // «de …» could begin «default_api.», so it waits a few characters, then goes out whole.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue("data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"de\"}]}}]}\n\n"
                        + "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\" acuerdo con su fuente, el trámite es gratis.\"}]},\"finishReason\":\"STOP\"}]}\n\n");

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        await PostTurnAsync(app, convId, "¿Cuánto cuesta?");

        Assert.Single(handler.RequestBodies);
        Assert.Equal("de acuerdo con su fuente, el trámite es gratis.", (await MessagesOfAsync(app, convId))[^1].Content);
        Assert.Empty(await TelemetryOfAsync(app, convId, "tool_call_as_text"));
    }

    [Fact]
    public async Task Grounded_ForcedLookupEmptyForAnotherReason_IsNotRepeated()
    {
        // Only a refusal by Google is repeated: an empty answer that ended normally is not.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue("data: {\"candidates\":[{\"finishReason\":\"STOP\"}]}\n\n");

        var (app, convId) = await GroundedAppAsync(handler);
        using var _ = app;
        await PostTurnAsync(app, convId, "Hola");

        Assert.Single(handler.RequestBodies);
        Assert.Equal("FALLBACK_GROUNDED", (await MessagesOfAsync(app, convId))[^1].Content);
        var noAnswer = Assert.Single(await TelemetryOfAsync(app, convId, "llm_no_answer"));
        Assert.Contains("finishReason=STOP", noAnswer.Summary!, StringComparison.Ordinal);
        Assert.DoesNotContain("se repite", noAnswer.Summary!, StringComparison.Ordinal);
    }

    /// <summary>
    /// The functionCall and functionResponse parts of a Gemini request, in order, each with
    /// the role of the content it belongs to.
    /// </summary>
    private static List<(JsonElement Part, string Role)> ToolPartsOf(string requestBody)
    {
        using var doc = JsonDocument.Parse(requestBody);
        var found = new List<(JsonElement, string)>();
        foreach (var content in doc.RootElement.GetProperty("contents").EnumerateArray())
        {
            var role = content.GetProperty("role").GetString()!;
            foreach (var part in content.GetProperty("parts").EnumerateArray())
            {
                if (part.TryGetProperty("functionCall", out _) || part.TryGetProperty("functionResponse", out _))
                    found.Add((part.Clone(), role));
            }
        }

        return found;
    }

    /// <summary>The request JSON with non-ASCII characters unescaped ("l\u00EDmite" → "límite").</summary>
    private static string Unescaped(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    [Fact]
    public async Task ChatTurn_LineBreaks_AreKeptForTheChat_AndFlattenedOnlyForVoice()
    {
        // A list is only a list if its line breaks survive. The stored message (what the
        // chat shows) keeps them; the voice SSE gets one line, as before, so no frame breaks.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(TextStream("Los requisitos son:\n- Cita impresa.\n- Cédula vigente.\n\nEl costo lo publica Pasaportes."));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "Requisitos del pasaporte");

        var stored = (await MessagesOfAsync(app, convId))[^1];
        Assert.Equal(MessageRole.Assistant, stored.Role);
        Assert.Equal("Los requisitos son:\n- Cita impresa.\n- Cédula vigente.\n\nEl costo lo publica Pasaportes.", stored.Content);

        // Every non-empty SSE line is a field or a comment: no stray text line from a '\n'.
        var lines = sse.Split('\n').Where(l => l.Length > 0).ToList();
        Assert.All(lines, l => Assert.True(
            l.StartsWith("data:", StringComparison.Ordinal)
            || l.StartsWith("event:", StringComparison.Ordinal)
            || l.StartsWith(':'),
            $"unexpected SSE line: {l}"));
        Assert.Contains("Cita impresa.", sse, StringComparison.Ordinal);
    }

    private async Task<(WebApplicationFactory<Program> App, int ConvId)> GroundedAppAsync(
        ScriptedGeminiHandler handler,
        string masterPrompt = "Eres un bot de prueba.",
        Action<BotFactoryDbContext, int>? seedHistory = null)
    {
        var app = WithTurnGemini(_factory, handler, fallbackMessage: "FALLBACK_GROUNDED");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant, b =>
        {
            b.RequireGrounding = true;
            b.GroundedOnlyMessage = "SIN_RESPALDO";
            b.MasterPrompt = masterPrompt;
        });
        if (seedHistory is not null)
        {
            seedHistory(db, convId);
            await db.SaveChangesAsync();
        }

        return (app, convId);
    }

    private static double TemperatureOf(string requestBody)
    {
        using var doc = JsonDocument.Parse(requestBody);
        return doc.RootElement.GetProperty("generationConfig").GetProperty("temperature").GetDouble();
    }

    [Fact]
    public async Task Grounded_FirstCallMustConsult_ThenTheModelIsFree_AtTheLowerTemperature()
    {
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(CallsStream("kb_search"));
        handler.Enqueue(TextStream("Puede hacerlo en línea."));

        var (app, convId) = await GroundedAppAsync(handler);
        using var _ = app;
        await PostTurnAsync(app, convId, "¿Cómo lo hago?");

        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal("ANY", ToolChoiceOf(handler.RequestBodies[0]));
        Assert.Equal("AUTO", ToolChoiceOf(handler.RequestBodies[1]));
        Assert.Equal(0.1, TemperatureOf(handler.RequestBodies[0]), 3);
        Assert.Equal("Puede hacerlo en línea.", (await MessagesOfAsync(app, convId))[^1].Content);
        // A lookup and an answer: nothing to report as «no answer».
        Assert.Empty(await TelemetryOfAsync(app, convId, "llm_no_answer"));
    }

    [Fact]
    public async Task Grounded_InventedPhone_NeverReachesTheUser_AndTheBotSaysItHasNoConfirmedData()
    {
        // The knowledge base found nothing; the model still "knows" a phone number.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(CallsStream("kb_search"));
        handler.Enqueue(TextStream("La oficina atiende de lunes a viernes. Llame al 809-555-0000 para más información."));

        var (app, convId) = await GroundedAppAsync(handler);
        using var _ = app;
        var sse = await PostTurnAsync(app, convId, "¿Cuál es el teléfono?");

        Assert.DoesNotContain("555", sse, StringComparison.Ordinal);
        var answer = (await MessagesOfAsync(app, convId))[^1];
        Assert.Equal("La oficina atiende de lunes a viernes. \n\nSIN_RESPALDO", answer.Content);

        var blocked = Assert.Single(await TelemetryOfAsync(app, convId, "grounding_blocked"));
        Assert.Contains("809-555-0000", blocked.Summary!, StringComparison.Ordinal);
        using var turn = JsonDocument.Parse(Assert.Single(await TelemetryOfAsync(app, convId, "backend_completed")).Data!);
        Assert.Equal(1, turn.RootElement.GetProperty("groundingBlocked").GetInt32());
    }

    [Fact]
    public async Task Grounded_DataThatIsInThePrompt_IsDelivered()
    {
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(CallsStream("kb_search"));
        handler.Enqueue(TextStream("Llame al 809-532-4233 o al *462."));

        var (app, convId) = await GroundedAppAsync(
            handler,
            masterPrompt: "Contacto de Pasaportes: 809-532-4233. Línea de gobierno: *462.");
        using var _ = app;
        await PostTurnAsync(app, convId, "¿A dónde llamo?");

        Assert.Equal("Llame al 809-532-4233 o al *462.", (await MessagesOfAsync(app, convId))[^1].Content);
        Assert.Empty(await TelemetryOfAsync(app, convId, "grounding_blocked"));
    }

    [Fact]
    public async Task Grounded_AForcedLookupThatFindsNothing_DoesNotAnswerAThankYouWithNoInformation()
    {
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(CallsStream("kb_search"));
        handler.Enqueue(TextStream("De nada. ¿Le ayudo con algo más?"));

        var (app, convId) = await GroundedAppAsync(handler);
        using var _ = app;
        await PostTurnAsync(app, convId, "Gracias");

        Assert.Equal("De nada. ¿Le ayudo con algo más?", (await MessagesOfAsync(app, convId))[^1].Content);
    }

    [Fact]
    public async Task Grounded_History_CarriesTheLookupsBehindRecentAnswers_AndTheirDataCounts()
    {
        // A previous turn looked up a phone; the follow-up answer may repeat it.
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(CallsStream("kb_search"));
        handler.Enqueue(TextStream("Sí, es el 809-689-3444."));

        var (app, convId) = await GroundedAppAsync(handler, seedHistory: (db, id) =>
        {
            db.Messages.Add(new Message { ConversationId = id, Role = MessageRole.User, Content = "¿Teléfono de la DGII?" });
            db.Messages.Add(new Message { ConversationId = id, Role = MessageRole.Tool, Content = "{\"name\":\"kb_search\",\"args\":{\"query\":\"telefono DGII\"}}", Provider = ChatMessageProviders.GeminiTool });
            db.Messages.Add(new Message { ConversationId = id, Role = MessageRole.Tool, Content = "{\"texto\":\"Centro de contacto DGII: 809-689-3444\"}", Provider = ChatMessageProviders.GeminiTool });
            db.Messages.Add(new Message { ConversationId = id, Role = MessageRole.Assistant, Content = "El teléfono de la DGII es el 809-689-3444.", Provider = "gemini" });
        });
        using var _ = app;
        await PostTurnAsync(app, convId, "¿Me lo repite?");

        var first = Unescaped(handler.RequestBodies[0]);
        Assert.Contains("\"functionCall\":{\"name\":\"kb_search\"", first, StringComparison.Ordinal);
        Assert.Contains("Centro de contacto DGII: 809-689-3444", first, StringComparison.Ordinal);
        Assert.True(
            first.IndexOf("Centro de contacto DGII", StringComparison.Ordinal)
                < first.IndexOf("El teléfono de la DGII es el 809-689-3444.", StringComparison.Ordinal),
            "the lookup must come before the answer it backed");
        Assert.Equal("Sí, es el 809-689-3444.", (await MessagesOfAsync(app, convId))[^1].Content);
    }

    [Fact]
    public async Task NotGrounded_BotsKeepTheFreeChoice_AndTheirAnswerIsUntouched()
    {
        var handler = new ScriptedGeminiHandler();
        handler.Enqueue(TextStream("Llame al 809-555-0000."));

        var (app, convId) = await AppWithConversationAsync(handler);
        using var _ = app;
        await PostTurnAsync(app, convId, "Hola");

        Assert.Equal("AUTO", ToolChoiceOf(handler.RequestBodies[0]));
        Assert.Equal("Llame al 809-555-0000.", (await MessagesOfAsync(app, convId))[^1].Content);
    }

    private static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        for (var i = text.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = text.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    private static async Task<string> PostTurnAsync(WebApplicationFactory<Program> app, int convId, string text)
    {
        var client = app.CreateClient();
        // /livekit/* is gated by the agent shared secret (appsettings.Development.json).
        client.DefaultRequestHeaders.Add("X-Agent-Secret", "dev-agent-callback-secret");
        var payload = JsonSerializer.Serialize(new { conversationId = convId, text, turnId = Guid.NewGuid() });
        var response = await client.PostAsync(
            "/livekit/chat/turn",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<List<TelemetryEvent>> TelemetryOfAsync(
        WebApplicationFactory<Program> app, int convId, string eventName)
    {
        using var scope = app.Services.CreateScope();
        var vdb = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        return await vdb.TelemetryEvents
            .IgnoreQueryFilters()
            .Where(e => e.ConversationId == convId && e.EventName == eventName)
            .OrderBy(e => e.Id)
            .ToListAsync();
    }

    [Fact]
    public async Task ChatTurn_ReportsGeminiUsage_LastChunkWins_AndFeedsTurnSummary()
    {
        // Gemini repeats usageMetadata on every chunk with running counts; only the
        // last one describes the call.
        var handler = new SseQueueHandler();
        handler.EnqueueStream(
            """
            data: {"candidates":[{"content":{"parts":[{"text":"Hola"}]}}],"usageMetadata":{"promptTokenCount":1200,"candidatesTokenCount":2,"totalTokenCount":1202,"cachedContentTokenCount":1000}}

            data: {"candidates":[{"content":{"parts":[{"text":" mundo"}]},"finishReason":"STOP"}],"usageMetadata":{"promptTokenCount":1200,"candidatesTokenCount":20,"totalTokenCount":1220,"cachedContentTokenCount":1000}}

            """);

        using var app = WithTurnGemini(_factory, handler);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        await PostTurnAsync(app, convId, "Hola");

        var usage = Assert.Single(await TelemetryOfAsync(app, convId, "llm_usage"));
        using (var d = JsonDocument.Parse(usage.Data!))
        {
            var r = d.RootElement;
            Assert.True(r.GetProperty("reported").GetBoolean());
            Assert.True(r.GetProperty("complete").GetBoolean());
            Assert.Equal(1, r.GetProperty("call").GetInt32());
            Assert.Equal(1200, r.GetProperty("promptTokens").GetInt32());
            Assert.Equal(1000, r.GetProperty("cachedTokens").GetInt32());
            Assert.Equal(20, r.GetProperty("outputTokens").GetInt32());
            Assert.Equal(0, r.GetProperty("thoughtsTokens").GetInt32());
            Assert.Equal(1220, r.GetProperty("totalTokens").GetInt32());
            Assert.Equal(83, r.GetProperty("cachedPercent").GetInt32());
        }
        Assert.Equal("in=1200 cached=1000 (83%) out=20 thoughts=0 total=1220", usage.Summary);

        var completed = Assert.Single(await TelemetryOfAsync(app, convId, "backend_completed"));
        using var turn = JsonDocument.Parse(completed.Data!);
        var tokens = turn.RootElement.GetProperty("tokens");
        Assert.Equal(1, tokens.GetProperty("calls").GetInt32());
        Assert.Equal(0, tokens.GetProperty("unreportedCalls").GetInt32());
        Assert.Equal(1200, tokens.GetProperty("promptTokens").GetInt32());
        Assert.Equal(1000, tokens.GetProperty("cachedTokens").GetInt32());
        Assert.Equal(20, tokens.GetProperty("outputTokens").GetInt32());

        var gemini = turn.RootElement.GetProperty("segments")[0];
        Assert.Equal("gemini", gemini.GetProperty("type").GetString());
        Assert.Equal(1200, gemini.GetProperty("tokens").GetProperty("promptTokens").GetInt32());
        Assert.Contains("in=1200 cached=1000 out=20", completed.Summary!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChatTurn_FunctionCallThenText_RecordsUsageOfEveryGeminiCall_AndSumsTheTurn()
    {
        // The turn stops reading a stream as soon as it sees a function call, so the
        // usage of that call must already have been delivered by then.
        var handler = new SseQueueHandler();
        handler.EnqueueStream(
            """
            data: {"candidates":[{"content":{"parts":[{"functionCall":{"name":"kb_search","args":{"query":"q"}}}]},"finishReason":"STOP"}],"usageMetadata":{"promptTokenCount":3000,"candidatesTokenCount":15,"totalTokenCount":3015}}

            """);
        handler.EnqueueStream(
            """
            data: {"candidates":[{"content":{"parts":[{"text":"From KB"}]},"finishReason":"STOP"}],"usageMetadata":{"promptTokenCount":3200,"candidatesTokenCount":30,"totalTokenCount":3230,"cachedContentTokenCount":3000,"thoughtsTokenCount":5}}

            """);

        using var app = WithTurnGemini(_factory, handler);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        await PostTurnAsync(app, convId, "Search please");

        var usage = await TelemetryOfAsync(app, convId, "llm_usage");
        Assert.Equal(2, usage.Count);
        using (var first = JsonDocument.Parse(usage[0].Data!))
        {
            Assert.Equal(1, first.RootElement.GetProperty("call").GetInt32());
            Assert.Equal(3000, first.RootElement.GetProperty("promptTokens").GetInt32());
            Assert.Equal(0, first.RootElement.GetProperty("cachedTokens").GetInt32());
        }
        using (var second = JsonDocument.Parse(usage[1].Data!))
        {
            Assert.Equal(2, second.RootElement.GetProperty("call").GetInt32());
            Assert.Equal(3200, second.RootElement.GetProperty("promptTokens").GetInt32());
            Assert.Equal(3000, second.RootElement.GetProperty("cachedTokens").GetInt32());
            Assert.Equal(5, second.RootElement.GetProperty("thoughtsTokens").GetInt32());
        }

        var completed = Assert.Single(await TelemetryOfAsync(app, convId, "backend_completed"));
        using var turn = JsonDocument.Parse(completed.Data!);
        var tokens = turn.RootElement.GetProperty("tokens");
        Assert.Equal(2, tokens.GetProperty("calls").GetInt32());
        Assert.Equal(6200, tokens.GetProperty("promptTokens").GetInt32());
        Assert.Equal(3000, tokens.GetProperty("cachedTokens").GetInt32());
        Assert.Equal(45, tokens.GetProperty("outputTokens").GetInt32());
        Assert.Equal(5, tokens.GetProperty("thoughtsTokens").GetInt32());
        Assert.Equal(6245, tokens.GetProperty("totalTokens").GetInt32());
        Assert.Equal(48, tokens.GetProperty("cachedPercent").GetInt32());

        // Tokens ride on the Gemini segments only, not on the tool segment.
        var segments = turn.RootElement.GetProperty("segments").EnumerateArray().ToList();
        Assert.Equal(3, segments.Count);
        Assert.Equal(3000, segments[0].GetProperty("tokens").GetProperty("promptTokens").GetInt32());
        Assert.Equal("tool", segments[1].GetProperty("type").GetString());
        Assert.Equal(3200, segments[2].GetProperty("tokens").GetProperty("promptTokens").GetInt32());
    }

    [Fact]
    public async Task ChatTurn_GeminiOmitsUsageMetadata_IsRecordedAsUnreported_AndTurnStillAnswers()
    {
        var handler = new SseQueueHandler();
        handler.EnqueueStream(
            """
            data: {"candidates":[{"content":{"parts":[{"text":"Hello"}]}}]}

            """);

        using var app = WithTurnGemini(_factory, handler);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BotFactoryDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
        var convId = await SeedConversationAsync(db, tenant);

        var sse = await PostTurnAsync(app, convId, "Hi");
        Assert.Contains("data: Hello", sse, StringComparison.Ordinal);

        var usage = Assert.Single(await TelemetryOfAsync(app, convId, "llm_usage"));
        using (var d = JsonDocument.Parse(usage.Data!))
        {
            Assert.False(d.RootElement.GetProperty("reported").GetBoolean());
            Assert.Equal(JsonValueKind.Null, d.RootElement.GetProperty("promptTokens").ValueKind);
        }

        var completed = Assert.Single(await TelemetryOfAsync(app, convId, "backend_completed"));
        using var turn = JsonDocument.Parse(completed.Data!);
        Assert.Equal("ok", turn.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(1, turn.RootElement.GetProperty("tokens").GetProperty("unreportedCalls").GetInt32());
        Assert.Equal(JsonValueKind.Null, turn.RootElement.GetProperty("segments")[0].GetProperty("tokens").ValueKind);
    }
}
