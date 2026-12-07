# Run with Windows PowerShell -STA, an idle Solid Edge session and a solid .par
# fixture. Only the supplied part's copy and generated documents are used.
param([Parameter(Mandatory=$true)][string]$TestPart)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$name = 'Design Approval Export'
$work = Join-Path $PSScriptRoot ('.work\live-' + [guid]::NewGuid().ToString('N'))
$install = Join-Path $work 'package'
$null = New-Item -ItemType Directory -Path $install -Force
$release = "$name v1.1"
Expand-Archive -LiteralPath (Join-Path $project "Compiled Executables\$release.zip") -DestinationPath $install
$exe = Join-Path $install "$release.exe"
# The ribbon reads the companion PNG. Directly assigned macro buttons can use
# the executable icon. Verify the distribution carries the project's artwork.
foreach ($ext in @('png','ico')) {
    $asset = Join-Path $project "Assets\$name.$ext"
    if ((Get-FileHash -LiteralPath $asset).Hash -ne (Get-FileHash -LiteralPath (Join-Path $install "$name.$ext")).Hash) {
        throw "Packaged $ext differs from the project icon."
    }
}
$stable = Join-Path $install "$name.exe"
Copy-Item -LiteralPath $exe -Destination $stable
$component = Join-Path $work 'Approval test component.par'
Copy-Item -LiteralPath $TestPart -Destination $component
$stem = '00482.7-A'
$date = [DateTime]::Today.ToString('yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture)
$pdf = Join-Path $work "$stem Approval $date.pdf"
$step = Join-Path $work "$stem Approval $date.stp"

function Invoke-Export([switch]$Replace) {
    $process = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
    try {
        if ($Replace) {
            Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
            $clock = [Diagnostics.Stopwatch]::StartNew()
            $button = $null
            while (!$button -and !$process.HasExited -and $clock.Elapsed.TotalSeconds -lt 12) {
                # Start-Process launches test children hidden. Use the same
                # PID-scoped lookup as the preceding package lifecycle check.
                $handle = [ReleaseWindow]::Find($process.Id, $name)
                if ($handle -ne [IntPtr]::Zero) {
                    [void][ReleaseWindow]::ShowWindowAsync($handle,9)
                    $window = [Windows.Automation.AutomationElement]::FromHandle($handle)
                    $match = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'Replace')
                    $button = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $match)
                }
                if (!$button) { Start-Sleep -Milliseconds 100 }
            }
            if (!$button) { throw 'Missing same-day Replace button.' }
            # The .NET Framework WinForms button has a native HWND even on
            # workstations whose accessibility provider omits InvokePattern.
            $buttonHandle = [IntPtr]$button.Current.NativeWindowHandle
            if ($buttonHandle -eq [IntPtr]::Zero -or
                ![ReleaseWindow]::PostMessage($buttonHandle,0x00F5,[IntPtr]::Zero,[IntPtr]::Zero)) {
                throw 'Could not click Replace on the test prompt.'
            }
        }
        if (!$process.WaitForExit(30000) -or $process.ExitCode -ne 0) { throw 'Packaged export did not finish.' }
    } finally {
        if (!$process.HasExited) { [void]$process.CloseMainWindow(); if (!$process.WaitForExit(3000)) { $process.Kill() } }
        $process.Dispose()
    }
}

