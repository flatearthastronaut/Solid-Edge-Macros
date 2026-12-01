# Run with 64-bit Windows PowerShell and a running Solid Edge session.
param([Parameter(Mandatory=$true)][string]$DesignFolder)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$source = (Resolve-Path $DesignFolder).Path
$drawing = '21930-00 Assembly.dft'
if (-not (Test-Path -LiteralPath (Join-Path $source $drawing))) { throw "Missing $drawing" }
$trial = Join-Path $project ('.work\Trial-' + [guid]::NewGuid().ToString('N').Substring(0,8))

# Preserve the relative model links. All writes, including Save and view
# updates, take place on a new test copy. Leave that drawing available for review.
foreach ($file in (Get-ChildItem -LiteralPath $source -Recurse -File)) {
    if ($file.Name -ne $drawing -and $file.Extension -notin '.asm','.par','.psm','.cfg') { continue }
    $dest = Join-Path $trial $file.FullName.Substring($source.Length + 1)
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)) | Out-Null
    [IO.File]::Copy($file.FullName, $dest)
}

$binary = [Reflection.Assembly]::LoadFrom((Join-Path $project 'Compiled Executables\Callout Part Display v1.0.exe'))
$run = $binary.GetType('CalloutPartDisplay.Engine').GetMethod('Run', [Reflection.BindingFlags]'Static,NonPublic')
function Test-Run($document, $changed, $already, $tagged = 2) {
    $result = $run.Invoke($null, [object[]]@($document))
    Write-Host $result.ToString()
    foreach ($item in @{ Tagged=$tagged; Changed=$changed; Already=$already }.GetEnumerator()) {
        $value = $result.GetType().GetField($item.Key,'Instance,NonPublic').GetValue($result)
        if ($value -ne $item.Value) { throw "Expected $($item.Value) for $($item.Key), got $value." }
    }
    if ($result.GetType().GetField('Issues','Instance,NonPublic').GetValue($result).Count) { throw 'Unexpected review entries.' }
}

$screw = 'Screw_ANSI_B18_3_A_3I8x1_1I2_v6.50.par:4'
$body = 'body 21930.par:1'
function Get-Display($document) {
    $snapshot = @{}
    foreach ($sheet in $document.Sheets) {
        if ($sheet.SectionType -ne 0) { continue }
        foreach ($view in $sheet.DrawingViews) {
            $index = $view.Index
            # Both revolved section views contain two assembly roots. The REF
            # leader terminates on the body in the second root of view 3.
            $roots = $view.ModelMembers
            for ($r = 1; $r -le $roots.Count; $r++) {
                $root = $roots.Item($r)
                foreach ($part in $root.ModelMembers) {
                    $name = $part.ComponentName
                    foreach ($leaf in $part.ModelMembers) {
                        $key = "$($sheet.Name)|$index|$r|$name|$($leaf.RoadMap)|$($leaf.ComponentName)"
                        if ($snapshot.ContainsKey($key)) { throw "Duplicate verification key $key" }
                        $snapshot[$key] = @($leaf.DeriveDisplayAsReferenceFromAsm, $leaf.DisplayAsReference, $leaf.VisibleEdgeStyleName)
                    }
                }
            }
        }
    }
    return $snapshot
}

$path = Join-Path $trial $drawing
$app = [Runtime.InteropServices.Marshal]::GetActiveObject('SolidEdge.Application')
$doc = $null
try {
    $doc = $app.Documents.Open($path)
    $before = Get-Display $doc
    Test-Run $doc 2 0
    $doc.Save()
    $doc.Close($false)
    $doc = $null
    $doc = $app.Documents.Open($path)
    Test-Run $doc 0 2
    $after = Get-Display $doc
    if ($after.Count -ne $before.Count) { throw 'The number of display entries changed.' }
    $uc = 0
    $ref = 0
    foreach ($key in $before.Keys) {
        $expected = $before[$key].Clone()
        if ($key.StartsWith("Sheet1|2|1|$screw|")) { $expected = @($false,$true,'Phantom'); $uc++ }
        if ($key.StartsWith("Sheet1|3|2|$body|")) { $expected[0] = $false; $expected[1] = $true; $ref++ }
        if (-not $after.ContainsKey($key) -or ($after[$key] -join '|') -cne ($expected -join '|')) {
            throw "Unexpected saved settings on $key. Expected $expected. Read $($after[$key])."
        }
    }
    if ($uc -eq 0 -or $ref -eq 0) { throw 'Expected target occurrences were missing.' }
    Write-Output ("Verified {0} display entries after reopening, including {1} on the screw and {2} on the body." -f $after.Count,$uc,$ref)

    # Arrange the weaker marker first. Solid Edge can return distinct COM
    # wrappers for the same part. Only one of these callouts should cause a write.
    # Close(false) discards this extra fixture after testing the saved drawing.
    $sheet = $doc.Sheets.Item('Sheet1')
    $note = $sheet.Balloons | Where-Object BalloonText -eq '%UC' | Select-Object -First 1
    $endpoint = [object[]]@($null,0.0,0.0,0.0,$false)
    $binary.GetType('CalloutPartDisplay.IBalloonTerminator').GetMethod('GetTerminator').Invoke($note,$endpoint)
    $duplicate = $note.Duplicate(0.01,0.01)
    $duplicate.SetTerminator($endpoint[0],$endpoint[1],$endpoint[2],$endpoint[3],$endpoint[4])
    $note.BalloonText = '%REF'
    $principal = $sheet.DrawingViews | Where-Object Index -eq 2 | Select-Object -First 1
    $part = $principal.ModelMembers.Item(1).ModelMembers | Where-Object ComponentName -eq $screw | Select-Object -First 1
    $part.VisibleEdgeStyleName = 'Visible'
    $part.DisplayAsReference = $false
    $part.DeriveDisplayAsReferenceFromAsm = $true
    Test-Run $doc 1 2 3
    Write-Output $path
} finally {
    if ($doc) { $doc.Close($false) }
}
