$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & .\Build.cmd
    if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed.' }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /out:tests\LaunchProbe.exe tests\LaunchProbe.cs
    if ($LASTEXITCODE -ne 0) { throw 'Launch probe build failed.' }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /r:System.Core.dll /r:System.Xml.Linq.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /r:lib\Interop.SolidEdgeFramework.dll /out:tests\Tests.exe tests\Tests.cs tests\FolderTests.cs tests\RibbonTarget.cs tests\ComponentDisplayTests.cs tests\IconResourceTests.cs tests\StyleCycleTests.cs tests\ToleranceCycleTests.cs tests\SubfixCycleTests.cs tests\SharedStyleTests.cs DimensionStyleCycle\StyleSequence.cs DimensionStyleCycle\StyleSequenceFile.cs DimensionStyleCycle\CycleEngine.cs DimensionStyleCycle\StyleIndex.cs DimensionStyleCycle\MissingStyleImport.cs "..\..\Update Dimension Styles\StyleRepair.cs" "..\..\Update Dimension Styles\MasterDocument.cs" Catalog.cs ManualMacros.cs VideoTooltip.cs RibbonState.cs IconResources.cs MacroFolders.cs MacroFoldersForm.cs Addin.cs ComponentDisplay.cs LimitToleranceCycle.cs SubfixCycle.cs '..\..\Hammill Common\ComSupport.cs'
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    Copy-Item -LiteralPath 'lib\Interop.SolidEdgeFramework.dll' -Destination 'tests\Interop.SolidEdgeFramework.dll' -Force
    & .\tests\Tests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Launcher tests failed.' }
} finally { Pop-Location }
