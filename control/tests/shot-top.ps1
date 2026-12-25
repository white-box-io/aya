Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$width = 800
$bitmap = New-Object System.Drawing.Bitmap $width, 120
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.CopyFromScreen(($screen.Width - $width) / 2, 0, 0, 0, $bitmap.Size)
$bitmap.Save($args[0])
