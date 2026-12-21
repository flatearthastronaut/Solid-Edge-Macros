$ErrorActionPreference = 'Stop'
$title = 'Fixture Circuit Inspector'
$release = "$title v0.1"
$packages = Join-Path $PSScriptRoot '..\Compiled Executables'
$verify = Join-Path $PSScriptRoot '..\..\Hammill Common\tests\VerifyWindowShutdown.ps1'

# Use a unique local install. The shared test refuses to start if the user's
# instance guard exists, and only drives windows belonging to its own processes.
$testRoot = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'bin')).FullName
$install = Join-Path $testRoot ('Lifecycle-' + [guid]::NewGuid().ToString('N'))
$versioned = Join-Path $install "$release.exe"
$stable = Join-Path $install "$title.exe"
New-Item -ItemType Directory -Path $install | Out-Null
try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $packages "$release.zip"))
    try {
        $entry = $zip.GetEntry("$release.exe")
        if (!$entry) { throw "The package is missing $release.exe." }
        foreach ($extension in @('ico', 'png')) {
            $asset = "$title.$extension"
            $payload = $zip.GetEntry($asset)
            if (!$payload) { throw "The package is missing $asset." }
            $stream = $payload.Open()
            try { $hash = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            if ($hash -ne (Get-FileHash -LiteralPath (Join-Path $packages $asset)).Hash) {
                throw "Packaged $asset differs from the compiled copy."
            }
        }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $versioned)
    } finally { $zip.Dispose() }
    $built = Get-FileHash -LiteralPath (Join-Path $packages "$release.exe")
    if ((Get-FileHash -LiteralPath $versioned).Hash -ne $built.Hash) {
        throw 'The packaged executable differs from the compiled executable.'
    }
    Copy-Item -LiteralPath $versioned -Destination $stable

    # Exercise both launch names, including a duplicate, minimized-window
    # restoration, normal close, replacement, and relaunch after replacement.
    & $verify -StableExe $stable -VersionedExe $versioned -Title $title -MutexName 'Local\Hammill.FixtureCircuitInspector'
} finally {
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($install)) -ne $testRoot) {
        throw 'Unexpected test installation path.'
    }
    Remove-Item -LiteralPath $install -Recurse -Force
}
