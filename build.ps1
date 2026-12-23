# Builds EdgeDock.exe with the C# compiler that ships with Windows. Nothing to install.
# -Win7 makes the version for Windows 7: without the parts that system does not have.
param([string]$Out = "$PSScriptRoot\EdgeDock.exe", [switch]$Win7)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$md = "$env:WINDIR\System32\WinMetadata"
$ico = Join-Path $PSScriptRoot 'src\app.ico'

if (-not (Test-Path $ico)) {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object Drawing.Bitmap 256, 256
    $g = [Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'
    function Add-RoundRect($brush, $x, $y, $w, $h, $r) {
        $p = New-Object Drawing.Drawing2D.GraphicsPath; $d = 2 * $r
        $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
        $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
        $p.CloseFigure(); $g.FillPath($brush, $p)
    }
    $rect = New-Object Drawing.Rectangle 0, 0, 256, 256
    $blue = New-Object Drawing.Drawing2D.LinearGradientBrush $rect, ([Drawing.Color]::FromArgb(74, 158, 255)), ([Drawing.Color]::FromArgb(110, 80, 230)), 60
    $white = New-Object Drawing.SolidBrush ([Drawing.Color]::White)
    Add-RoundRect $blue 8 8 240 240 56
    Add-RoundRect $white 40 48 44 160 16
    Add-RoundRect $white 100 48 116 44 14
    Add-RoundRect $white 100 106 116 44 14
    Add-RoundRect $white 100 164 80 44 14
    $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $png = $ms.ToArray()
    $w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]1)
    $w.Write([byte[]](0, 0, 0, 0)); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$png.Length); $w.Write([uint32]22)
    $w.Write($png); $w.Close()
}

$refs = @(
    'System.dll', 'System.Core.dll', 'System.IO.Compression.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll', 'System.Management.dll', 'System.Xaml.dll', 'Microsoft.CSharp.dll',
    'System.Runtime.dll', 'System.Threading.Tasks.dll', 'System.Runtime.WindowsRuntime.dll', 'System.Runtime.InteropServices.WindowsRuntime.dll',
    'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\UIAutomationClient.dll', 'WPF\UIAutomationTypes.dll'
) | ForEach-Object { "/r:$fw\$_" }
# Codes that are not in this folder are left out, and so is their line on the page.
$codes = 'group', 'wechat', 'alipay' | Where-Object { Test-Path "$PSScriptRoot\src\codes\$_.png" } | ForEach-Object { "/resource:$PSScriptRoot\src\codes\$_.png,$_.png" }
$more = @(); $manifest = 'app.manifest'
if ($Win7) {
    $refs = $refs | Where-Object { $_ -notmatch 'WindowsRuntime' }; $manifest = 'win7\app.manifest'
    $more = '/define:WIN7', "/resource:$PSScriptRoot\src\win7\icons.ttf,icons.ttf", "/resource:$PSScriptRoot\src\win7\pinyin.txt,pinyin.txt"
} else { $refs += 'Windows.Foundation', 'Windows.Media', 'Windows.Storage', 'Windows.Devices', 'Windows.Networking' | ForEach-Object { "/r:$md\$_.winmd" } }

& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/win32icon:$ico" "/win32manifest:$PSScriptRoot\src\$manifest" "/out:$Out" $codes $more $refs "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE) { throw "Build failed" }
"Built $Out"
