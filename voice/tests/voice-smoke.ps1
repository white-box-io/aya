# Starts the voice sidecar, plays a chime and speaks one line.
$exe = Join-Path $PSScriptRoot '..\bin\Release\net10.0-windows10.0.19041.0\win-x64\AyaVoice.exe'
$models = Join-Path $PSScriptRoot '..\models'
$info = New-Object System.Diagnostics.ProcessStartInfo $exe, "`"$models`""
$info.RedirectStandardInput = $true
$info.RedirectStandardOutput = $true
$info.UseShellExecute = $false
$timer = [Diagnostics.Stopwatch]::StartNew()
$process = [Diagnostics.Process]::Start($info)
$process.StandardInput.WriteLine('{"cmd":"chime","name":"start"}')
$speakAt = $timer.ElapsedMilliseconds
$process.StandardInput.WriteLine('{"cmd":"speak","text":"Hi, I am Aya. Ready when you are."}')
while ($timer.Elapsed.TotalSeconds -lt 60) {
    $line = $process.StandardOutput.ReadLine()
    "{0,6} ms  {1}" -f ($timer.ElapsedMilliseconds - $speakAt), $line
    if ($line -match '"spoken"|"error"') { break }
}
$process.StandardInput.Close()
$process.WaitForExit(3000) | Out-Null
if (!$process.HasExited) { $process.Kill() }
