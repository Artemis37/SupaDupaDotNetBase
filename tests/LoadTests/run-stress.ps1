<#
.SYNOPSIS
    Runs stress.js at a constant number of requests per second until you press Esc (or Ctrl+C).

.DESCRIPTION
    Asks for the target requests per second (unless -Rate is given), then runs k6 in constant-rate mode in the
    background. While it runs, one status line shows the elapsed time and how many requests were sent.
    Press Esc or Ctrl+C to stop: k6 stops cleanly and its summary (latency percentiles per endpoint, errors,
    actual requests per second) is printed. k6's full output is saved under tests/LoadTests/results/.

    Start the APIs with the load-test limits first (from the repo root):
        docker compose -f docker/manufacturer/docker-compose.yml -f docker/manufacturer/docker-compose.loadtest.yml up -d
        docker compose -f docker/agency/docker-compose.yml -f docker/agency/docker-compose.loadtest.yml up -d

.PARAMETER Rate
    Target HTTP requests per second. Asked for when left out.

.PARAMETER StopAfter
    Optional: stop by itself after this many seconds.

.PARAMETER ExtraArgs
    More stress.js options, e.g. @('-e', 'WRITE_RATIO=0.3', '-e', 'AGENCIES=8').

.EXAMPLE
    .\tests\LoadTests\run-stress.ps1

.EXAMPLE
    .\tests\LoadTests\run-stress.ps1 -Rate 150 -StopAfter 300 -ExtraArgs @('-e', 'WRITE_RATIO=0.5')
#>
param(
    [double]$Rate,
    [int]$StopAfter = 0,
    [string[]]$ExtraArgs = @()
)

$ErrorActionPreference = 'Stop'

# k6's REST API: live request counts, and a clean stop that still prints the summary.
# 127.0.0.1 rather than localhost: on Windows, localhost tries IPv6 first and every poll gets slow.
$ApiAddress = '127.0.0.1:6565'
$Invariant = [Globalization.CultureInfo]::InvariantCulture

$k6 = (Get-Command k6 -ErrorAction SilentlyContinue).Source
if (-not $k6) {
    $default = Join-Path $env:ProgramFiles 'k6\k6.exe'
    if (Test-Path $default) { $k6 = $default }
    else { throw 'k6 not found. Install it with: winget install GrafanaLabs.k6' }
}

$interactive = -not [Console]::IsInputRedirected
if (-not $interactive -and $StopAfter -le 0) {
    throw 'Run this script in an interactive terminal (it waits for Esc), or pass -StopAfter <seconds>.'
}

if (-not $Rate -or $Rate -le 0) {
    while ($true) {
        $answer = Read-Host 'Requests per second'
        $parsed = 0.0
        if ([double]::TryParse($answer, [Globalization.NumberStyles]::Float, $Invariant, [ref]$parsed) -and $parsed -gt 0) {
            $Rate = $parsed
            break
        }
        Write-Host 'Enter a number greater than 0, e.g. 50.' -ForegroundColor Yellow
    }
}

$rateText = $Rate.ToString($Invariant)
$script = Join-Path $PSScriptRoot 'stress.js'
$resultsDir = Join-Path $PSScriptRoot 'results'
New-Item -ItemType Directory -Force -Path $resultsDir | Out-Null
$logFile = Join-Path $resultsDir ("run-stress-{0:yyyyMMdd-HHmmss}.log" -f (Get-Date))

function Format-Argument([string]$value) {
    if ($value -match '[\s"]') { return '"' + ($value -replace '"', '\"') + '"' }
    return $value
}

# k6 runs in the background without a window, so it doesn't see the keyboard and Esc / Ctrl+C reach this script.
# -q turns off k6's progress bar (the summary is still printed at the end); its log lines (e.g. one per failed
# request) go straight to the log file instead of the terminal or memory.
$k6Args = @('run', '-q', '--address', $ApiAddress, "--log-output=file=$logFile", '-e', "RATE=$rateText") + $ExtraArgs + @($script)
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $k6
$psi.Arguments = ($k6Args | ForEach-Object { Format-Argument $_ }) -join ' '
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.RedirectStandardInput = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.StandardOutputEncoding = [Text.Encoding]::UTF8
$psi.StandardErrorEncoding = [Text.Encoding]::UTF8
$psi.WorkingDirectory = (Get-Location).Path

