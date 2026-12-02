# Run only on disposable installed copies. The file replacement below is part of the test.
param([Parameter(Mandatory=$true)][string]$StableExe,
      [Parameter(Mandatory=$true)][string]$VersionedExe,
      [Parameter(Mandatory=$true)][string]$Title,
      [Parameter(Mandatory=$true)][string]$MutexName,
      [scriptblock]$WhenReady)
$ErrorActionPreference='Stop'
$StableExe=(Get-Item -LiteralPath $StableExe -ErrorAction Stop).FullName
$VersionedExe=(Get-Item -LiteralPath $VersionedExe -ErrorAction Stop).FullName
if($StableExe -eq $VersionedExe -or (Get-FileHash -LiteralPath $StableExe).Hash -ne (Get-FileHash -LiteralPath $VersionedExe).Hash){
    throw 'Supply two separate, byte-identical installed copies of the same release.'
}
if(!('ReleaseWindow' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class ReleaseWindow {
    delegate bool Visitor(IntPtr window, IntPtr ignored);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visitor, IntPtr param);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    public static IntPtr Find(int pid, string caption) {
        IntPtr found=IntPtr.Zero;
        EnumWindows(delegate(IntPtr window,IntPtr unused){
            uint owner;GetWindowThreadProcessId(window,out owner);
            if(owner!=pid)return true;
            var title=new StringBuilder(256);GetWindowText(window,title,title.Capacity);
            if(title.ToString()!=caption)return true;
            found=window;return false;
        },IntPtr.Zero);
        return found;
    }
}
'@
}
function Wait-For([scriptblock]$condition,[string]$failure){
    $timer=[Diagnostics.Stopwatch]::StartNew()
    do {if((& $condition)){return};Start-Sleep -Milliseconds 50}while($timer.ElapsedMilliseconds -lt 10000)
    throw $failure
}
function Assert-GuardReleased {
    $guard=$null
    if([Threading.Mutex]::TryOpenExisting($MutexName,[ref]$guard)){
        $guard.Dispose();throw "Instance guard is in use: $MutexName"
    }
}
Assert-GuardReleased
foreach($exe in @($VersionedExe,$StableExe)){
    $primary=$null;$duplicate=$null
    try{
        $primary=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
        Wait-For { [ReleaseWindow]::Find($primary.Id,$Title) -ne [IntPtr]::Zero } "Missing primary window: $Title"
        $window=[ReleaseWindow]::Find($primary.Id,$Title)
        [void][ReleaseWindow]::ShowWindowAsync($window,9)
        if($WhenReady){& $WhenReady $primary $window}
        [void][ReleaseWindow]::ShowWindowAsync($window,6)
        Wait-For { [ReleaseWindow]::IsIconic($window) } 'Unable to minimize the test window.'
        $other=if($exe -eq $StableExe){$VersionedExe}else{$StableExe}
        $duplicate=Start-Process -FilePath $other -WindowStyle Hidden -PassThru
        if(!$duplicate.WaitForExit(5000) -or $duplicate.ExitCode -ne 0){throw 'Duplicate launch did not exit cleanly.'}
        Wait-For { !$primary.HasExited -and ![ReleaseWindow]::IsIconic($window) } 'Duplicate launch did not restore the original window.'
        if(![ReleaseWindow]::IsWindowEnabled($window)){throw 'Unexpected modal window still open at shutdown.'}
        $time=[Diagnostics.Stopwatch]::StartNew()
        if(![ReleaseWindow]::PostMessage($window,0x0010,[IntPtr]::Zero,[IntPtr]::Zero)){throw 'Could not request normal window close.'}
        if(!$primary.WaitForExit(8000) -or $primary.ExitCode -ne 0){throw 'Primary process did not exit cleanly.'}
        $ms=$time.ElapsedMilliseconds
        Assert-GuardReleased
        # Replace the same path atomically and verify the exact release bytes.
        $copy=$exe+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
        try{
            [IO.File]::Copy($other,$copy)
            [IO.File]::Replace($copy,$exe,[NullString]::Value)
            if((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath $other).Hash){throw 'Replaced file differs.'}
        }finally{if([IO.File]::Exists($copy)){[IO.File]::Delete($copy)}}
        "PASS $([IO.Path]::GetFileName($exe)): duplicate exited, original restored, closed in $ms ms, guard released and executable replaced."
    }finally{
        # A failed regression must not leave our test children locking the install.
        foreach($child in @($duplicate,$primary)){
            if($child){
                if(!$child.HasExited){[void]$child.CloseMainWindow();if(!$child.WaitForExit(2500)){$child.Kill();$child.WaitForExit()}}
                $child.Dispose()
            }
        }
    }
}
