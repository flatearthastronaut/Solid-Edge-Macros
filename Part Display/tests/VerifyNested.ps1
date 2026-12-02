# Exercise the released macro on native drawing edges inside a nested assembly.
# Supply an existing part with straight projected edges and a blank draft template.
param([Parameter(Mandatory=$true)][string]$PartFile, [Parameter(Mandatory=$true)][string]$DraftFile)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$trial = [IO.Directory]::CreateDirectory((Join-Path $project ('.work\Nested-' + [guid]::NewGuid().ToString('N').Substring(0,8)))).FullName
$draftPath = Join-Path $trial 'Review.dft'
Copy-Item -LiteralPath $DraftFile -Destination $draftPath
foreach ($name in 'Target','Sibling','Outside') { Copy-Item -LiteralPath $PartFile -Destination (Join-Path $trial "$name.par") }
$binary = [Reflection.Assembly]::LoadFrom((Join-Path $project 'Compiled Executables\Part Display v1.11.exe'))
$filter = [Activator]::CreateInstance($binary.GetType('Hammill.Automation.OleMessageFilter'))
$engine = $binary.GetType('PartDisplay.Engine').GetMethod('Run',[Reflection.BindingFlags]'Static,NonPublic')
Add-Type -Path (Join-Path $PSScriptRoot 'Drive21930Menu.cs') -ReferencedAssemblies System.Windows.Forms,System.Drawing,Accessibility
$pick = [Drive21930Menu]::Callback($engine.GetParameters()[1].ParameterType)
[Drive21930Menu]::Preview = Join-Path $trial 'Subassembly menu.png'
$app = [Runtime.InteropServices.Marshal]::GetActiveObject('SolidEdge.Application')

function Run-Menu($mode,[int]$changed) {
    [Drive21930Menu]::Mode = $mode
    $result = $engine.Invoke($null,[object[]]@($doc,$pick))
    Write-Output $result.ToString()
    if ($result.GetType().GetField('Issues','Instance,NonPublic').GetValue($result).Count -or
        $result.GetType().GetField('Changed','Instance,NonPublic').GetValue($result) -ne $changed) { throw "Unexpected $mode results." }
}
function Read-Leaves($member,[string]$prefix,$snapshot) {
    $children=$member.ModelMembers
    if (!$children -or $children.Count -eq 0) {
        $snapshot[$prefix] = @($member.DeriveDisplayAsReferenceFromAsm,$member.DisplayAsReference,$member.VisibleEdgeStyleName) -join '|'
        return
    }
    foreach ($child in $children) { Read-Leaves $child ($prefix+'|'+$child.ComponentName+'#'+$child.RoadMap) $snapshot }
}
function Snapshot {
    $values=@{}
    foreach ($v in $doc.ActiveSheet.DrawingViews) {
        foreach ($root in $v.ModelMembers) { Read-Leaves $root ([string]$v.Index) $values }
    }
    return $values
}
function Verify-State($baseline,$actual,[bool]$whole) {
    if ($baseline.Count -ne $actual.Count) { throw 'Native member tree changed.' }
    $hits = 0
    foreach ($k in $baseline.Keys) {
        $wanted=$baseline[$k]
        if (($whole -and $k -match '\|Inner\.asm:1#') -or (!$whole -and $k.StartsWith("$sourceIndex|") -and $k -match '\|Target\.par:1#')) {
            $wanted='False|True|VisibleReference'
            $hits++
        }
        if ($actual[$k] -cne $wanted) { throw "Unexpected display on $k. Expected $wanted, read $($actual[$k])." }
    }
    if (!$hits) { throw 'No nested part geometry was verified.' }
}

$doc=$null; $assembly=$null
try {
    $inner=Join-Path $trial 'Inner.asm'; $outer=Join-Path $trial 'Outer.asm'
    $assembly=$app.Documents.Add('SolidEdge.AssemblyDocument')
    $null=$assembly.Occurrences.AddByFilename((Join-Path $trial 'Target.par'))
    $null=$assembly.Occurrences.AddWithTransform((Join-Path $trial 'Sibling.par'),0.20,0,0,0,0,0)
    $assembly.SaveAs($inner); $assembly.Close($false); $assembly=$null
    $assembly=$app.Documents.Add('SolidEdge.AssemblyDocument')
    $null=$assembly.Occurrences.AddByFilename($inner)
    $null=$assembly.Occurrences.AddWithTransform((Join-Path $trial 'Outside.par'),0.40,0,0,0,0,0)
    $assembly.SaveAs($outer); $assembly.Close($false); $assembly=$null
    $doc=$app.Documents.Open($draftPath); $app.DoIdle()
    $sheet=$doc.ActiveSheet
    $link=$doc.ModelLinks.Add($outer)
    $first=$sheet.DrawingViews.AddAssemblyView($link,4,0.25,0.10,0.12,0)
    $second=$sheet.DrawingViews.AddAssemblyView($link,4,0.25,0.22,0.12,0)
    $first.Update(); $second.Update(); $app.DoIdle()
    Run-Menu 'Untagged' 0
    $sourceIndex=$first.Index
    $sub=$first.ModelMembers.Item(1).ModelMembers | Where-Object ComponentName -eq 'Inner.asm:1' | Select-Object -First 1
    $part=$sub.ModelMembers | Where-Object ComponentName -eq 'Target.par:1' | Select-Object -First 1
    $edge=$part.DVLines2d.Item(1)
    $x=0.0; $y=0.0; $edge.GetStartPoint([ref]$x,[ref]$y)
    $reference=$first.GetReferenceToGraphicMember2($edge)
    $note=$sheet.Balloons.Add(.04,.20,0); $note.Callout=1; $note.Leader=$true
    $note.SetTerminator($reference,$x,$y,0,$false); $note.BalloonText='%REF'
    $baseline=Snapshot
    Run-Menu 'NestedPart' 1
    Verify-State $baseline (Snapshot) $false
    Run-Menu 'NestedAssembly' 2
    $doc.Save(); $doc.Close($false); $doc=$null
    $doc=$app.Documents.Open($draftPath); $app.DoIdle()
    Verify-State $baseline (Snapshot) $true
    Run-Menu 'NestedAssembly' 0
    Write-Output "Verified part and subassembly scopes in two native views after reopening. $trial"
} finally {
    if ($doc) { $doc.Close($false) }
    if ($assembly) { $assembly.Close($false) }
    $filter.Dispose()
}
