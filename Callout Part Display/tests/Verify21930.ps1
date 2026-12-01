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

$binary = [Reflection.Assembly]::LoadFrom((Join-Path $project 'Compiled Executables\Callout Part Display v1.1.exe'))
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
    # Accept both the original and a saved v1.0 drawing. In the latter the
    # screw and segment 2 are already correct, but the REF still requires a write.
    $expectedDisplay = @{}
    $changedTags = @{}
    $refCounts = @(0,0)
    $uc = 0
    foreach ($key in $before.Keys) {
        $value = $before[$key].Clone()
        $tag = $null
        if ($key.StartsWith("Sheet1|2|1|$screw|")) {
            $value = @($false,$true,'Phantom')
            $tag = '%UC'
            $uc++
        }
        for ($segment = 1; $segment -le 2; $segment++) {
            if ($key.StartsWith("Sheet1|3|$segment|$body|")) {
                $value[0] = $false
                $value[1] = $true
                $tag = '%REF'
                $refCounts[$segment-1]++
            }
        }
        $expectedDisplay[$key] = $value
        if ($tag -and ($before[$key] -join '|') -cne ($value -join '|')) { $changedTags[$tag] = $true }
    }
    if ($uc -eq 0 -or $refCounts -contains 0) { throw 'Expected the screw and the body in both section segments.' }
    Test-Run $doc $changedTags.Count (2 - $changedTags.Count)
    $doc.Save()
    $doc.Close($false)
    $doc = $null
    $doc = $app.Documents.Open($path)
    Test-Run $doc 0 2
    $after = Get-Display $doc
    if ($after.Count -ne $before.Count) { throw 'The number of display entries changed.' }
    foreach ($key in $expectedDisplay.Keys) {
        $expected = $expectedDisplay[$key]
        if (-not $after.ContainsKey($key) -or ($after[$key] -join '|') -cne ($expected -join '|')) {
            throw "Unexpected saved settings on $key. Expected $expected. Read $($after[$key])."
        }
    }
    Write-Output ("Verified {0} display entries after reopening, including {1} on the screw and {2}/{3} on the body in cut segments 1/2." -f $after.Count,$uc,$refCounts[0],$refCounts[1])

    # Arrange the weaker marker first. Solid Edge can return distinct COM
    # wrappers for the same part. Only one of these callouts should cause a write.
    # Close(false) discards this extra fixture after testing the saved drawing.
    $sheet = $doc.Sheets.Item('Sheet1')
    $sectionNote = $sheet.Balloons | Where-Object BalloonText -eq '%REF' | Select-Object -First 1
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

    # Exercise UC from an actual section leader as well as the principal-view
    # screw leader. Give each segment a known starting style for this test.
    $section = $sheet.DrawingViews | Where-Object Index -eq 3 | Select-Object -First 1
    $sectionParts = @(
        foreach ($root in $section.ModelMembers) { $root.ModelMembers | Where-Object ComponentName -eq $body }
    )
    if ($sectionParts.Count -ne 2) { throw 'Expected the body in both section roots.' }
    foreach ($member in $sectionParts) { $member.VisibleEdgeStyleName = 'Visible' }
    $sectionNote.BalloonText = '%UC'
    Test-Run $doc 1 2 3
    foreach ($member in $sectionParts) {
        foreach ($leaf in $member.ModelMembers) {
            if ($leaf.VisibleEdgeStyleName -cne 'Phantom' -or $leaf.DeriveDisplayAsReferenceFromAsm -or !$leaf.DisplayAsReference) {
                throw 'The section UC override was incomplete.'
            }
        }
    }
    Write-Output 'Verified %UC on the body in both cut segments.'
    Write-Output $path
} finally {
    if ($doc) { $doc.Close($false) }
}
