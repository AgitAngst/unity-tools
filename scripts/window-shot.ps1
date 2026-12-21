# Screenshot of one window by (part of) its title through PrintWindow: works when the window is
# covered by other windows and never captures anything else on the screen.
#
#   powershell -File scripts\window-shot.ps1 -Title "VR Scene Audit" -Out E:\shots\window.png
#   -ResizeWidth <px>  temporarily narrows the window for the shot (for a narrow Scene view), then restores it.
#
# Exit code: 0 - saved, 1 - window not found or capture failed.
param(
    [Parameter(Mandatory = $true)][string]$Title,
    [Parameter(Mandatory = $true)][string]$Out,
    [int]$ResizeWidth = 0
)

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class WinShot {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public static IntPtr Find(string part) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            if (!IsWindowVisible(h)) return true;
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            if (sb.ToString().IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
"@

# Real pixel sizes under display scaling, otherwise the window rectangle is scaled down and cut.
[void][WinShot]::SetProcessDPIAware()
$hwnd = [WinShot]::Find($Title)
if ($hwnd -eq [IntPtr]::Zero) { Write-Output "window not found: $Title"; exit 1 }
$r = New-Object WinShot+RECT
[void][WinShot]::GetWindowRect($hwnd, [ref]$r)
$orig = @{ Left = $r.Left; Top = $r.Top; Width = $r.Right - $r.Left; Height = $r.Bottom - $r.Top }
if ($ResizeWidth -gt 0) {
    # SWP_NOZORDER (4): narrow the editor window so its Scene view is small, let it repaint, capture below.
    [void][WinShot]::SetWindowPos($hwnd, [IntPtr]::Zero, $r.Left, $r.Top, $ResizeWidth, $orig.Height, 4)
    Start-Sleep -Milliseconds 800
    [void][WinShot]::GetWindowRect($hwnd, [ref]$r)
}
$w = $r.Right - $r.Left
$h = $r.Bottom - $r.Top
$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
# 2 = PW_RENDERFULLCONTENT: also captures DirectX content such as the Unity editor.
$ok = [WinShot]::PrintWindow($hwnd, $hdc, 2)
$g.ReleaseHdc($hdc)
$g.Dispose()
if (-not $ok) { Write-Output "PrintWindow failed"; exit 1 }
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
if ($ResizeWidth -gt 0) {
    [void][WinShot]::SetWindowPos($hwnd, [IntPtr]::Zero, $orig.Left, $orig.Top, $orig.Width, $orig.Height, 4)
}
Write-Output "saved $Out ($w x $h)"
exit 0
