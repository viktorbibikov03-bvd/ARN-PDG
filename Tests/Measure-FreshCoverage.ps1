[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',
    [ValidateSet('AnyCPU', 'x86')]
    [string] $Platform = 'AnyCPU',
    [string] $NativeComMegapoint,
    [switch] $OpenReport
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $PSScriptRoot 'Tests.csproj'
$settings = Join-Path $PSScriptRoot 'coverage.runsettings'
$runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N')
$results = Join-Path $root ('artifacts/coverage-fresh/' + $runId)
$nativeTest = 'VrdoPdg.Tests.RastrLifecycleTests.NativeCom_OpensSavedMegapointAndReleasesOwnedObject'
$reports = [Collections.Generic.List[string]]::new()

if ($NativeComMegapoint) {
    if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
        throw 'The native COM test requires Windows and an installed Bars COM server.'
    }
    $NativeComMegapoint = (Resolve-Path -LiteralPath $NativeComMegapoint).ProviderPath
    if (-not (Test-Path -LiteralPath $NativeComMegapoint -PathType Leaf)) {
        throw 'NativeComMegapoint must point to a saved test megapoint.'
    }
}

function Get-SourceSnapshot {
    $sourceDirectories = @('Main', 'Infrastructure', 'Infrastructure.Bars', 'Tests', 'View') |
        ForEach-Object { Join-Path $root $_ }
    $files = Get-ChildItem -LiteralPath $sourceDirectories -Recurse -File |
        Where-Object {
            $_.FullName -notmatch '[/\\](bin|obj|artifacts|\.tools|\.git)[/\\]' -and
            ($_.Extension -in @('.cs', '.csproj', '.runsettings', '.ps1') -or $_.Name -eq '.editorconfig')
        } | Sort-Object FullName
    $snapshot = @($files | ForEach-Object {
        [PSCustomObject]@{
            File = $_.FullName.Substring($root.Length).TrimStart([char[]]'\/')
            Hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
        }
    })
    return ConvertTo-Json -InputObject $snapshot -Depth 4 -Compress
}

function Invoke-TestRun([string] $Name, [string] $Filter, [string] $RunSettings) {
    $directory = Join-Path $results $Name
    $testArguments = @(
        'test', $project, '--no-build', '--configuration', $Configuration,
        "-p:Platform=$Platform", '--settings', $RunSettings,
        '--collect', 'XPlat Code Coverage', '--results-directory', $directory,
        '--logger', 'trx;LogFileName=tests.trx', '--filter', $Filter, '--nologo'
    )
    & dotnet @testArguments
    if ($LASTEXITCODE -ne 0) { throw "Tests failed. Results: $directory" }

    [xml] $trx = Get-Content -LiteralPath (Join-Path $directory 'tests.trx') -Raw -Encoding UTF8
    $counters = $trx.TestRun.ResultSummary.Counters
    if ([int] $counters.executed -eq 0 -or [int] $counters.passed -ne [int] $counters.executed) {
        throw "The selected tests were not completed successfully: $Filter"
    }

    # TRX copies attachments into user/date/In/...; only direct collector files are used.
    $collectorReports = @(Get-ChildItem -LiteralPath $directory -Directory |
        ForEach-Object {
            Get-ChildItem -LiteralPath $_.FullName -File -Filter 'coverage.cobertura.xml'
        })
    if ($collectorReports.Count -ne 1) {
        throw "Expected one original collector XML in $directory; found $($collectorReports.Count)."
    }
    [xml] $coverage = Get-Content -LiteralPath $collectorReports[0].FullName -Raw -Encoding UTF8
    if ($coverage.SelectNodes('//class[starts-with(@name,"VrdoPdg.Tests.")]').Count -ne 0) {
        throw 'The report contains test classes. Check coverage.runsettings.'
    }
    $reports.Add($collectorReports[0].FullName)
}

