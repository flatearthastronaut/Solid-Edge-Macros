$ErrorActionPreference = 'Stop'
$packageRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../Compiled Executables')).Path
$fixture = Join-Path $PSScriptRoot ('bin/Lifecycle-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixture | Out-Null
$source = Join-Path $packageRoot 'Basic Detail Assist v0.10.0.exe'
$binary = Join-Path $fixture 'Basic Detail Assist v0.10.0.exe'
Copy-Item -LiteralPath $source -Destination $binary
# A hidden automated launch has no Process.MainWindowHandle. Locate exactly
# the starter form on the fixture's UI thread, including when it is minimized.
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Diagnostics;
public static class StarterWindow {
    delegate bool Visit(IntPtr h, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(int tid, Visit callback, IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder text,int size);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
    public static IntPtr Find(Process process) {
        IntPtr result=IntPtr.Zero;
        foreach(ProcessThread thread in process.Threads) {
            EnumThreadWindows(thread.Id,delegate(IntPtr h,IntPtr data) {
                var text=new StringBuilder(256);GetWindowText(h,text,text.Capacity);
                if(text.ToString()!="Basic Detail Assist Start Tool for Round Parts")return true;
                result=h;return false;
            },IntPtr.Zero);
            if(result!=IntPtr.Zero)break;
        }
        return result;
    }
    public static bool Close(Process process) {
        var window=Find(process);
        return window!=IntPtr.Zero&&PostMessage(window,0x10,IntPtr.Zero,IntPtr.Zero);
    }
}
'@
function Start-Primary {
    $instance = Start-Process -FilePath $binary -WorkingDirectory $fixture -PassThru -WindowStyle Hidden
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    do {
        $instance.Refresh()
        if ($instance.HasExited) { throw 'The primary instance exited during startup.' }
        if ([StarterWindow]::Find($instance) -ne [IntPtr]::Zero) { return $instance }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    $instance.Kill()
    throw 'The starter window did not appear.'
}
function Close-Primary($instance) {
    if (![StarterWindow]::Close($instance) -or !$instance.WaitForExit(10000)) { throw 'Closing the starter window failed.' }
}
$primary = $null
try {
    $primary = Start-Primary
    $duplicate = Start-Process -FilePath $binary -WorkingDirectory $fixture -WindowStyle Hidden -PassThru
    if (!$duplicate.WaitForExit(3000) -or $duplicate.ExitCode -ne 0 -or $primary.HasExited) { throw 'Duplicate launch failed.' }
    Close-Primary $primary
    Copy-Item -LiteralPath $source -Destination $binary -Force
    $primary = Start-Primary
    Close-Primary $primary
    Write-Host 'PASS packaged launch, duplicate exit, normal close, executable replacement and relaunch.'
} finally {
    if ($primary -and !$primary.HasExited) { $null = [StarterWindow]::Close($primary) }
}