$k6Process = [System.Diagnostics.Process]::Start($psi)
$k6Process.StandardInput.Close()
# Read both streams in the background so k6 never blocks on a full pipe.
$stdoutTask = $k6Process.StandardOutput.ReadToEndAsync()
$stderrTask = $k6Process.StandardError.ReadToEndAsync()

function Get-K6Metric([string]$name) {
    try {
        $response = Invoke-RestMethod -Uri "http://$ApiAddress/v1/metrics/$name" -TimeoutSec 2
        return $response.data.attributes.sample
    }
    catch { return $null }
}

function Stop-K6 {
    $body = '{"data":{"type":"status","id":"default","attributes":{"stopped":true}}}'
    try {
        Invoke-RestMethod -Method Patch -Uri "http://$ApiAddress/v1/status" -ContentType 'application/json' -Body $body -TimeoutSec 5 | Out-Null
    }
    catch {
        if (-not $k6Process.HasExited) { Stop-Process -Id $k6Process.Id -Force }
    }
}

function Write-Status([string]$text, [ConsoleColor]$color = [ConsoleColor]::Gray) {
    $width = 79
    try { $width = [Math]::Max(20, [Console]::WindowWidth - 1) } catch { }
    if ($text.Length -gt $width) { $text = $text.Substring(0, $width) }
    Write-Host ("`r" + $text.PadRight($width)) -NoNewline -ForegroundColor $color
}

if ($Rate -gt 2000) {
    Write-Host ''
    Write-Host "Note: $rateText requests/s is far above what these APIs usually handle on limited hardware. k6 keeps at most" -ForegroundColor Yellow
    Write-Host 'MAX_VUS requests in flight (1000 by default) and counts the rest as Dropped.' -ForegroundColor Yellow
}

Write-Host ''
$stopHint = if ($interactive) { 'Press Esc or Ctrl+C to stop.' } else { "Stops after $StopAfter s." }
Write-Host "Target: $rateText requests/s. $stopHint" -ForegroundColor Cyan
Write-Host ''

$previousTreatCtrlC = $false
# k6's summary uses Unicode box characters.
$previousOutputEncoding = [Console]::OutputEncoding
[Console]::OutputEncoding = [Text.Encoding]::UTF8
if ($interactive) {
    # Deliver Ctrl+C as a key press instead of killing the script, so it stops k6 cleanly like Esc.
    $previousTreatCtrlC = [Console]::TreatControlCAsInput
    [Console]::TreatControlCAsInput = $true
}

$clock = [System.Diagnostics.Stopwatch]::StartNew()
$stopRequested = $false
# Recent (seconds, count) samples: the requests/s shown is averaged over the last 5 seconds.
$samples = New-Object System.Collections.Generic.Queue[object]
$currentRate = 0.0
$nextPoll = 0.0

