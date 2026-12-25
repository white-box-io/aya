# Starts the voice sidecar and transcribes the model's sample wave files through the streaming path.
$exe = Join-Path $PSScriptRoot '..\bin\Release\net10.0-windows10.0.19041.0\win-x64\AyaVoice.exe'
$models = Resolve-Path (Join-Path $PSScriptRoot '..\models')
$info = New-Object System.Diagnostics.ProcessStartInfo $exe, "`"$models`""
$info.RedirectStandardInput = $true
$info.RedirectStandardOutput = $true
$info.UseShellExecute = $false
$process = [Diagnostics.Process]::Start($info)
$waves = Get-ChildItem (Join-Path $models 'sherpa-onnx-nemo-streaming-fast-conformer-transducer-en-480ms-int8\test_wavs') -Filter *.wav
foreach ($wave in $waves) {
    $path = $wave.FullName.Replace('\', '\\')
    $process.StandardInput.WriteLine("{`"cmd`":`"transcribe`",`"path`":`"$path`"}")
    do { $line = $process.StandardOutput.ReadLine() } until ($line -match 'transcript|error')
    "$($wave.Name) ($([math]::Round((Get-Item $wave.FullName).Length / 32000, 1)) s): $line"
}
$process.StandardInput.Close()
$process.WaitForExit(3000) | Out-Null
if (!$process.HasExited) { $process.Kill() }
