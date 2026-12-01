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

# Load a portable copy so the reload test can edit its workbook without
# interfering with the user's settings or with another running macro.
$toolFolder = [IO.Directory]::CreateDirectory((Join-Path $trial 'tool')).FullName
$exe = 'Callout Part Display v1.2.exe'
Copy-Item -LiteralPath (Join-Path $project "Compiled Executables\$exe") -Destination $toolFolder
$settings = Join-Path $toolFolder 'settings.xlsx'
Copy-Item -LiteralPath (Join-Path $project 'settings.xlsx') -Destination $settings
$binary = [Reflection.Assembly]::LoadFrom((Join-Path $toolFolder $exe))
$run = $binary.GetType('CalloutPartDisplay.Engine').GetMethod('Run', [Reflection.BindingFlags]'Static,NonPublic')
function Test-Run($document, $changed, $already, $tagged = $baseTags) {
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
                        $snapshot[$key] = @($leaf.DeriveDisplayAsReferenceFromAsm, $leaf.DisplayAsReference, $leaf.VisibleEdgeStyleName,
                            $leaf.ShowHiddenEdges, $leaf.HiddenEdgeStyleName, $leaf.ShowEdgesHiddenByOtherParts, $leaf.DisplayPart)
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
    $tags = @($doc.Sheets.Item('Sheet1').Balloons | ForEach-Object BalloonText)
    $baseTags = @($tags | Where-Object { $_ -in '%REF','%UC','%HID','%NORM' }).Count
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
            $value[0] = $false; $value[1] = $true; $value[2] = 'Phantom'
            $value[3] = $false; $value[5] = $false
            $tag = '%UC'
            $uc++
        }
        if ($tags -contains '%HID' -and $key.StartsWith('Sheet1|2|1|collet 21930.par:1|')) {
            $value[0] = $true; $value[1] = $false; $value[2] = 'Visible'
            $value[3] = $true; $value[4] = 'Hidden'; $value[5] = $true
            $tag = '%HID'
        }
        if ($tags -contains '%NORM' -and $key.StartsWith('Sheet1|2|1|cup point 3-8_24x3-4.par:3|')) {
            $value[0] = $true; $value[1] = $false; $value[2] = 'Visible'
            $value[3] = $false; $value[5] = $false
            $tag = '%NORM'
        }
        for ($segment = 1; $segment -le 2; $segment++) {
            if ($key.StartsWith("Sheet1|3|$segment|$body|")) {
                $value[0] = $false
                $value[1] = $true
                $value[2] = 'VisibleReference'
                $value[3] = $false; $value[5] = $false
                $tag = '%REF'
                $refCounts[$segment-1]++
            }
        }
        $expectedDisplay[$key] = $value
        if ($tag -and ($before[$key] -join '|') -cne ($value -join '|')) { $changedTags[$tag] = $true }
    }
    if ($uc -eq 0 -or $refCounts -contains 0) { throw 'Expected the screw and the body in both section segments.' }
    Test-Run $doc $changedTags.Count ($baseTags - $changedTags.Count)
    $doc.Save()
    $doc.Close($false)
    $doc = $null
    $doc = $app.Documents.Open($path)
    Test-Run $doc 0 $baseTags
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
    Test-Run $doc 1 ($baseTags - 1) ($baseTags + 1)

    # Exercise UC from an actual section leader as well as the principal-view
    # screw leader. Give each segment a known starting style for this test.
    $section = $sheet.DrawingViews | Where-Object Index -eq 3 | Select-Object -First 1
    $sectionParts = @(
        foreach ($root in $section.ModelMembers) { $root.ModelMembers | Where-Object ComponentName -eq $body }
    )
    if ($sectionParts.Count -ne 2) { throw 'Expected the body in both section roots.' }
    foreach ($member in $sectionParts) { $member.VisibleEdgeStyleName = 'Visible' }
    $sectionNote.BalloonText = '%UC'
    Test-Run $doc 1 ($baseTags - 1) ($baseTags + 1)
    foreach ($member in $sectionParts) {
        foreach ($leaf in $member.ModelMembers) {
            if ($leaf.VisibleEdgeStyleName -cne 'Phantom' -or $leaf.DeriveDisplayAsReferenceFromAsm -or !$leaf.DisplayAsReference) {
                throw 'The section UC override was incomplete.'
            }
        }
    }
    Write-Output 'Verified %UC on the body in both cut segments.'

    foreach ($tag in '%HID','%NORM') {
        $sectionNote.BalloonText = $tag
        Test-Run $doc 1 ($baseTags - 1) ($baseTags + 1)
        $on = $tag -eq '%HID'
        foreach ($member in $sectionParts) {
            foreach ($leaf in $member.ModelMembers) {
                if (!$leaf.DeriveDisplayAsReferenceFromAsm -or $leaf.DisplayAsReference -or $leaf.VisibleEdgeStyleName -ne 'Visible' -or
                    $leaf.ShowHiddenEdges -ne $on -or $leaf.ShowEdgesHiddenByOtherParts -ne $on -or ($on -and $leaf.HiddenEdgeStyleName -ne 'Hidden')) {
                    throw "Unexpected $tag settings on $($leaf.ComponentName)."
                }
            }
        }
        Test-Run $doc 0 $baseTags ($baseTags + 1)
    }
    # Add an inline-string column beyond Z and edit an existing shared-string
    # style cell in the scratch workbook. The same loaded EXE must honor both.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::Open($settings,'Update')
    try {
        $entry = $zip.GetEntry('xl/worksheets/sheet1.xml')
        $stream = $entry.Open()
        $xml = New-Object Xml.XmlDocument
        try { $xml.Load($stream) } finally { $stream.Close() }
        $ns = $xml.DocumentElement.NamespaceURI
        foreach ($pair in @{ AA2='%TRIAL'; AA3='X'; AA5='X'; AA7='Center'; F7='Dotted' }.GetEnumerator()) {
            $rowNumber = $pair.Key -replace '^\D+', ''
            $row = $xml.SelectSingleNode("//*[local-name()='row' and @r='$rowNumber']")
            $cell = $row.SelectSingleNode("*[local-name()='c' and @r='$($pair.Key)']")
            if (!$cell) { $cell = $row.AppendChild($xml.CreateElement('c',$ns)) }
            $cell.RemoveAll()
            $cell.SetAttribute('r',$pair.Key)
            $cell.SetAttribute('t','inlineStr')
            $inline = $cell.AppendChild($xml.CreateElement('is',$ns))
            $inline.AppendChild($xml.CreateElement('t',$ns)).InnerText = $pair.Value
        }
        $xml.DocumentElement.dimension.SetAttribute('ref','A2:AA31')
        $stream = $entry.Open()
        try { $stream.SetLength(0); $xml.Save($stream) } finally { $stream.Close() }
    } finally { $zip.Dispose() }
    $sectionNote.BalloonText='%TRIAL'
    Test-Run $doc 2 ($baseTags - 2) ($baseTags + 1)
    foreach ($leaf in $part.ModelMembers) {
        if ($leaf.VisibleEdgeStyleName -ne 'Dotted') { throw 'The edited UC setting was not reloaded.' }
    }
    foreach ($member in $sectionParts) {
        foreach ($leaf in $member.ModelMembers) {
            if ($leaf.VisibleEdgeStyleName -ne 'Center' -or $leaf.DeriveDisplayAsReferenceFromAsm -or !$leaf.DisplayAsReference) {
                throw 'The new %TRIAL column did not apply to both cut segments.'
            }
        }
    }
    Test-Run $doc 0 $baseTags ($baseTags + 1)
    Write-Output 'Verified HID, NORM, a new AA2 tag and an edited existing style using the same executable.'
    Write-Output $path
} finally {
    if ($doc) { $doc.Close($false) }
    Copy-Item -LiteralPath (Join-Path $project 'settings.xlsx') -Destination $settings -Force
}
