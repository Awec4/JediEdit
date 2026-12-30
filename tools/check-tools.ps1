# Run real helper commands, including empty searches and an unmatched xUnit filter.
$ErrorActionPreference = 'Stop'

function Test-HelperOutput([string]$script, [hashtable]$arguments, [int]$expected, [string]$pattern) {
    $result = & (Join-Path $PSScriptRoot $script) @arguments | Out-String
    if ($LASTEXITCODE -ne $expected -or $result -notmatch $pattern) {
        throw "$script $arguments returned $LASTEXITCODE. Output was $result"
    }
}

Test-HelperOutput build.ps1 @{} 0 'Build succeeded'
dotnet build (Join-Path $PSScriptRoot 'AssetCategoryBench/AssetCategoryBench.csproj') --nologo --verbosity quiet
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Test-HelperOutput inspect-template.ps1 @{Name='mbch'; Field='maxhealth'} 0 '(?s)maxhealth \| int .*1 of 1 matches'
Test-HelperOutput inspect-enum.ps1 @{Name='animations'; Search='BOTH_RUN'; Limit=1} 0 '(?s)^BOTH_RUN[^\r\n]*\r?\n1 of \d+ matches'
Test-HelperOutput inspect-enum.ps1 @{Name='animations'; Search='__missing_token__'} 1 '0 of 0 matches'
Test-HelperOutput test.ps1 @{Class='SaveServiceTests'} 0 'PASS [1-9]\d* tests'
Test-HelperOutput test.ps1 @{Class='NoSuchJediEditTestClass'} 1 'FAIL 0 tests matched the selection'
Test-HelperOutput screenshot.ps1 @{Row='sample.efx'; Section='Particle 1'; View='form,preview'} 0 '(?s)form\.png \| 1280x800.*preview\.png'
Test-HelperOutput screenshot.ps1 @{Row='sample.efx'; View='duplicates'} 1 ''
Test-HelperOutput screenshot.ps1 @{View='no-such-view'} 2 ''
& (Join-Path $PSScriptRoot 'check-regressions.ps1')
if ($LASTEXITCODE) { exit $LASTEXITCODE }
'Helper checks passed'
exit 0
