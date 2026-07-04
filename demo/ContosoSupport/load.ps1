# Fires a batch of scripted questions at the demo so the trace store (or console)
# fills with realistic, varied traffic — including the occasional 429 casualty.
# Usage: .\load.ps1            (app must be running: dotnet run)
#        .\load.ps1 -Count 2   (repeat the whole set twice)
param(
    [string]$BaseUrl = "http://localhost:5160",
    [int]$Count = 1,
    [int]$DelayMs = 500
)

$questions = @(
    "Where is my order ORD-1042?",
    "When will my order ORD-1042 arrive?",
    "What's your refund policy for electronics?",
    "My headphones arrived broken. I want a refund. This is unacceptable - get me a manager.",
    "Where is my order ORD-2077?",
    "When will order ORD-3001 arrive?",
    "Hi, what can you help me with?",
    "My smart mug is damaged, can I return it?",
    "Where is my order ORD-9999?",
    "When does my order ORD-2077 ship, and what's the delivery time?",
    "I want a refund for my home hub, it never worked.",
    "What is the shipping estimate to Springfield?"
)

$ok = 0; $failed = 0; [long]$tokens = 0; [double]$cost = 0

for ($round = 1; $round -le $Count; $round++) {
    foreach ($q in $questions) {
        $short = if ($q.Length -gt 60) { $q.Substring(0, 57) + "..." } else { $q }
        try {
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            $res = Invoke-RestMethod -Uri "$BaseUrl/chat" -Method Post -ContentType "application/json" `
                -Body (@{ message = $q } | ConvertTo-Json) -TimeoutSec 30
            $sw.Stop()
            $t = [long]$res.inputTokens + [long]$res.outputTokens
            $tokens += $t
            $cost += $res.inputTokens * 2.50 / 1e6 + $res.outputTokens * 10 / 1e6
            $ok++
            Write-Host ("  OK   {0,6} ms {1,6} tok  {2}" -f $sw.ElapsedMilliseconds, $t, $short) -ForegroundColor Green
        }
        catch {
            $failed++
            Write-Host ("  FAIL          --  {0}" -f $short) -ForegroundColor Red
            Write-Host ("       ^ this user got a 500. No retry, no fallback, no trace to debug with.") -ForegroundColor DarkRed
        }
        Start-Sleep -Milliseconds $DelayMs
    }
}

Write-Host ""
Write-Host ("Done: {0} ok, {1} failed | {2} tokens | ~`${3} spent this run" -f $ok, $failed, $tokens, [math]::Round($cost, 4)) -ForegroundColor Cyan
if ($failed -gt 0) {
    Write-Host ("{0} customer(s) hit a dead assistant. In production you'd learn this from a tweet." -f $failed) -ForegroundColor Yellow
}
