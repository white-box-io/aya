# Shows Aya's approval card, captures it, presses a button, captures the result and prints both
# side by side as one small base64 JPEG (for remote review of the design).
param([string] $Press = 'Allow', [int] $Quality = 70)
Add-Type -AssemblyName UIAutomationClient, System.Drawing
$shots = "$env:TEMP\aya-shots"
New-Item -ItemType Directory -Force $shots | Out-Null
$job = Start-Job { & "$using:PSScriptRoot\..\..\control\bin\Release\net10.0-windows10.0.19041.0\pc-control.exe" run "$using:PSScriptRoot\..\..\control\tests\approval.js" }
Start-Sleep 2.5
& "$PSScriptRoot\shot-aya.ps1" -Path "$shots\first.png" | Out-Null
$condition = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), 'Aya'
$window = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst('Children', $condition)
$button = $window.FindFirst('Descendants', (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $Press))
$button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 450
& "$PSScriptRoot\shot-aya.ps1" -Path "$shots\second.png" | Out-Null
Receive-Job $job -Wait | Out-Null
$first = [System.Drawing.Image]::FromFile("$shots\first.png")
$second = [System.Drawing.Image]::FromFile("$shots\second.png")
$canvas = New-Object System.Drawing.Bitmap ($first.Width + $second.Width + 8), ([Math]::Max($first.Height, $second.Height))
$graphics = [System.Drawing.Graphics]::FromImage($canvas)
$graphics.Clear([System.Drawing.Color]::FromArgb(255, 0, 255))
$graphics.DrawImage($first, 0, 0)
$graphics.DrawImage($second, $first.Width + 8, 0)
$first.Dispose(); $second.Dispose()
$codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
$parameters = New-Object System.Drawing.Imaging.EncoderParameters 1
$parameters.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), ([long]$Quality)
$stream = New-Object IO.MemoryStream
$canvas.Save($stream, $codec, $parameters)
[Convert]::ToBase64String($stream.ToArray())
