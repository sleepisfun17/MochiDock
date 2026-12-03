# Summarizes a Cobertura coverage report from `dotnet test --collect:"XPlat Code Coverage"` and fails when MochiDock.Core's
# line coverage falls below the threshold. Only MochiDock.Core is measured: app files compiled into the test project are part of
# the test assembly, which coverlet leaves out. In GitHub Actions the table is also written to the job summary.
#
#   dotnet test MochiDock.Tests/MochiDock.Tests.csproj -c Release --collect:"XPlat Code Coverage" --results-directory TestResults/coverage
#   pwsh -NoProfile -File scripts/coverage-summary.ps1 -ResultsDirectory TestResults/coverage
param(
    [Parameter(Mandatory)] [string] $ResultsDirectory,
    [double] $MinimumCoreLineRate = 0.85
)
$ErrorActionPreference = 'Stop'

$report = Get-ChildItem -LiteralPath $ResultsDirectory -Recurse -Filter 'coverage.cobertura.xml' |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (-not $report) { throw "No coverage.cobertura.xml under '$ResultsDirectory'." }

[xml] $xml = Get-Content -LiteralPath $report.FullName -Raw
$rows = foreach ($package in $xml.coverage.packages.package) {
    [pscustomobject]@{
        Package  = $package.name
        Lines    = [double]::Parse($package.'line-rate', [Globalization.CultureInfo]::InvariantCulture)
        Branches = [double]::Parse($package.'branch-rate', [Globalization.CultureInfo]::InvariantCulture)
    }
}

$table = @('| Package | Lines | Branches |', '| --- | ---: | ---: |')
$table += $rows | ForEach-Object { '| {0} | {1:P1} | {2:P1} |' -f $_.Package, $_.Lines, $_.Branches }
$table | Write-Output
if ($env:GITHUB_STEP_SUMMARY) {
    @('## Code coverage', '', "MochiDock.Core minimum: $('{0:P0}' -f $MinimumCoreLineRate) of lines.", '') + $table |
        Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8
}

$core = $rows | Where-Object Package -eq 'MochiDock.Core'
if (-not $core) { throw 'MochiDock.Core is missing from the coverage report.' }
if ($core.Lines -lt $MinimumCoreLineRate) {
    throw ('MochiDock.Core line coverage {0:P1} is below the {1:P0} minimum.' -f $core.Lines, $MinimumCoreLineRate)
}
