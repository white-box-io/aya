# Builds pc-control while other AIs are still using it: files in use are renamed, so running copies
# keep working and new ones start from the new build. Old copies are removed on a later build.
$ErrorActionPreference = 'Stop'
$output = Join-Path $PSScriptRoot 'bin\Release\net10.0-windows10.0.19041.0'
Get-ChildItem $output -Filter '*.old-*' -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
foreach ($name in 'pc-control.exe', 'pc-control.dll', 'pc-control.pdb') {
    $file = Join-Path $output $name
    if (Test-Path $file) { Rename-Item $file "$name.old-$([DateTimeOffset]::Now.ToUnixTimeSeconds())" }
}
dotnet build (Join-Path $PSScriptRoot 'pc-control.csproj') -c Release -nologo -v q
exit $LASTEXITCODE