try {
    while (-not $k6Process.HasExited) {
        if ($interactive -and -not $stopRequested) {
            while ([Console]::KeyAvailable) {
                $key = [Console]::ReadKey($true)
                $isCtrlC = $key.Key -eq [ConsoleKey]::C -and ($key.Modifiers -band [ConsoleModifiers]::Control)
                if ($key.Key -eq [ConsoleKey]::Escape -or $isCtrlC) { $stopRequested = $true }
            }
        }
        if (-not $stopRequested -and $StopAfter -gt 0 -and $clock.Elapsed.TotalSeconds -ge $StopAfter) {
            $stopRequested = $true
        }

        $seconds = $clock.Elapsed.TotalSeconds
        $elapsed = $clock.Elapsed.ToString('hh\:mm\:ss')

        if ($stopRequested) {
            Write-Status "Elapsed $elapsed | Stopping, waiting for the last requests and the summary..." Yellow
            Stop-K6
            break
        }

        if ($seconds -ge $nextPoll) {
            $nextPoll = $seconds + 1
            $requests = Get-K6Metric 'http_reqs'
            if ($null -eq $requests) {
                Write-Status "Elapsed $elapsed | Starting (virtual users and test accounts)..."
            }
            else {
                $count = [long]$requests.count
                $samples.Enqueue(@($seconds, $count))
                while ($samples.Count -gt 1 -and $seconds - $samples.Peek()[0] -gt 5) { [void]$samples.Dequeue() }
                $oldest = $samples.Peek()
                if ($seconds - $oldest[0] -ge 1) { $currentRate = ($count - $oldest[1]) / ($seconds - $oldest[0]) }
                $failed = Get-K6Metric 'http_req_failed'
                $failedCount = if ($failed) { [long][Math]::Round($failed.rate * $count) } else { 0 }
                # Iterations k6 could not start on time because every virtual user was still waiting on a response:
                # the API can't keep up with the rate.
                $dropped = Get-K6Metric 'dropped_iterations'
                $droppedCount = if ($dropped) { [long]$dropped.count } else { 0 }
                $line = 'Elapsed {0} | Requests {1:N0} | {2:N0}/s | Failed {3:N0} | Dropped {4:N0}' -f $elapsed, $count, $currentRate, $failedCount, $droppedCount
                Write-Status $line ($(if ($failedCount -gt 0 -or $droppedCount -gt 0) { [ConsoleColor]::Yellow } else { [ConsoleColor]::Green }))
            }
        }
        Start-Sleep -Milliseconds 100
    }

    $k6Process.WaitForExit()
}
finally {
    if ($interactive) { [Console]::TreatControlCAsInput = $previousTreatCtrlC }
    if (-not $k6Process.HasExited) { $k6Process.Kill() }
}

$stdout = $stdoutTask.Result
$stderr = $stderrTask.Result
# k6 has written its log lines to the file; add the summary and anything printed outside the log
# (a crash prints a dump of every goroutine: keep only its start).
$stderrHead = ($stderr -split "`n" | Select-Object -First 200) -join "`n"
Add-Content -Path $logFile -Value ("`n----- k6 summary -----`n" + $stdout + "`n----- k6 stderr -----`n" + $stderrHead) -Encoding utf8

Write-Host ''
Write-Host ''

# Show k6's summary without its startup banner.
$summaryStart = $stdout.IndexOf([char]0x2588)  # the "█" that starts each summary section
if ($summaryStart -ge 0) {
    $lineStart = $stdout.LastIndexOf("`n", $summaryStart) + 1
    Write-Host $stdout.Substring($lineStart)
}
elseif ($stdout.Trim()) {
    Write-Host $stdout
}

$exitCode = $k6Process.ExitCode
# 103: k6 was stopped through its API, i.e. by Esc / Ctrl+C / -StopAfter. That is the normal way to end.
if ($stopRequested -and $exitCode -eq 103) { $exitCode = 0 }
# k6 exits with 99 when thresholds were crossed (e.g. p95 over the target): a result, not a script error.
if ($exitCode -eq 99) {
    Write-Host 'Done. Some thresholds were crossed (see the summary above).' -ForegroundColor Yellow
}
elseif ($exitCode -ne 0 -and -not $stopRequested) {
    Write-Host "k6 failed (exit code $exitCode):" -ForegroundColor Red
    $reason = $stderr -split "`n" | Where-Object { $_ -match 'fatal error|panic:|exceeds|level=error|ERRO' } | Select-Object -First 5
    if (-not $reason) { $reason = $stderr -split "`n" | Where-Object { $_.Trim() } | Select-Object -First 5 }
    $reason | ForEach-Object { Write-Host "  $_" }
}
Write-Host "Full k6 output: $logFile" -ForegroundColor DarkGray
[Console]::OutputEncoding = $previousOutputEncoding
exit $exitCode
