param([string]$LiveRequest, [string]$ExpectedSheet, [string]$ExpectedDraft, [switch]$WindowLifecycle)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $project 'Compiled Executables\Reference Retriever v1.1.exe'
$workRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '.work'))
$work = Join-Path $workRoot ([guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)

function Check($condition, $message) {
    if (-not $condition) { throw $message }
}
function Invoke-Lookup($request) {
    # Match the plain CLR objects supplied by WinForms. PowerShell's wrapped
    # strings/arrays otherwise expose its own recursive adapter properties.
    Add-Type -AssemblyName System.Web.Extensions
    $serializer = New-Object Web.Script.Serialization.JavaScriptSerializer
    $plain = $serializer.DeserializeObject((ConvertTo-Json $request -Depth 8 -Compress))
    $task = $lookup.GetMethod('Run', $static).Invoke($null, [object[]]@($plain, [Threading.CancellationToken]::None))
    $task.GetAwaiter().GetResult()
}
function Start-TestWindow($path) {
    $proc = Start-Process -FilePath $path -PassThru -WindowStyle Hidden
    try {
        $limit = [DateTime]::UtcNow.AddSeconds(12)
        do {
            Start-Sleep -Milliseconds 100
            $proc.Refresh()
            if ($proc.HasExited) { throw 'The test window exited before becoming ready. Close any existing Reference Retriever window before the lifecycle test.' }
            $handle = [RetrieverTestWindows]::Find($proc.Id)
        } while ($handle -eq [IntPtr]::Zero -and [DateTime]::UtcNow -lt $limit)
        Check ($handle -ne [IntPtr]::Zero) 'The primary window did not open.'
        return $proc
    } catch {
        if (!$proc.HasExited) { $proc.Kill(); $proc.WaitForExit() }
        $proc.Dispose()
        throw
    }
}
function Close-TestWindow($proc) {
    try {
        Check ([RetrieverTestWindows]::Close($proc.Id)) 'Could not send close to the test window.'
        Check ($proc.WaitForExit(10000)) 'The primary did not release its instance guard.'
    } finally {
        if (!$proc.HasExited) { $proc.Kill(); $proc.WaitForExit() }
        $proc.Dispose()
    }
}
try {
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
    $lookup = $assembly.GetType('Hammill.ReferenceRetriever.Lookup', $true)
    $static = [Reflection.BindingFlags]'Static,NonPublic'
    $copy = $lookup.GetMethod('CopyDraft', $static)
    $destination = [IO.Directory]::CreateDirectory((Join-Path $work 'Destination')).FullName
    $source = Join-Path $work '12345-07_ID_COLLET.dft'
    [IO.File]::WriteAllBytes($source, [byte[]](1,3,7,42,255))
    $located = Invoke-Lookup @{ op='locate'; number='12345'; detail='7'; description='ID COLLET'; folders=@($work) }
    Check ($located.files.Count -eq 1 -and $located.files[0].path -eq $source) 'Embedded adapter did not find the padded detail.'
    $argsCopy = [object[]]@($located.files[0].path, $destination, [Threading.CancellationToken]::None)
    $target = $copy.Invoke($null, $argsCopy)
    Check ((Get-FileHash -LiteralPath $source).Hash -eq (Get-FileHash -LiteralPath $target).Hash) 'The copied draft differs from its source.'
    $refused = $false
    try { [void]$copy.Invoke($null, $argsCopy) } catch { $refused = $_.Exception.GetBaseException() -is [IO.IOException] }
    Check $refused 'Existing destination was not protected.'
    $cancelled = New-Object Threading.CancellationTokenSource
    try {
        $cancelled.Cancel()
        $other = [IO.Directory]::CreateDirectory((Join-Path $work 'Cancelled')).FullName
        try { [void]$copy.Invoke($null, [object[]]@([string]$source, [string]$other, $cancelled.Token)) }
        catch { if ($_.Exception.GetBaseException() -isnot [OperationCanceledException]) { throw } }
        Check (@(Get-ChildItem -LiteralPath $other -Force).Count -eq 0) 'An interrupted copy left an output file.'
    } finally { $cancelled.Dispose() }
    Write-Output 'PASS packaged lookup, byte-identical copy, collision and cancellation'

    if ($LiveRequest) {
        Check ($ExpectedSheet -and $ExpectedDraft -match '^(\d{5})[-_ ]+0*(\d+[a-z]?)(?![a-z0-9])') 'Supply the expected assembly PDF name and detail draft name.'
        $designNumber = $Matches[1]
        $expectedDetail = $Matches[2]
        $matched = Invoke-Lookup @{op='search';query=$LiveRequest;doctor=$true}
        $design = @($matched.designs | Where-Object number -eq $designNumber)[0]
        Check ($design.preferred -eq $ExpectedSheet) 'The verified source sheet was not ranked for the design.'
        $inspected = Invoke-Lookup @{op='inspect';number=$design.number;component=$matched.component;preferred=$design.preferred;preferredPage=$design.preferredPage}
        $bom = @($inspected.rows | Where-Object { $_.sourceSheet -and $_.detail.TrimStart('0') -eq $expectedDetail })[0]
        Check ($null -ne $bom) 'The verified source sheet did not resolve to the expected component.'
        $found = Invoke-Lookup @{op='locate'; number=$bom.number; detail=$bom.detail; description=$bom.description; folders=$bom.folders}
        Check ($found.files.Count -eq 1 -and $found.files[0].name -eq $ExpectedDraft -and $found.files[0].named) ('Live draft mismatch. ' + ($found.issues -join ' '))
        Write-Output ('PASS read-only live lookup: ' + $found.files[0].path)
    }
    if ($WindowLifecycle) {
        # Process.MainWindowHandle deliberately ignores hidden windows. Locate
        # our own test PID's caption so the desktop can stay undisturbed.
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class RetrieverTestWindows {
    delegate bool Visitor(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor v, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder b, int n);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
    public static IntPtr Find(int pid) {
        IntPtr found=IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr ignored) {
            int owner;
            GetWindowThreadProcessId(h,out owner);
            if(owner!=pid) return true;
            var title=new StringBuilder(100);
            GetWindowText(h,title,title.Capacity);
            if(title.ToString()!="Reference Retriever") return true;
            found=h;
            return false;
        },IntPtr.Zero);
        return found;
    }
    public static bool Close(int pid) {
        var h=Find(pid);
        return h!=IntPtr.Zero && PostMessage(h,0x0010,IntPtr.Zero,IntPtr.Zero);
    }
}
'@
        $installed = Join-Path $work 'Reference Retriever.exe'
        Copy-Item -LiteralPath $exe -Destination $installed
        $primary = Start-TestWindow $installed
        try {
            $duplicate = Start-Process -FilePath $installed -PassThru -WindowStyle Hidden
            try {
                Check ($duplicate.WaitForExit(4000) -and $duplicate.ExitCode -eq 0) 'The duplicate launch did not exit.'
                $primary.Refresh()
                Check (!$primary.HasExited -and [RetrieverTestWindows]::Find($primary.Id) -ne [IntPtr]::Zero) 'The original window was lost.'
            } finally {
                if (!$duplicate.HasExited) { $duplicate.Kill(); $duplicate.WaitForExit() }
                $duplicate.Dispose()
            }
        } finally { Close-TestWindow $primary }
        Copy-Item -LiteralPath $exe -Destination $installed -Force
        Close-TestWindow (Start-TestWindow $installed)
        Write-Output 'PASS packaged duplicate launch, close, replacement and relaunch'
    }
} finally {
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($work)) -eq $workRoot) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
