# ContosoSupport — the demo Hindcast exists to fix

A deliberately typical .NET AI feature: a customer-support agent built on
`Microsoft.Extensions.AI` with tool calling, wired up with OpenTelemetry —
i.e. everything a good .NET team would do by the book in 2026. It works, it
demos great… and in production you are flying blind. Every "pain" below is
**deliberate** and marked with a `PAIN #n` comment in the code.

## Quickstart (no API key needed)

```bash
cd demo/ContosoSupport
dotnet run
```

Open http://localhost:5160 — chat with it (the suggestion chips are scripted to
produce interesting traces). By default it uses **FakeChatClient**: a fake model
provider with realistic latency, token usage, tool-call behavior, simulated
429s, and — like the real thing — confident hallucinations.

Generate a batch of traffic (12 varied questions, some casualties included):

```powershell
.\load.ps1
```

## The four deliberate pains (a.k.a. the video script)

| # | Pain | Where | What to show |
|---|------|-------|--------------|
| 1 | **Token burn nobody sees.** A 2 KB "company handbook" system prompt is resent on every message *and every tool round-trip inside the agent loop*. | `ContosoTools.GiantSystemPrompt`, used in `Program.cs` | The session-spend meter in the UI climbing; input tokens dwarfing output tokens on every reply. |
| 2 | **Silent quality failure.** The final answer contradicts the tool results: policy says *30 days + 15% restocking fee*, the customer hears *"full refund, no fee, 60 days"* — plus an invented 20% loyalty discount. Nothing errors. Everything is green. | `FakeChatClient.ComposeFinalAnswer` | Compare the tool span's output to the customer-facing reply. Ask: which dashboard would have caught this? |
| 3 | **No resilience.** Every ~7th model call gets a simulated 429. There is no retry, no fallback, no timeout — the user gets a 500. | `FakeChatClient` throttle + `Program.cs` `/chat` | Run `load.ps1`, watch a request die in red. |
| 4 | **Fan-out nobody sees.** One user question becomes 2-3 model calls plus tool executions. An APM shows one HTTP span. | The agent loop (`UseFunctionInvocation`) | The trace tree: HTTP span → chat spans → tool spans. Then restart the app and note that all history is *gone*. |

## Seeing the traces

With no configuration, spans print to the console (ugly — that's the point).

For a proper local viewer, run the standalone **Aspire dashboard** (requires
Docker) and point the app at it:

```bash
docker run --rm -p 18888:18888 -p 4317:18889 mcr.microsoft.com/dotnet/aspire-dashboard
```

```powershell
$env:OTEL_EXPORTER_OTLP_ENDPOINT = "http://localhost:4317"
dotnet run
```

Dashboard: http://localhost:18888 (the container prints a login token URL on
startup). You'll see the full `gen_ai.*` span tree — prompts, responses, token
counts. Now restart the dashboard container: **everything is gone.** No history,
no costs over time, no search across days, no way to compare this week's answers
to last week's. That gap is what Hindcast is for.

## Using a real model (optional)

```bash
cd demo/ContosoSupport
dotnet user-secrets init
dotnet user-secrets set "AI:Provider" "AzureOpenAI"
dotnet user-secrets set "AI:AzureOpenAI:Endpoint" "https://YOUR-RESOURCE.openai.azure.com/"
dotnet user-secrets set "AI:AzureOpenAI:ApiKey" "YOUR-KEY"
dotnet user-secrets set "AI:AzureOpenAI:Deployment" "gpt-4o-mini"
dotnet run
```

Same app, real model — the traces get less predictable and more interesting.
Keep `EnableSensitiveData = true` in mind: prompts and responses are recorded
on spans. Great for a demo, a decision to make consciously anywhere else.

## Config knobs

| Key | Default | Meaning |
|-----|---------|---------|
| `AI:Provider` | `Fake` | `Fake` or `AzureOpenAI` |
| `AI:Fake:SimulateRateLimitEveryNCalls` | `7` | Every Nth model call throws a 429. `0` disables. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | *(unset)* | When set, spans go OTLP instead of console. |
