# Exercise the same discovery, publish and install paths used by both Manager editions.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$project=Split-Path $PSScriptRoot
$manager=Join-Path (Split-Path $project) 'Macro-Addin-Manager\Compiled Executables'
$admin=[Reflection.Assembly]::LoadFrom((Join-Path $manager 'SE Macro Manager Admin v1.16.exe'))
$user=[Reflection.Assembly]::LoadFrom((Join-Path $manager 'SE Macro Manager v1.16.exe'))
[string]$builds=Join-Path $project 'Compiled Executables'
$release='BoltCircleHoles-v1.0'
$expected=@($release+'.exe'; "C'bore Chart.xls"; 'BoltCircleHoles.ico'; 'BoltCircleHoles.png'; 'README.md')
$archive=[IO.Compression.ZipFile]::OpenRead((Join-Path $builds ($release+'.zip')))
try{
    if(Compare-Object $expected @($archive.Entries | ForEach-Object FullName)){throw 'Unexpected release ZIP contents.'}
} finally {$archive.Dispose()}

$work=Join-Path $PSScriptRoot ('.verify-package-'+[Guid]::NewGuid().ToString('N'))
[string]$shared=Join-Path $work 'shared'
[string]$installed=Join-Path $work 'installed'
try{
    [void][IO.Directory]::CreateDirectory($shared)
    [void][IO.Directory]::CreateDirectory($installed)
    $buildCatalog=$admin.GetType('CoopManager.BuildCatalog',$true)
    $candidate=$buildCatalog.GetMethod('Scan').Invoke($null,@($builds))
    if($candidate.Count -ne 1 -or $candidate[0].Kind -ne 'ZIP' -or $candidate[0].Release.Version -ne '1.0'){
        throw 'Manager did not discover one v1.0 ZIP.'
    }
    $admin.GetType('CoopManager.Publisher').GetMethod('Publish').Invoke($null,@($candidate[0].PSObject.BaseObject,$builds,$shared,'Solid Edge Macros'))
    $catalog=$user.GetType('CoopManager.Catalog',$true)
    $available=$catalog.GetMethod('Scan').Invoke($null,@($shared,$true))
    if($available.Count -ne 1){throw 'Expected one published macro.'}
    $user.GetType('CoopManager.Installer').GetMethod('Install').Invoke($null,@($available[0].PSObject.BaseObject,$shared,$installed,$null))
    $state=$catalog.GetMethod('Compare').Invoke($null,@($shared,$installed))
    if($state.Count -ne 1 -or $state[0].Status -ne 'Up to date' -or $state[0].InstalledVersion -ne '1.0'){throw 'Installation did not verify.'}

    foreach($name in $expected){
        $original=if($name -eq 'README.md'){Join-Path $project $name}else{Join-Path $builds $name}
        $stableName=if($name -eq ($release+'.exe')){'BoltCircleHoles.exe'}else{$name}
        $hash=(Get-FileHash -LiteralPath $original).Hash
        foreach($relative in @("$release\$name","BoltCircleHoles\$stableName")){
            if((Get-FileHash -LiteralPath (Join-Path $installed $relative)).Hash -ne $hash){throw "Incorrect installed file: $relative"}
        }
    }
    # The command-line preview initializes the same selectors as an interactive launch.
    # Run it from the stable copy to check its embedded layout and side-by-side workbook.
    $preview=Join-Path $work 'installed-preview.png'
    $stable=Join-Path $installed 'BoltCircleHoles\BoltCircleHoles.exe'
    $process=Start-Process -FilePath $stable -ArgumentList @('--preview',('"'+$preview+'"')) -WindowStyle Hidden -Wait -PassThru
    if($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $preview -PathType Leaf)){throw 'Installed macro failed to open its preview.'}
    'PASS: Manager installed and verified both the stable ribbon target and the versioned macro with all supporting files.'
} finally {
    if(Test-Path -LiteralPath $work){
        $directory=Get-Item -LiteralPath $work
        if($directory.Parent.FullName -ne [IO.Path]::GetFullPath($PSScriptRoot) -or $directory.Name -notmatch '^\.verify-package-[0-9a-f]{32}$' -or
           ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected test cleanup directory.'}
        Remove-Item -LiteralPath $directory.FullName -Recurse -Force
    }
}
