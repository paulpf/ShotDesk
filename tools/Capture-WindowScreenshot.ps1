#requires -Version 5.1
<#
.SYNOPSIS
    Nimmt ein einzelnes Fenster per PrintWindow auf (Diagnosehilfe für RDP-/VM-Sitzungen).

.DESCRIPTION
    Ergänzt die normale Bildschirmaufnahme für Umgebungen, in denen kein aktiver
    Eingabe-Desktop verfügbar ist. PrintWindow lässt das Zielfenster seinen Inhalt
    selbst in einen Speicherkontext zeichnen.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [long]$WindowHandle,

    [Parameter(Mandatory = $true)]
    [string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$windowHandlePointer = [IntPtr]$WindowHandle

if (-not ('ShotDesk.WindowCaptureNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

namespace ShotDesk
{
    public static class WindowCaptureNative
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint flags);
    }
}
'@
}

$rect = New-Object ShotDesk.WindowCaptureNative+RECT
if (-not [ShotDesk.WindowCaptureNative]::GetWindowRect($windowHandlePointer, [ref]$rect)) {
    throw 'GetWindowRect ist fehlgeschlagen.'
}

$width = $rect.Right - $rect.Left
$height = $rect.Bottom - $rect.Top
if ($width -le 0 -or $height -le 0) {
    throw "Ungültige Fenstergröße: ${width}x${height}"
}

$bitmap = New-Object System.Drawing.Bitmap($width, $height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
try {
    $hdc = $graphics.GetHdc()
    try {
        # PW_RENDERFULLCONTENT = 2 (Windows 8.1+)
        $ok = [ShotDesk.WindowCaptureNative]::PrintWindow($windowHandlePointer, $hdc, 2)
        if (-not $ok) {
            $ok = [ShotDesk.WindowCaptureNative]::PrintWindow($windowHandlePointer, $hdc, 0)
        }
    }
    finally {
        $graphics.ReleaseHdc($hdc)
    }
}
finally {
    $graphics.Dispose()
}

$outputFullPath = [System.IO.Path]::GetFullPath($OutputPath)
$directory = [System.IO.Path]::GetDirectoryName($outputFullPath)
if (-not (Test-Path -LiteralPath $directory)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$bitmap.Save($outputFullPath, [System.Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()
Write-Host "Fensteraufnahme gespeichert: $outputFullPath (${width}x${height}, PrintWindow=$ok)"
