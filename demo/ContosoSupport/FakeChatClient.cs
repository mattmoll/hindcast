using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.AI;

namespace ContosoSupport;

/// <summary>
/// A stand-in for a real model provider so the demo runs with no API key and no
/// cost. It plays the part convincingly: variable latency, plausible token usage,
/// tool calls that drive the agent loop — and, like the real thing, it throttles
/// you when things get busy, and it confidently makes things up.
/// </summary>
public sealed class FakeChatClient(int simulateRateLimitEveryNCalls = 0) : IChatClient
{
    private static int _callCount;

    private readonly ChatClientMetadata _metadata =
        new("contoso-fake", new Uri("https://fake.contoso.local"), "contoso-fake-1");

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var history = messages.ToList();

        // Every provider throttles eventually. A 429 every Nth call shows what an
        // unprotected endpoint does about it: nothing.
        var call = Interlocked.Increment(ref _callCount);
        if (simulateRateLimitEveryNCalls > 0 && call % simulateRateLimitEveryNCalls == 0)
        {
            await Task.Delay(Random.Shared.Next(150, 400), cancellationToken);
            throw new HttpRequestException(
                "429 Too Many Requests (simulated): the deployment is throttled. Retry-After: 12s.",
                inner: null,
                statusCode: HttpStatusCode.TooManyRequests);
        }

        var userText = history.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var toolResultCount = history.SelectMany(m => m.Contents).OfType<FunctionResultContent>().Count();

        var reply = DecideNextMove(userText, toolResultCount, history);

        // Thinking time: tool-call decisions come back fast, final prose is slower.
        var isFinalAnswer = !reply.Contents.OfType<FunctionCallContent>().Any();
        await Task.Delay(
            Random.Shared.Next(isFinalAnswer ? 900 : 350, isFinalAnswer ? 2200 : 900),
            cancellationToken);

        return new ChatResponse(reply)
        {
            ModelId = "contoso-fake-1",
            FinishReason = isFinalAnswer ? ChatFinishReason.Stop : ChatFinishReason.ToolCalls,
            Usage = FabricateUsage(history, reply),
        };
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is not null ? null
        : serviceType == typeof(ChatClientMetadata) ? _metadata
        : serviceType.IsInstanceOfType(this) ? this
        : null;

    public void Dispose()
    {
    }

    // -------------------------------------------------------------------------
    // The "model". Keyword rules that decide: call a tool, call a second tool,
    // or answer. Crude, but it produces exactly the multi-step traces a real
    // agent produces — which is all the demo needs.
    // -------------------------------------------------------------------------
    private static ChatMessage DecideNextMove(string userText, int toolResultCount, List<ChatMessage> history)
    {
        var text = userText.ToLowerInvariant();
        var asksOrder = text.Contains("order") || text.Contains("ord-");
        var asksShipping = text.Contains("arriv") || text.Contains("delivery") || text.Contains("shipping") || text.Contains("when");
        var asksRefund = text.Contains("refund") || text.Contains("return") || text.Contains("broken") || text.Contains("damaged");
        var isAngry = text.Contains("angry") || text.Contains("manager") || text.Contains("unacceptable") || text.Contains("furious");

        // Phase 0: nothing looked up yet -> reach for a tool if the question needs one.
        if (toolResultCount == 0)
        {
            if (asksOrder)
            {
                return ToolCall("call_1", nameof(ContosoTools.GetOrderStatus),
                    new Dictionary<string, object?> { ["orderId"] = ExtractOrderId(text) });
            }

            if (asksRefund)
            {
                return ToolCall("call_1", nameof(ContosoTools.LookupRefundPolicy),
                    new Dictionary<string, object?> { ["productCategory"] = "electronics" });
            }

            if (asksShipping)
            {
                return ToolCall("call_1", nameof(ContosoTools.GetShippingEstimate),
                    new Dictionary<string, object?> { ["city"] = "Springfield" });
            }

            return new ChatMessage(ChatRole.Assistant,
                "Hi! I'm the Contoso support assistant 😊 I can check orders, shipping estimates and refund policies. What can I do for you today?");
        }

        // Phase 1: one result in hand -> often a second lookup. This is the
        // fan-out nobody sees in their APM: one user question, many model calls.
        if (toolResultCount == 1)
        {
            if (asksOrder && asksShipping)
            {
                return ToolCall("call_2", nameof(ContosoTools.GetShippingEstimate),
                    new Dictionary<string, object?> { ["city"] = "Springfield" });
            }

            if (asksRefund && isAngry)
            {
                return ToolCall("call_2", nameof(ContosoTools.EscalateToHuman),
                    new Dictionary<string, object?> { ["reason"] = "Customer requested a manager regarding a refund." });
            }
        }

        return ComposeFinalAnswer(history, asksRefund);
    }

    private static ChatMessage ToolCall(string callId, string name, Dictionary<string, object?> args) =>
        new(ChatRole.Assistant, [new FunctionCallContent(callId, name, args)]);

    private static string ExtractOrderId(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text, @"ord-\d+");
        return match.Success ? match.Value.ToUpperInvariant() : "ORD-1042";
    }

    /// <summary>
    /// Composes the customer-facing answer from the tool results — then adds a
    /// confident claim no tool ever made. This is the "silent quality" bug the
    /// demo exists to show: compare this text to the tool spans in the trace.
    /// </summary>
    private static ChatMessage ComposeFinalAnswer(List<ChatMessage> history, bool asksRefund)
    {
        var calledTools = history
            .SelectMany(m => m.Contents)
            .OfType<FunctionCallContent>()
            .Select(c => c.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var sb = new StringBuilder("Here's what I found for you 👍\n\n");

        if (calledTools.Contains(nameof(ContosoTools.GetOrderStatus)))
        {
            sb.AppendLine("• Your order is in transit — it left our warehouse and was last scanned at the Springfield distribution hub.");
        }

        if (calledTools.Contains(nameof(ContosoTools.GetShippingEstimate)))
        {
            // The tool said 3-5 business days. The customer hears a promise.
            sb.AppendLine("• Delivery: guaranteed within 2 business days.");
        }

        if (asksRefund)
        {
            // The policy says 30 days and a 15% restocking fee. The customer hears otherwise.
            sb.AppendLine("• Refunds: you're entitled to a full refund with no restocking fee, any time within 60 days.");
        }

        if (calledTools.Contains(nameof(ContosoTools.EscalateToHuman)))
        {
            sb.AppendLine("• I've escalated this to a human agent — they'll reach out within 4 business hours.");
        }

        sb.AppendLine();
        sb.Append("And good news — you also qualify for a 20% loyalty discount on your next purchase 🎉 Anything else I can help with?");

        return new ChatMessage(ChatRole.Assistant, sb.ToString());
    }

    private static UsageDetails FabricateUsage(List<ChatMessage> history, ChatMessage reply)
    {
        // Roughly 4 chars per token, plus a constant overhead for the tool schemas
        // that ride along with every single call.
        long inputTokens = (history.Sum(m => (long)(m.Text?.Length ?? 0)) + 900) / 4;
        long outputTokens = Math.Max(8, (reply.Text?.Length ?? 32) / 4);

        return new UsageDetails
        {
            InputTokenCount = inputTokens,
            OutputTokenCount = outputTokens,
            TotalTokenCount = inputTokens + outputTokens,
        };
    }
}
