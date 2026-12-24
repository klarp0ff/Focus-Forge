# Run from the repository root. No installer and no network dependencies.
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.8 for Windows x64.' }
Push-Location $PSScriptRoot
try {
    $sources = @('src\Core.cs','src\Install.cs','src\ModWriter.cs','src\Skin.cs','src\Billing.cs','src\Controls.cs','src\Board.cs','src\App.cs','src\Layout.cs','src\Separate.cs','src\Extras.cs','src\Branches.cs','src\Batch.cs','src\FlexibleLayout.cs','src\IconPicker.cs','src\Leader.cs','src\Options.cs','src\Writer.cs','src\Ollama.cs','src\ColumnOrder.cs','src\CountrySearch.cs','src\Influence.cs','src\Decisions.cs','src\Mechanics.cs','src\MechanicsUI.cs','src\Succession.cs','src\PoliticsUI.cs','src\WarEffects.cs','src\WarUI.cs','src\Wars.cs','src\Lang.cs','src\OrganicLayout.cs','src\BranchBoard.cs','src\MapColors.cs','src\LeaderCommand.cs','src\Transitions.cs','src\PortraitSearch.cs','src\MediaArt.cs','src\CommonsMedia.cs','src\MediaPicker.cs','src\Events.cs','src\EventAI.cs','src\EventUI.cs','src\BookmarkFile.cs','src\BookmarkUI.cs','src\Bookmarks.cs')
    $flags = @('/nologo','/optimize+','/codepage:65001','/win32icon:logo.ico','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
    if ($Test) {
        [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'work'))
        & $compiler /out:work\Tests.exe /main:Forge.Tests @flags @sources tests\Demo.cs tests\ExampleGraph.cs tests\OrganicTests.cs tests\PortraitSearchTests.cs tests\Release43Tests.cs tests\EventTests.cs tests\EventAITests.cs tests\MediaTests.cs tests\BookmarkFileTests.cs tests\BookmarkTests.cs tests\Tests.cs tests\RestoreTests.cs tests\BillingTests.cs tests\SeparateTests.cs tests\LayoutTests.cs tests\BranchTests.cs tests\FlexibleLayoutTests.cs tests\IconTests.cs tests\BatchTests.cs tests\LeaderTests.cs tests\WriterTests.cs tests\OllamaTests.cs tests\LocationTests.cs tests\LocalFlowTests.cs tests\ColumnTests.cs tests\WarEffectTests.cs tests\UpdateTests.cs tests\DecisionTests.cs tests\InfluenceTests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
        & .\work\Tests.exe
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
        & $compiler /out:work\Inspect.exe /main:Forge.Inspect @flags @sources tests\Demo.cs tests\ExampleGraph.cs tests\Inspect.cs tests\CountrySearchTests.cs tests\InfluenceTests.cs
        if ($LASTEXITCODE -ne 0) { throw 'UI test build failed.' }
        & .\work\Inspect.exe
        if ($LASTEXITCODE -ne 0) { throw 'UI tests failed.' }
    }
    & $compiler /target:winexe '/out:Focus Forge 0.5.2.exe' @flags @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    Get-Item -LiteralPath '.\Focus Forge 0.5.2.exe' | Select-Object FullName,Length
} finally { Pop-Location }
