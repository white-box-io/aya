# Downloads the speech recognition model (662 MB) into voice\models and checks every file.
# The model is NVIDIA's, under the NVIDIA Open Model License: see THIRD-PARTY-NOTICES.md.
$ErrorActionPreference = 'Stop'
$name = 'sherpa-onnx-nemotron-speech-streaming-en-0.6b-560ms-int8-2026-04-25'
# One fixed version, so the files can never change under us.
$source = "https://huggingface.co/csukuangfj2/$name/resolve/52056fdc070914a48dcd68b31b44d6a6f5b85902"
$files = [ordered]@{
    'tokens.txt'        = 'dc0b4584ab2e4ddbf888425c076c61b736e7356a015250db7d307e6f1a8188ff'
    'joiner.int8.onnx'  = 'a35eac38a22ebceb04d230ed7afe0d68f446ba6914a036b97f14fece95967e23'
    'decoder.int8.onnx' = '0be9702c2f427a2b6bb241d298e0d3836a558de1f5b9fd3018f1cce6e2b3fa98'
    'encoder.int8.onnx' = '7d932213491ad355c6e5576705dc3494731a52af87d7a1b954559340147909d8'
}
$folder = Join-Path $PSScriptRoot "models\$name"
if (Test-Path $folder) { 'The speech model is already here.'; return }

# The folder gets its real name only when every file is complete.
$unfinished = "$folder.part"
New-Item -ItemType Directory -Force $unfinished | Out-Null
foreach ($file in $files.Keys) {
    "Downloading $file"
    $path = Join-Path $unfinished $file
    & "$env:SystemRoot\System32\curl.exe" -fL --retry 3 --progress-bar -o $path "$source/$file"
    if ($LASTEXITCODE -ne 0) { throw "The download of $file failed. Please try again." }
    if ((Get-FileHash $path -Algorithm SHA256).Hash -ne $files[$file]) { throw "$file was damaged on the way. Please try again." }
}
Rename-Item $unfinished $name
'The speech model is ready.'
