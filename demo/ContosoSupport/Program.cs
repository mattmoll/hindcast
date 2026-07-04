using System.ClientModel;
using System.Diagnostics;
using Azure.AI.OpenAI;
using ContosoSupport;
using Microsoft.Extensions.AI;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// OpenTelemetry. Spans go to an OTLP endpoint if one is configured
// (set OTEL_EXPORTER_OTLP_ENDPOINT, e.g. to a local Aspire dashboard),
// otherwise they are dumped to the console. This is the out-of-the-box
// observability a .NET team gets today — which is exactly what this demo
// is designed to show the limits of.
// ---------------------------------------------------------------------------
var otlpConfigured = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] is not null;

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("contoso-support"))
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation();

        // Microsoft.Extensions.AI emits gen_ai.* spans under these source names
        // (the name has moved between library versions; registering all is harmless).
        tracing.AddSource("ContosoSupport.AI");
        tracing.AddSource("Experimental.Microsoft.Extensions.AI");
        tracing.AddSource("Microsoft.Extensions.AI");

        if (otlpConfigured)
        {
            tracing.AddOtlpExporter();
        }
        else
        {
            tracing.AddConsoleExporter();
        }
    });

// ---------------------------------------------------------------------------
// The chat client. Provider comes from config ("AI:Provider"):
//   "Fake"        -> default; no API key, no cost. Simulates latency, token
//                    usage, tool calls and rate-limit failures.
//   "AzureOpenAI" -> a real deployment; fill in the AI:AzureOpenAI section
//                    (use `dotnet user-secrets` for the key, not appsettings).
// ---------------------------------------------------------------------------
builder.Services.AddSingleton<IChatClient>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();

    IChatClient inner = config["AI:Provider"] switch
    {
        "AzureOpenAI" => new AzureOpenAIClient(
                new Uri(config["AI:AzureOpenAI:Endpoint"]
                    ?? throw new InvalidOperationException("AI:AzureOpenAI:Endpoint is not configured.")),
                new ApiKeyCredential(config["AI:AzureOpenAI:ApiKey"]
                    ?? throw new InvalidOperationException("AI:AzureOpenAI:ApiKey is not configured.")))
            .GetChatClient(config["AI:AzureOpenAI:Deployment"] ?? "gpt-4o-mini")
            .AsIChatClient(),

        _ => new FakeChatClient(
            simulateRateLimitEveryNCalls: config.GetValue("AI:Fake:SimulateRateLimitEveryNCalls", 7)),
    };

    return new ChatClientBuilder(inner)
        .UseFunctionInvocation() // the agent loop: keep calling tools until the model produces an answer
        .UseOpenTelemetry(
            sourceName: "ContosoSupport.AI",
            configure: t => t.EnableSensitiveData = true) // record prompts/responses on spans (demo/dev only!)
        .Build(sp);
});

builder.Services.AddSingleton<ContosoTools>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapPost("/chat", async (ChatRequest request, IChatClient chat, ContosoTools tools) =>
{
    var stopwatch = Stopwatch.StartNew();

    // PAIN #1 (deliberate): the entire company handbook is resent as a system
    // prompt on EVERY message. Nobody notices. The token meter does.
    List<ChatMessage> messages =
    [
        new(ChatRole.System, ContosoTools.GiantSystemPrompt),
        new(ChatRole.User, request.Message),
    ];

    var options = new ChatOptions
    {
        // PAIN #2 (deliberate): creative temperature on a task that needs
        // deterministic, factual answers.
        Temperature = 0.9f,
        Tools =
        [
            AIFunctionFactory.Create(tools.GetOrderStatus),
            AIFunctionFactory.Create(tools.GetShippingEstimate),
            AIFunctionFactory.Create(tools.LookupRefundPolicy),
            AIFunctionFactory.Create(tools.EscalateToHuman),
        ],
    };

    // PAIN #3 (deliberate): no retry, no fallback, no timeout. When the provider
    // throttles, this endpoint dies with a 500 and takes the user with it.
    var response = await chat.GetResponseAsync(messages, options);

    return Results.Ok(new ChatReply(
        response.Text,
        stopwatch.ElapsedMilliseconds,
        Activity.Current?.TraceId.ToString(),
        response.Usage?.InputTokenCount,
        response.Usage?.OutputTokenCount));
});

app.Run();

record ChatRequest(string Message);

record ChatReply(string Reply, long ElapsedMs, string? TraceId, long? InputTokens, long? OutputTokens);
