# Checks the warm Claude session: one claude process, two messages streamed in, two results out.
$info = New-Object System.Diagnostics.ProcessStartInfo 'claude'
$info.Arguments = '-p --model haiku --effort low --dangerously-skip-permissions --input-format stream-json --output-format stream-json --verbose --strict-mcp-config'
$info.RedirectStandardInput = $true
$info.RedirectStandardOutput = $true
$info.UseShellExecute = $false
$info.WorkingDirectory = $env:TEMP
$timer = [Diagnostics.Stopwatch]::StartNew()
$process = [Diagnostics.Process]::Start($info)
function Send([string] $text) {
    $message = @{ type = 'user'; message = @{ role = 'user'; content = @(@{ type = 'text'; text = $text }) } } | ConvertTo-Json -Depth 6 -Compress
    $process.StandardInput.WriteLine($message)
    $process.StandardInput.Flush()
}
function Wait-Result {
    while ($true) {
        $line = $process.StandardOutput.ReadLine()
        if ($null -eq $line) { return 'ended' }
        $message = $line | ConvertFrom-Json -ErrorAction SilentlyContinue
        if ($message.type -eq 'system' -and $message.subtype -eq 'init') { "  init after $($timer.ElapsedMilliseconds) ms" | Write-Host }
        if ($message.type -eq 'result') { return "$($message.result) | $($timer.ElapsedMilliseconds) ms | session $($message.session_id)" }
    }
}
Send 'Reply with exactly the word: one'
"first: $(Wait-Result)"
$timer.Restart()
Send 'Reply with exactly the word: two'
"second: $(Wait-Result)"
"process still running: $(-not $process.HasExited)"
$process.StandardInput.Close()
$process.WaitForExit(5000) | Out-Null
if (!$process.HasExited) { $process.Kill() }
