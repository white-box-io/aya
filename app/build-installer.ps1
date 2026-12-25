# Builds the Aya Windows installer:
# 1. publishes the pc-control host and the voice sidecar (self-contained, so the PC needs no .NET),
# 2. copies the speech recognition model,
# 3. builds the Tauri app and its NSIS installer.
# Output: src-tauri\target\release\bundle\nsis\Aya_<version>_x64-setup.exe
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$repository = Split-Path $root
$bundle = Join-Path $root 'aya-bundle'
$sidecars = Join-Path $bundle 'sidecars'
$models = Join-Path $bundle 'models'
$hostProject = Join-Path $repository 'control\pc-control.csproj'
$voiceProject = Join-Path $repository 'voice\AyaVoice.csproj'
$voiceModels = Join-Path $repository 'voice\models'

Remove-Item $bundle -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $sidecars, $models | Out-Null

foreach ($project in $hostProject, $voiceProject) {
    # Its own output folder, so an Aya that is running from the source folder does not lock the files.
    $output = Join-Path $bundle "build\$((Get-Item $project).BaseName)\"
    dotnet publish $project -c Release -r win-x64 --self-contained true -o $sidecars -nologo -v q -p:DebugType=none "-p:BaseOutputPath=$output"
    if ($LASTEXITCODE -ne 0) { throw "publish failed: $project" }
}

# Nemotron 0.6b: far more accurate than the small fast-conformer, with punctuation.
$asr = 'sherpa-onnx-nemotron-speech-streaming-en-0.6b-560ms-int8-2026-04-25'
New-Item -ItemType Directory -Force (Join-Path $models $asr) | Out-Null
Copy-Item (Join-Path $voiceModels "$asr\*.onnx"), (Join-Path $voiceModels "$asr\tokens.txt") (Join-Path $models $asr)

# NVIDIA's license asks for both of these next to the model.
Copy-Item (Join-Path $root 'licenses\nvidia-open-model-license.pdf') (Join-Path $models $asr)
Set-Content (Join-Path $models "$asr\Notice.txt") 'Licensed by NVIDIA Corporation under the NVIDIA Open Model License'

# Kokoro is not included: the user can install it from the settings (voice/KokoroFiles.cs).

foreach ($file in 'LICENSE', 'NOTICE', 'THIRD-PARTY-NOTICES.md') { Copy-Item (Join-Path $repository $file) $bundle }
Copy-Item (Join-Path $root 'licenses') $bundle -Recurse

$env:RUSTC_WRAPPER = ''
# Rust writes source paths into the program; without this they would show the builder's user name.
$env:RUSTFLAGS = "--remap-path-prefix=$HOME=home --remap-path-prefix=$repository=aya"
Push-Location (Join-Path $root 'src-tauri')
try {
    cargo tauri build --config tauri.bundle.conf.json
    if ($LASTEXITCODE -ne 0) { throw 'tauri build failed' }
} finally {
    Pop-Location
}
Get-ChildItem (Join-Path $root 'src-tauri\target\release\bundle\nsis') -Filter *.exe | ForEach-Object { "$($_.FullName)  $([math]::Round($_.Length / 1MB)) MB" }
