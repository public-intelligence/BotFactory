namespace BotFactory.Core.Services;

/// <summary>
/// Configuration for Gemini chat in the voice pipeline (bound from "Gemini" section).
/// API keys are not stored here — use <c>ServiceType.Llm</c> in app settings.
/// </summary>
public class GeminiChatOptions
{
    public string ChatModel { get; set; } = "gemini-3.5-flash-lite";

    /// <summary>
    /// Limit for one Gemini call, from the request until the last streamed chunk.
    /// A call that runs out of time is retried once (see <see cref="RetryDelayMilliseconds"/>).
    /// </summary>
    public int HttpTimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// How long to wait for Gemini to start answering (the response headers and the first
    /// streamed chunk) before giving up on that call and retrying it once. A normal call
    /// starts answering in 1-2 s; once in about seventy, Gemini sat on a request for 25-35 s
    /// before answering, and the visitor waited the whole time. Once the first chunk arrives,
    /// only <see cref="HttpTimeoutSeconds"/> applies. 0 turns this limit off. The call that
    /// was cut may already have counted its input tokens, so the retry spends them again.
    /// </summary>
    public int FirstByteTimeoutSeconds { get; set; } = 10;

    public string FallbackMessage { get; set; } = "Lo siento, no pude procesar eso.";

    /// <summary>
    /// Maximum number of tool executions per turn, counting every call of a pass in
    /// which the model asked for several at once. When the budget runs out the turn
    /// does not fail: one last pass, with tools forbidden, answers with what was gathered.
    /// </summary>
    public int MaxToolIterations { get; set; } = 6;

    /// <summary>
    /// Wait before the single retry of a Gemini call that failed transiently (5xx,
    /// timeout, network). A 429 (spent quota) is never retried. 0 retries immediately.
    /// </summary>
    public int RetryDelayMilliseconds { get; set; } = 1500;

    /// <summary>
    /// Sampling temperature. Lower is more focused and less prone to topic drift
    /// than gemini-2.5-flash's default (~1.0), which suits a factual voice assistant.
    /// </summary>
    public double Temperature { get; set; } = 0.3;

    /// <summary>
    /// Sampling temperature for bots with «Respaldo obligatorio»: closer to the sources,
    /// less room to embellish.
    /// </summary>
    public double GroundedTemperature { get; set; } = 0.1;

    /// <summary>
    /// Bots with «Respaldo obligatorio» re-send the tool results of this many previous
    /// turns, each trimmed to <see cref="HistoryToolResultChars"/> characters.
    /// </summary>
    public int HistoryToolTurns { get; set; } = 3;

    public int HistoryToolResultChars { get; set; } = 2000;

    /// <summary>
    /// Hard cap on generated tokens per Gemini pass. Sized for spoken replies so
    /// answers stay short for voice. Without a cap the model can ramble.
    /// </summary>
    public int MaxOutputTokens { get; set; } = 512;

    /// <summary>
    /// Gemini 3+ reasoning level: <c>minimal</c>, <c>low</c>, <c>medium</c> or <c>high</c>
    /// (which ones a model accepts varies: 3.8-flash has no <c>minimal</c>). <c>minimal</c>
    /// keeps thinking off in practice (measured on gemini-3.5-flash-lite: 0 thought tokens),
    /// the lowest latency for voice. Empty sends no level. Gemini 3 answers 400 to
    /// <c>thinkingBudget: 0</c>, and to a request that carries both settings, so only one
    /// of this and <see cref="ThinkingBudget"/> is ever sent, this one first.
    /// Caution: above <c>minimal</c>, <see cref="MaxOutputTokens"/> also has to cover the
    /// thought tokens or the answer can come back cut or empty.
    /// </summary>
    public string? ThinkingLevel { get; set; } = "minimal";

    /// <summary>
    /// Legacy thinking budget in tokens, for Gemini 2.5 models only (0 = off). Sent only
    /// when <see cref="ThinkingLevel"/> is empty; null sends neither.
    /// </summary>
    public int? ThinkingBudget { get; set; }
}