$app = [Runtime.InteropServices.Marshal]::GetActiveObject('SolidEdge.Application')
$docs = $app.Documents
$before = $docs.Count
$previous = if ($before -gt 0) { $app.ActiveDocument }
$setting = $null
$app.GetGlobalParameter(172, [ref]$setting)
$doc = $null
try {
    $source = Join-Path $work "$stem.dft"
    $doc = $docs.Add('SolidEdge.DraftDocument', 'normal.dft')
    $doc.ActiveSheet.SheetSetup.SheetSizeOption = 13 # ANSI A landscape
    $doc.SaveAs($source)
    $doc.Close($false)
    $doc = $null
    $hash = (Get-FileHash -LiteralPath $source).Hash
    $doc = $docs.Open($source)
    # Add the approval sheet after saving. Its size uniquely identifies which
    # sheet was exported and distinguishes the open drawing from its disk copy.
    $sheet = $doc.Sheets.AddSheet('Unsaved approval sheet', 0)
    $sheet.Activate()
    $sheet.SheetSetup.SheetSizeOption = 15 # ANSI B landscape, 17 x 11 in
    $null = $sheet.Lines2d.AddBy2Points(0.02,0.02,0.12,0.09)
    $app.SetGlobalParameter(172, 1) # All sheets of current type
    Invoke-Export
    $raw = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($pdf))
    # Some PDF drivers describe landscape as a portrait box rotated by 90 degrees.
    $landscape = $raw -match '/MediaBox\s*\[\s*0\s+0\s+1224(?:\.0+)?\s+792(?:\.0+)?\s*\]' -or
        ($raw -match '/MediaBox\s*\[\s*0\s+0\s+792(?:\.0+)?\s+1224(?:\.0+)?\s*\]' -and $raw -match '/Rotate\s+(90|270)\b')
    if ([regex]::Matches($raw,'/Type\s*/Page\b').Count -ne 1 -or !$landscape) {
        throw 'Expected exactly one 17 x 11 in page from the unsaved active sheet.'
    }
    $after = $null
    $app.GetGlobalParameter(172,[ref]$after)
    if ($after -ne 1 -or $app.ActiveDocument.FullName -ne $source -or $doc.ActiveSheet.Name -ne $sheet.Name) {
        throw 'PDF export changed the source selection or sheet preference.'
    }
    Write-Host 'PASS current unsaved sheet, one correct PDF page, filename and preference restoration.'

    # With today's PDF present, the macro waits at its real replacement prompt.
    $originalPdf = (Get-FileHash -LiteralPath $pdf).Hash
    & (Join-Path $project '..\Hammill Common\tests\VerifyWindowShutdown.ps1') -StableExe $stable -VersionedExe $exe -Title $name -MutexName 'Local\Hammill.Macros.DesignApprovalExport'
    if ((Get-FileHash -LiteralPath $pdf).Hash -ne $originalPdf) { throw 'Closing the prompt replaced the PDF.' }
    [IO.File]::WriteAllText($pdf,'disposable same-day collision')
    Invoke-Export -Replace
    if ([IO.FileInfo]::new($pdf).Length -lt 100 -or [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($pdf)) -notmatch '%PDF-') {
        throw 'Confirmed replacement did not produce a PDF.'
    }
    $doc.Close($false)
    $doc = $null
    if ((Get-FileHash -LiteralPath $source).Hash -ne $hash) { throw 'PDF export saved the source drawing.' }
    Write-Host 'PASS same-day cancellation and replacement, source drawing preserved.'

    $source = Join-Path $work "$stem.asm"
    $doc = $docs.Add('SolidEdge.AssemblyDocument')
    $doc.SaveAs($source)
    $doc.Close($false)
    $doc = $null
    $hash = (Get-FileHash -LiteralPath $source).Hash
    $doc = $docs.Open($source)
    $null = $doc.Occurrences.AddByFilename($component)
    Invoke-Export
    $raw = [IO.File]::ReadAllText($step)
    if (!$raw.StartsWith('ISO-10303-21;') -or !$raw.TrimEnd().EndsWith('END-ISO-10303-21;') -or
        !$raw.Contains('MANIFOLD_SOLID_BREP') -or !$raw.Contains('Approval test component') -or !$raw.Contains($stem)) {
        throw 'Expected a STEP assembly with the unsaved solid component.'
    }
    if ($app.ActiveDocument.FullName -ne $source) { throw 'Export changed the active assembly.' }
    $doc.Close($false)
    $doc = $null
    if ((Get-FileHash -LiteralPath $source).Hash -ne $hash -or $docs.Count -ne $before) { throw 'Source or open document count changed.' }
    Write-Host "PASS STEP assembly, unsaved component, source preservation. Test exports in $work"
} finally {
    try { if ($doc) { $doc.Close($false) } }
    finally {
        try { $app.SetGlobalParameter(172, $setting) }
        finally { if ($previous) { $previous.Activate() } }
    }
}
