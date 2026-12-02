Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$log = Join-Path $env:APPDATA 'WriterForge\popup-debug.log'
$out = 'D:\WriterForge\menu-shot.png'
$seen = if (Test-Path $log) { (Get-Item $log).Length } else { 0 }
while ($true) {
    Start-Sleep -Milliseconds 300
    if ((Test-Path $log) -and (Get-Item $log).Length -gt $seen) {
        Start-Sleep -Milliseconds 400
        $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
        $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
        $bmp.Save($out)
        $g.Dispose(); $bmp.Dispose()
        $seen = (Get-Item $log).Length
        Write-Output "captured at $(Get-Date -Format HH:mm:ss)"
    }
}
