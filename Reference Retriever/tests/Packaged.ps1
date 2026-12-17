param([string]$LiveRequest, [string]$ExpectedSheet, [string]$ExpectedDraft, [switch]$WindowLifecycle, [string]$LiveModel)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $project 'Compiled Executables\Reference Retriever v2.1.exe'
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
function Test-CodexSearch {
    # Exercise the actual packaged handoff without launching a chat or sending
    # any design data. Decode the URL as a protocol handler would.
    Add-Type -AssemblyName System.Web
    $type = $assembly.GetType('Hammill.ReferenceRetriever.CodexSearch', $true)
    $instance = [Reflection.BindingFlags]'NonPublic,Instance'
    $ctor = $type.GetConstructors($instance)[0]
    $folder = Join-Path $work 'Search & return #1'
    $query = 'wedge grip body with air sensing, closest to a 16" O.D.'
    $query += " & #5 + 25% / $([char]0x2300) with unequal fingers, without coolant"
    $job = $ctor.Invoke([object[]]@([string]$folder, [string]$query))
    $result = $type.GetField('ResultPath', $instance).GetValue($job)
    $link = [uri]$type.GetField('Link', $instance).GetValue($job)
    $fields = [Web.HttpUtility]::ParseQueryString($link.Query)
    Check ($link.Scheme -eq 'codex' -and $link.Host -eq 'threads' -and $link.AbsolutePath -eq '/new') 'Wrong desktop action.'
    Check ($fields.Count -eq 2 -and $fields['path'] -eq $folder) 'Incorrect search workspace or query parameter injection.'
    foreach ($fragment in @('$coop-design-search', 'newest original Jobs assembly release', 'check chuck BOMs',
        'DMD means diamond', 'Stop at the requested count', 'Immediately save', 'requestedCount', 'previews and folder picker', 'Skip the PDF report',
        'rank feature shape ahead of size unless I request a size', 'primary first', 'supplemental feature in reason',
        $query, [IO.Path]::GetFileName($result))) {
        Check ($fields['prompt'].Contains($fragment)) ('Prompt lost ' + $fragment)
    }
    # Run from a clean workspace. The installed app has to supply the
    # same assembly and drawing rules as a direct project conversation.
    Check ($fields['prompt'] -match 'ComponentSearch-v[\d.]+\.md') 'Missing component search guide.'
    $guideName = $Matches[0]
    $guidePath = Join-Path $folder $guideName
    $guide = [IO.File]::ReadAllText($guidePath)
    Check ($guide -ceq [IO.File]::ReadAllText((Join-Path $project 'ComponentSearch.md'))) 'Packaged guide is out of date.'
    foreach ($rule in @('feature shape ahead of size unless the user requests a specific size',
            'dimension layout, tolerances, GD&T, surface finishes, notes and callouts',
            'Supplemental - angular notch only', 'For closest size, rank by verified distance',
            '{"requestedCount":null,"results":[]}', 'componentDrawing', 'five-digit assembly number', 'one-based')) {
        Check ($guide.Contains($rule)) ('Missing detailing rule in the embedded search guide: ' + $rule)
    }
    $cases = @(
        @('I.D. collet chuck gripping 4.00"', 'collet chuck', 'actual collet contact'),
        @('Adapter for an A2-8 spindle', 'chuck', 'spindle nose callout for A2-8'),
        @('Cap with an 8.00" OD', 'chuck', 'BOM for CAP first'),
        @('Master jaw for an I.D. wedge grip chuck', 'wedge grip', 'MASTER JAW BOM item')
    )
    foreach ($case in $cases) {
        $sample = $ctor.Invoke([object[]]@([string]$folder, [string]$case[0]))
        $uri = [uri]$type.GetField('Link', $instance).GetValue($sample)
        $prompt = [Web.HttpUtility]::ParseQueryString($uri.Query)['prompt']
        Check ($prompt.Contains($case[0]) -and $prompt.Contains($guideName) -and
               $prompt.Contains('Shortlist the assembly family in Jobs')) ('Incorrect handoff for ' + $case[0])
        $rule = @($guide.Split([char]10) | Where-Object { $_.Contains($case[2]) })
        Check ($rule.Count -eq 1 -and $rule[0].Contains('--type "' + $case[1] + '"')) ('Incorrect assembly family for ' + $case[0])
    }
    Check (@(Get-ChildItem -LiteralPath $folder -Filter 'ComponentSearch-*.md').Count -eq 1) 'Identical guides should be reused.'
    $long = $query * 60
    $next = $ctor.Invoke([object[]]@([string]$folder, [string]$long))
    $nextResult = $type.GetField('ResultPath', $instance).GetValue($next)
    $nextUri = [uri]$type.GetField('Link', $instance).GetValue($next)
    $nextPrompt = [Web.HttpUtility]::ParseQueryString($nextUri.Query)['prompt']
    Check ($nextPrompt.Contains('newest original Jobs assembly release') -and $nextPrompt.Contains($guideName)) 'Long request lost the ranking or assembly guide.'
    Check ($nextPrompt.Contains('rank feature shape ahead of size unless I request a size')) 'Long request lost the detailing priority.'
    Check ($nextResult -ne $result -and $nextUri.AbsoluteUri.Length -lt 1900) 'Search must use a fresh, bounded link.'
    Check ($nextPrompt -match 'request-[a-f0-9]{32}\.txt') 'Missing long request file.'
    Check ([IO.File]::ReadAllText((Join-Path $folder $Matches[0])) -ceq $long) 'Long request was truncated.'
    [IO.File]::WriteAllText($guidePath, 'Local notes')
    $another = $ctor.Invoke([object[]]@([string]$folder, 'another request'))
    $otherLink = [uri]$type.GetField('Link', $instance).GetValue($another)
    $otherPrompt = [Web.HttpUtility]::ParseQueryString($otherLink.Query)['prompt']
    Check ($otherPrompt -match 'ComponentSearch-[a-f0-9]{32}\.md') 'An edited workspace guide was reused.'
    Check ([IO.File]::ReadAllText((Join-Path $folder $Matches[0])) -ceq $guide -and
           [IO.File]::ReadAllText($guidePath) -ceq 'Local notes') 'A workspace edit was overwritten or substituted for packaged rules.'
    Write-Output 'PASS packaged collet, adapter, cap and master jaw requests, guide reuse and workspace edits'

    $read = $type.GetMethod('Read', $static)
    foreach ($bad in @('{"results":[', '{}', '{"results":[{"drawing":"oops"}]}',
        '{"results":[{"drawing":"12345","detail":"7.exe"}]}', '{"results":[{"drawing":"12345","assembly":"run.cmd"}]}')) {
        [IO.File]::WriteAllText($result, $bad)
        $rejected = $false
        try { [void]$read.Invoke($null, [object[]]@($result)) } catch { $rejected = $true }
        Check $rejected 'Invalid Codex response was accepted.'
    }
    [IO.File]::WriteAllText($result, '{"results":[{"drawing":"12346","component":"COLLET","componentDrawing":"12345","detail":"07","assembly":"C:\\unknown\\12346-00.pdf","page":2,"reason":"Close size"},{"drawing":"12347"}]}')
    $legacy = $read.Invoke($null, [object[]]@($result))
    Check (!$legacy.Ready) 'Legacy results must remain available for review.'
    $hits = $legacy.designs
    Check ($hits.Length -eq 2 -and $hits[0].number -eq '12346' -and $hits[1].number -eq '12347') 'Lost the Codex ranking.'
    Check ($hits[0].preferred -eq '12346-00.pdf' -and $hits[0].preferredPage -eq 2 -and $hits[0].evidence -eq 'Close size') 'The sheet hint was lost or a full path was trusted.'
    Check ($hits[0].component -eq 'COLLET' -and $hits[0].componentDrawing -eq '12345' -and $hits[0].requestedDetail -ceq '07') 'Lost the BOM reference.'
    [IO.File]::WriteAllText($nextResult, '{"results":[]}')
    Check ($read.Invoke($null, [object[]]@($nextResult)).designs.Length -eq 0) 'Previous results leaked into a new search.'
    $three = '{"requestedCount":3,"results":[{"drawing":"21883"},{"drawing":"21820"},{"drawing":"21613"}]}'
    [IO.File]::WriteAllText($nextResult, $three)
    Check ($read.Invoke($null, [object[]]@($nextResult)).Ready) 'A complete three-design return did not start preparation.'
    # The primary can be older than the drawing selected for just one feature.
    [IO.File]::WriteAllText($nextResult, '{"requestedCount":2,"results":[{"drawing":"12345","reason":"Primary - overall pin layout, 2023"},{"drawing":"12346","reason":"Supplemental - angular notch only, 2024"}]}')
    $pair = $read.Invoke($null, [object[]]@($nextResult))
    Check ($pair.Ready -and $pair.designs[0].number -eq '12345' -and $pair.designs[0].evidence -like 'Primary -*' -and
        $pair.designs[1].evidence -like 'Supplemental - angular notch only*') 'Lost the primary order or supplemental scope.'
    foreach ($incomplete in @($three.Replace(':3,', ':4,'), $three.Replace(':3,', ':2,'),
            $three.Replace('21820','21883'), $three.Replace(':3,', ':null,'), '{"requestedCount":0,"results":[]}')) {
        [IO.File]::WriteAllText($nextResult, $incomplete)
        Check (!$read.Invoke($null, [object[]]@($nextResult)).Ready) 'An incomplete or duplicate reply triggered the destination picker.'
    }
    $one = '{"requestedCount":null,"results":[{"drawing":"12345","component":"DMD PIN","componentDrawing":"12345","detail":"07","assembly":"12345-00.pdf","page":1,"reason":"Primary - pin layout"}]}'
    [IO.File]::WriteAllText($nextResult, $one)
    $modelHits = $read.Invoke($null, [object[]]@($nextResult))
    Check ($modelHits.ReadyForModel -and !$modelHits.Ready) 'Only an active model comparison should preview an uncounted set.'
    Check (!$legacy.ReadyForModel) 'An incomplete reply should stay manual.'
    [IO.File]::WriteAllText($nextResult, $one.Replace(':null,', ':3,'))
    Check (!$read.Invoke($null, [object[]]@($nextResult)).ReadyForModel) 'A model request with a count must honor it.'
    Write-Output 'PASS packaged Codex prompt, escaping, long request, result isolation, validation and ranking'
}
function Test-ModelSearch {
    $instance = [Reflection.BindingFlags]'NonPublic,Instance'
    $type = $assembly.GetType('Hammill.ReferenceRetriever.CodexSearch', $true)
    $withModel = $type.GetMethod('WithModel', $static)
    $folder = Join-Path $work 'Model search'
    $file = Join-Path $work "drive pin, A 21998 & #5 + 25% $([char]0x2300).PAR"
    [IO.File]::WriteAllText($file, 'test part')
    $query = 'Search for a diamond pin with a notch. Keep the primary and any useful details.'
    $path = if ($LiveModel) { $LiveModel } else { $file }
    $request = $withModel.Invoke($null, [object[]]@($query, [string]$path))
    foreach ($value in @($request, ($request + (' more detail' * 300)))) {
        $job = $type.GetConstructors($instance)[0].Invoke([object[]]@([string]$folder, [string]$value))
        $link = [uri]$type.GetField('Link',$instance).GetValue($job)
        $fields = [Web.HttpUtility]::ParseQueryString($link.Query)
        $prompt = $fields['prompt']
        Check ($fields.Count -eq 2 -and $prompt.Contains('$coop-design-search')) 'Broken model link.'
        if ($prompt -match 'request-[a-f0-9]{32}\.txt') { $prompt = [IO.File]::ReadAllText((Join-Path $folder $Matches[0])) }
        Check ($prompt.Contains($value) -and $prompt.Contains($path) -and $prompt.Contains($query) -and
            $prompt.Contains('saved geometry read-only')) 'Model path or instructions changed in transit.'
    }
    Check (@(Get-ChildItem -LiteralPath $folder -Filter '*.par').Count -eq 0) 'A model was staged in the search folder.'
    foreach ($bad in @('missing.par', 'not-a-part.dft')) {
        $failed = $false
        try { [void]$withModel.Invoke($null, [object[]]@($query, [string](Join-Path $work $bad))) }
        catch { $failed = $true }
        Check $failed 'An unavailable or invalid model was passed to Codex.'
    }
    Write-Output 'PASS model path, description, short and long Codex requests, no staged model, unavailable file'

    if (!$WindowLifecycle) { return }
    Add-Type -AssemblyName System.Windows.Forms
    [Windows.Forms.Application]::EnableVisualStyles()
    $formType = $assembly.GetType('Hammill.ReferenceRetriever.RetrieverForm', $true)
    $form = [Activator]::CreateInstance($formType, $true)
    function Get-SearchControl($key) { $formType.GetField($key, $instance).GetValue($form) }
    function Get-ModelPath { $box.GetType().GetProperty('FilePath',$instance).GetValue($box,$null) }
    function Invoke-TestDrop([string[]]$paths) {
        # Exercise the real WinForms drag handlers without dragging a user's
        # Explorer selection, opening a chat, or submitting the search.
        $data = New-Object Windows.Forms.DataObject
        $data.SetData([Windows.Forms.DataFormats]::FileDrop, $paths)
        $eventData = [Windows.Forms.DragEventArgs]::new($data,1,0,0,'Copy, Move','None')
        foreach ($action in 'OnDragEnter','OnDragDrop') {
            [void]$box.GetType().GetMethod($action,$instance).Invoke($box, (,$eventData))
        }
        return $eventData.Effect
    }
    try {
        $form.Opacity = 0
        $form.Show()
        $box = Get-SearchControl 'model'
        $inputBox = Get-SearchControl 'query'
        # Check the search page only. Manual BOM review still needs its two
        # editable fields and draft previews still have selection checkboxes.
        function Get-SearchInputs($parent) {
            foreach ($control in $parent.Controls) {
                if ($control -is [Windows.Forms.CheckBox] -or
                    ($control -is [Windows.Forms.TextBox] -and !$control.ReadOnly)) { $control }
                if ($control.HasChildren) { Get-SearchInputs $control }
            }
        }
        $inputs = @(Get-SearchInputs (Get-SearchControl 'searchPage'))
        Check ($inputs.Count -eq 1 -and $inputs[0] -eq $inputBox -and
            $inputBox.Width -ge 0.95 * $box.Width) 'Expected one full-width query field and no search checkboxes.'
        Write-Output 'PASS single full-width text search with optional model'
        $inputBox.Text = $query
        $local = Get-SearchControl 'local'
        Check ($box.AllowDrop -and $local.Enabled) 'The default search should allow drops and local search.'
        $effect = Invoke-TestDrop @($path)
        Check ($effect -eq 'Copy' -and (Get-ModelPath) -ceq $path -and !$local.Enabled) "Single model drop failed. Effect $effect, model $(Get-ModelPath), local $($local.Enabled)"
        $formType.GetMethod('WaitForResults',$instance).Invoke($form,(,$job))
        foreach ($paths in @(@($file, $path), @('wrong.dft'))) {
            Check ((Invoke-TestDrop $paths) -eq 'None' -and (Get-ModelPath) -ceq $path) 'Invalid drop replaced the selected model.'
        }
        Check ((Get-SearchControl 'poll').Enabled) 'Invalid drop cancelled an active search.'
        $other = Join-Path $work 'replacement.par'
        [IO.File]::WriteAllText($other, 'replacement')
        Check ((Invoke-TestDrop @($other)) -eq 'Copy' -and (Get-ModelPath) -ceq $other -and
            !(Get-SearchControl 'poll').Enabled) 'Replacing a part did not detach the old reply.'
        $box.GetType().GetField('remove',$instance).GetValue($box).PerformClick()
        Check (!(Get-ModelPath) -and $local.Enabled -and $inputBox.Text -ceq $query) 'Removing the model lost the query or local search.'
        Write-Output 'PASS packaged model drop, invalid selection, replacement, stale reply isolation and removal'
    } finally { $form.Dispose() }
}
function Test-DraftBatch {
    # Use local stand-ins so this exercises the shipped copy code without
    # writing any CAD job directory or relying on a network mapping.
    $type = $assembly.GetType('Hammill.ReferenceRetriever.DraftBatch', $true)
    $instance = [Reflection.BindingFlags]'NonPublic,Instance'
    $add = $type.GetMethod('AddSources', $instance)
    $publish = $type.GetMethod('CopyTo', $instance)
    $folder = [IO.Directory]::CreateDirectory((Join-Path $work 'One destination')).FullName
    $parts = [string[]]@('21883-11_DMD PIN.dft','21613-007_DIAMOND PIN.dft','21613-305_LOCATING PIN, DMD.dft')
    $paths = [string[]]::new(3)
    for ($i = 0; $i -lt 3; $i++) {
        $root = [IO.Directory]::CreateDirectory((Join-Path $work "Job $i")).FullName
        $paths[$i] = Join-Path $root $parts[$i]
        [IO.File]::WriteAllText($paths[$i], "Draft contents $i")
    }
    $batch = [Activator]::CreateInstance($type, $true)
    $inputs = [string[]]($paths + $paths[0].ToUpperInvariant())
    $add.Invoke($batch, (,$inputs))
    $copied = $publish.Invoke($batch, [object[]]@($folder, [Threading.CancellationToken]::None))
    Check ($copied -eq 3 -and $type.GetField('Notes',$instance).GetValue($batch).Count -eq 1) 'A reused drawing should be included once.'
    foreach ($path in $paths) {
        $output = Join-Path $folder ([IO.Path]::GetFileName($path))
        Check ((Get-FileHash -LiteralPath $path).Hash -eq (Get-FileHash -LiteralPath $output).Hash) 'Batch changed a drawing.'
    }
    $partial = [IO.Directory]::CreateDirectory((Join-Path $work 'Existing files')).FullName
    $protected = Join-Path $partial $parts[0]
    [IO.File]::WriteAllText($protected, 'Keep this file')
    $other = Join-Path $work $parts[1]
    [IO.File]::WriteAllText($other, 'Another job')
    $batch = [Activator]::CreateInstance($type, $true)
    $add.Invoke($batch, (,[string[]]($paths + $other)))
    $copied = $publish.Invoke($batch, [object[]]@($partial, [Threading.CancellationToken]::None))
    Check ($copied -eq 1 -and [IO.File]::ReadAllText($protected) -eq 'Keep this file') 'Existing draft overwritten or remaining task skipped.'
    Check (![IO.File]::Exists((Join-Path $partial $parts[1]))) 'Conflicting source names should both be skipped.'
    Check ([IO.File]::Exists((Join-Path $partial $parts[2]))) 'The unambiguous third draft was lost.'
    Check ($type.GetField('Notes',$instance).GetValue($batch).Count -eq 2) 'Missing conflict report.'
    $cancel = New-Object Threading.CancellationTokenSource
    try {
        $cancel.Cancel()
        $stopped = $false
        try { [void]$publish.Invoke($batch, [object[]]@($partial, $cancel.Token)) }
        catch { $stopped = $_.Exception.GetBaseException() -is [OperationCanceledException] }
        Check $stopped 'The batch ignored cancellation.'
    } finally { $cancel.Dispose() }
    # Apply the same final checkboxes as the preview dialog, after deduplication.
    $preview = [Activator]::CreateInstance($type, $true)
    $add.Invoke($preview, (,$inputs))
    $keep = $type.GetMethod('KeepChecked',$instance)
    foreach ($invalid in @(@($true,$false),@($false,$false,$false))) {
        $refused = $false
        try { $keep.Invoke($preview,(,[bool[]]$invalid)) }
        catch { $refused = $_.Exception.GetBaseException() -is [InvalidOperationException] }
        Check $refused 'Invalid or empty preview selection was accepted.'
    }
    $keep.Invoke($preview,(,[bool[]]@($true,$false,$true)))
    $subset = [IO.Directory]::CreateDirectory((Join-Path $work 'Checked drafts')).FullName
    $copied = $publish.Invoke($preview, [object[]]@($subset, [Threading.CancellationToken]::None))
    Check ($copied -eq 2 -and !(Test-Path -LiteralPath (Join-Path $subset $parts[1]))) 'Unchecked draft was copied.'
    foreach ($i in 0,2) {
        Check ([IO.File]::ReadAllText((Join-Path $subset $parts[$i])) -eq "Draft contents $i") 'Incorrect checked file contents.'
    }
    Write-Output 'PASS packaged three-draft copy, preview subset, reuse, conflicting filenames, protected destination and cancellation'
}
function Test-PreviewWindow {
    # Exercise WinForms controls in the test process, without opening a
    # destination dialog or affecting any running Solid Edge session.
    Add-Type -AssemblyName System.Windows.Forms
    [Windows.Forms.Application]::EnableVisualStyles()
    $instance = [Reflection.BindingFlags]'NonPublic,Instance'
    $type = $assembly.GetType('Hammill.ReferenceRetriever.DraftReview', $true)
    $bt = $assembly.GetType('Hammill.ReferenceRetriever.DraftBatch', $true)
    $batch = [Activator]::CreateInstance($bt, $true)
    $sample = Join-Path (Split-Path $project -Parent) 'DraftingStandards\detailing example 1.dft'
    $testPaths = [string[]]@($sample,(Join-Path $work 'invalid.dft'),(Join-Path $work 'missing.dft'),(Join-Path $work 'fourth.dft'))
    [IO.File]::WriteAllText($testPaths[1],'No saved sheet')
    $bt.GetMethod('AddSources',$instance).Invoke($batch,(,$testPaths))
    $form = $type.GetConstructors($instance)[0].Invoke((,$batch))
    function Get-FieldValue($key) { $type.GetField($key,$instance).GetValue($form) }
    function Wait-PreviewPage($button) {
        $limit = [DateTime]::UtcNow.AddSeconds(12)
        do {
            [Windows.Forms.Application]::DoEvents()
            Start-Sleep -Milliseconds 30
        } while (!(Get-FieldValue $button).Enabled -and [DateTime]::UtcNow -lt $limit)
        Check ((Get-FieldValue $button).Enabled) 'Preview page did not finish.'
    }
    try {
        $form.Opacity = 0
        $form.Show()
        Wait-PreviewPage 'next'
        $cards = (Get-FieldValue 'cards').Controls
        $sheets = @($cards | ForEach-Object { $_.Controls } | Where-Object { $_.GetType().Name -eq 'Sheet' })
        $image = $sheets[0].GetType().GetField('Picture',$instance).GetValue($sheets[0])
        Check ($image.Width -gt 1000 -and $image.Height -gt 500) 'Could not render the sample .dft.'
        Check ($sheets.Count -eq 3 -and $sheets[1].Text -like 'Preview unavailable*' -and
            $sheets[2].Text -like 'Preview unavailable*') 'Unreadable or missing drafts affected another preview.'
        Check ((Get-FieldValue 'copy').Text -like 'Copy 4 drafts*') 'All drafts should start checked.'
        (Get-FieldValue 'clear').PerformClick()
        Check (!(Get-FieldValue 'copy').Enabled) 'Zero checked files should disable copying.'
        (Get-FieldValue 'all').PerformClick()
        $cards[1].Tag.Checked = $false
        Check ((Get-FieldValue 'copy').Text -like 'Copy 3 drafts*') 'Failed to uncheck a draft.'
        (Get-FieldValue 'next').PerformClick()
        Wait-PreviewPage 'previous'
        Check ($cards.Count -eq 1 -and $cards[0].Tag.Checked) 'The last page lost its selection.'
        (Get-FieldValue 'previous').PerformClick()
        Wait-PreviewPage 'next'
        Check (!$cards[1].Tag.Checked -and $cards[0].Tag.Checked -and $cards[2].Tag.Checked) 'Paging reset checkboxes.'
        $form.Close()
        Check ($bt.GetField('Sources',$instance).GetValue($batch).Count -eq 4) 'Closing a preview committed a selection.'
        Write-Output 'PASS packaged sheet, unavailable previews, selection counts, paging and cancel'
    } finally { $form.Dispose() }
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
    # The main form loads the dog icon from the packaged executable's location.
    $assembly = [Reflection.Assembly]::LoadFrom($exe)
    $lookup = $assembly.GetType('Hammill.ReferenceRetriever.Lookup', $true)
    $static = [Reflection.BindingFlags]'Static,NonPublic'
    Test-CodexSearch
    Test-ModelSearch
    Test-DraftBatch
    $clamp = Join-Path $work '21544-15_clamp1.dft'
    [IO.File]::WriteAllBytes($clamp, [byte[]](1))
    [IO.File]::WriteAllBytes((Join-Path $work '21544-15_clamp10.dft'), [byte[]](2))
    foreach ($spelling in @('CLAMP 1', 'Clamp_1', 'clamp1')) {
        $parts = Invoke-Lookup @{op='locate'; number='21544'; detail='15'; description=$spelling; folders=@($work)}
        Check ($parts.files.Count -eq 2 -and $parts.files[0].path -eq $clamp -and $parts.files[0].named -and !$parts.files[1].named) ('Numbered component mismatch for ' + $spelling)
    }
    Write-Output 'PASS packaged numbered component matching and ranking'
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
        Test-PreviewWindow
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