function Get-NativeRunSettings {
    # A runsettings EnvironmentVariables entry overrides the parent environment.
    [xml] $xml = Get-Content -LiteralPath $settings -Raw -Encoding UTF8
    $configurationNode = $xml.SelectSingleNode('/RunSettings/RunConfiguration')
    if ($null -eq $configurationNode) {
        $configurationNode = $xml.DocumentElement.AppendChild($xml.CreateElement('RunConfiguration'))
    }
    $environmentNode = $configurationNode.SelectSingleNode('EnvironmentVariables')
    if ($null -eq $environmentNode) {
        $environmentNode = $configurationNode.AppendChild($xml.CreateElement('EnvironmentVariables'))
    }
    $variableNode = $environmentNode.SelectSingleNode('VRDO_PDG_COM_TEST_MEGAPOINT')
    if ($null -eq $variableNode) {
        $variableNode = $environmentNode.AppendChild($xml.CreateElement('VRDO_PDG_COM_TEST_MEGAPOINT'))
    }
    $variableNode.InnerText = $NativeComMegapoint
    $nativeSettings = Join-Path $results 'native.runsettings'
    $xml.Save($nativeSettings)
    return $nativeSettings
}

New-Item -ItemType Directory -Path $results -Force | Out-Null
$sourceBefore = Get-SourceSnapshot
$sourceBefore | Set-Content -LiteralPath (Join-Path $results 'sources.json') -Encoding UTF8

# Both runs use exactly the same newly built binaries and PDB files.
& dotnet build $project --configuration $Configuration "-p:Platform=$Platform" -p:EmitCompilerGeneratedFiles=true -t:Rebuild --nologo
if ($LASTEXITCODE -ne 0) { throw 'The current test project could not be rebuilt.' }

Invoke-TestRun 'managed' 'TestCategory!=BarsCom' $settings
if ($NativeComMegapoint) {
    Invoke-TestRun 'native' "FullyQualifiedName=$nativeTest" (Get-NativeRunSettings)
}
if ((Get-SourceSnapshot) -ne $sourceBefore) {
    throw 'Source files changed during measurement. Run coverage again on unchanged source.'
}

# Fail rather than display pre-refactoring method metrics for the updated source.
[xml] $managedCoverage = Get-Content -LiteralPath $reports[0] -Raw -Encoding UTF8
foreach ($method in @('GetCalendarHours', 'ReadPointBounds', 'CreateControlledStepChange')) {
    if ($managedCoverage.SelectNodes("//method[@name='$method']").Count -eq 0) {
        throw "The XML does not contain the refactored method $method. Check the build/collector configuration."
    }
}

# Use the net10.0 DLL explicitly; never reuse an old net11 shim or allow-roll-forward config.
$toolDirectory = Join-Path $root '.tools/rg10-563'
$toolBase = Join-Path $toolDirectory '.store/dotnet-reportgenerator-globaltool/5.6.3/dotnet-reportgenerator-globaltool/5.6.3/tools/net10.0/any'
$generator = Join-Path $toolBase 'ReportGenerator.dll'
if (-not (Test-Path -LiteralPath $generator -PathType Leaf)) {
    & dotnet tool install dotnet-reportgenerator-globaltool --version 5.6.3 --framework net10.0 --tool-path $toolDirectory
    if ($LASTEXITCODE -ne 0) { throw 'ReportGenerator net10.0 installation failed.' }
}

$html = Join-Path $results 'html'
$reportPaths = $reports -join ';'
& dotnet $generator "-reports:$reportPaths" "-targetdir:$html" '-reporttypes:Html;Cobertura;TextSummary'
if ($LASTEXITCODE -ne 0) { throw 'ReportGenerator failed. See the diagnostic output above.' }
if ((Get-SourceSnapshot) -ne $sourceBefore) {
    throw 'Source files changed while creating HTML. Do not use this report; measure again on unchanged source.'
}
$index = Join-Path $html 'index.html'
if (-not (Test-Path -LiteralPath $index -PathType Leaf)) {
    throw "ReportGenerator did not create an HTML report: $index"
}
Write-Host "HTML report: $index"
Write-Host "Merged XML: $(Join-Path $html 'Cobertura.xml')"
Write-Host "Source snapshot: $(Join-Path $results 'sources.json')"

if ($OpenReport) {
    Start-Process -FilePath $index
}
