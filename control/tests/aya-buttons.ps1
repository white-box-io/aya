# End-to-end test of Aya's Allow, Deny and Stop buttons.
# Starts a host script, waits for Aya to show the button, presses it through UI Automation,
# screenshots the top of the screen and prints what the host script returned and how long it took.
param([ValidateSet('Allow', 'Deny', 'Stop')] [string] $Button = 'Allow', [string] $ShotFolder = "$env:TEMP\aya-shots")

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
$exe = Join-Path $PSScriptRoot '..\bin\Release\net10.0-windows10.0.19041.0\pc-control.exe'
$script = if ($Button -eq 'Stop') { 'long-wait.js' } else { 'approval.js' }
New-Item -ItemType Directory -Force $ShotFolder | Out-Null

function Save-TopOfScreen([string] $name) {
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $width = 700; $height = 260
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen([int](($screen.Width - $width) / 2), 0, 0, 0, $bitmap.Size)
    $path = Join-Path $ShotFolder "$name.png"
    $bitmap.Save($path)
    $path
}

function Find-AyaButton([string] $name) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $windowCondition = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), 'Aya'
    $window = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $windowCondition)
    if (!$window) { return $null }
    $buttonCondition = New-Object System.Windows.Automation.AndCondition (
        (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $name),
        (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::Button)))
    $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $buttonCondition)
}

$info = New-Object System.Diagnostics.ProcessStartInfo $exe, "run `"$(Join-Path $PSScriptRoot $script)`""
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$info.UseShellExecute = $false
$process = [Diagnostics.Process]::Start($info)

$found = $null
$deadline = (Get-Date).AddSeconds(10)
while (!$found -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 250
    $found = Find-AyaButton $Button
    if ($found -and $found.Current.IsOffscreen) { $found = $null }
}
Start-Sleep -Milliseconds 500
"before: $(Save-TopOfScreen "$Button-before")"
if (!$found) { "No visible $Button button in Aya."; $process.Kill(); exit 1 }

$pressedAt = Get-Date
$found.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$process.WaitForExit(15000) | Out-Null
$elapsed = [int]((Get-Date) - $pressedAt).TotalMilliseconds
Start-Sleep -Milliseconds 300
"after: $(Save-TopOfScreen "$Button-after")"
"host output: $($process.StandardOutput.ReadToEnd().Trim())"
"host error: $(($process.StandardError.ReadToEnd().Trim() -split "`n")[0])"
"ended $elapsed ms after the press"
