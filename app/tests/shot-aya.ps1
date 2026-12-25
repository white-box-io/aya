# Captures the Aya window (with a small margin) and prints it as base64 PNG, or saves it with -Path.
param([string] $Path = '', [int] $Margin = 12, [int] $Scale = 1)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
# Without this, captures on a scaled monitor use virtualised coordinates and miss the window.
Add-Type -Name Dpi -Namespace Native -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);'
[Native.Dpi]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null
$condition = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), 'Aya'
$window = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $condition)
if (!$window) { 'Aya window not found'; exit 1 }
$box = $window.Current.BoundingRectangle
if ($box.Width -le 0) { 'Aya window is hidden'; exit 1 }
$width = [int]$box.Width + 2 * $Margin
$height = [int]$box.Height + 2 * $Margin
$bitmap = New-Object System.Drawing.Bitmap $width, $height
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.CopyFromScreen([int]$box.X - $Margin, [int]$box.Y - $Margin, 0, 0, $bitmap.Size)
if ($Scale -gt 1) {
    $bigger = New-Object System.Drawing.Bitmap ($width * $Scale), ($height * $Scale)
    $big = [System.Drawing.Graphics]::FromImage($bigger)
    $big.InterpolationMode = 'NearestNeighbor'
    $big.DrawImage($bitmap, 0, 0, $width * $Scale, $height * $Scale)
    $bitmap = $bigger
}
if ($Path) { $bitmap.Save($Path); "saved $Path ($width x $height at $($box.X),$($box.Y))"; exit 0 }
$stream = New-Object IO.MemoryStream
$bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
"box $($box.X),$($box.Y) $($box.Width)x$($box.Height)"
[Convert]::ToBase64String($stream.ToArray())
