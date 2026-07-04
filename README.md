# Hindcast

> **Hindsight is 20/20. Hindcast is repeatable.**

Open-source **LLM observability + evals for .NET** — see every prompt, token
and dollar your AI features spend in production, and test every prompt or model
change against everything that already happened, straight from `dotnet test`.

🚧 **Pre-release.** Hindcast is being built in public, right here.
[Join the waitlist](https://hindcast.io) · follow the journey
[@MattCodeJourney](https://x.com/MattCodeJourney).

## Why

Ship an AI feature in .NET today and three things you've always relied on stop
working:

- **You're blind.** One user request fans out into many model and tool calls.
  Your APM shows one HTTP span — no prompts, no tokens, no cost, no history.
- **Regressions are silent.** A prompt tweak or model upgrade throws no
  exception. Answers just quietly get worse.
- **You can't write tests.** Same input, different output — `Assert.Equal`
  is useless without an eval harness and a dataset.

The Python ecosystem got an entire toolbox for this. The .NET world — where the
regulated enterprises actually run — got a dev-time dashboard that forgets
everything on restart and a library that writes HTML report files. Hindcast is
the missing piece: **persistent, self-hostable, `dotnet test`-native.**

## What's in this repo today

| Path | What it is |
|------|------------|
| [`demo/ContosoSupport`](demo/ContosoSupport) | A deliberately typical .NET AI feature (agent + tools + OpenTelemetry) that shows exactly what you *can't* see today. Runs with no API key. Start here. |
| [`site/`](site) | The [hindcast.io](https://hindcast.io) landing page. |

```bash
cd demo/ContosoSupport
dotnet run
# open http://localhost:5160 and ask about order ORD-1042
```

## Where this is going

- **v0 — the rearview mirror:** OTLP ingest → persistent store → dashboard.
  Trace trees, conversation view, cost per feature/customer/day. One container,
  zero-SDK adoption (point `OTEL_EXPORTER_OTLP_ENDPOINT` at it).
- **v0.next — the hindcast:** eval harness on top of
  `Microsoft.Extensions.AI.Evaluation` — golden datasets curated from real
  traces, LLM-as-judge graders, score history per prompt/model version, and a
  CI gate that fails the PR when quality drops.

## License

[MIT](LICENSE) — built in public by [Matias Moll](https://github.com/mattmoll).
Hindcast is not affiliated with Microsoft.
