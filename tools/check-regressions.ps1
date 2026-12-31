# Exercise real VSTest reports without adding intentional failures to JediEdit.Tests.
. "$PSScriptRoot/common.ps1"
$probe = Join-Path $logs 'helper-regressions'
$helpers = Join-Path $probe 'tools'

function Test-Probe($filter, $expected, $pattern, $shell) {
    $script = Join-Path $helpers 'test.ps1'
    if ($shell) {
        $output = & $shell -NoProfile -File $script $filter 2>&1 | Out-String
    } else {
        $output = & $script $filter | Out-String
    }
    if ($LASTEXITCODE -ne $expected -or $output -notmatch $pattern) {
        throw "$shell $filter returned $LASTEXITCODE. Output was $output"
    }
}

function Test-ReportHandling {
    # A separate copy also checks that wildcard characters in the checkout path are literal.
    $folder = Join-Path $probe '[sample] checkout'
    $scripts = Join-Path $folder 'tools'
    $results = Join-Path $folder 'obj/agent'
    $null = [IO.Directory]::CreateDirectory($scripts)
    $null = [IO.Directory]::CreateDirectory($results)
    foreach ($file in 'test.ps1','build.ps1','common.ps1') {
        Copy-Item -LiteralPath (Join-Path $helpers $file) -Destination $scripts
    }

    $reportPath = Join-Path $results 'test-Example.trx'
    function dotnet {
        if ($fixture) { Set-Content -LiteralPath $reportPath -Value $fixture }
        'Simulated log output'
        $global:LASTEXITCODE = $nativeExit
    }
    function Test-Report($fixture, $nativeExit, $expected, $pattern) {
        $history = Join-Path $results 'verification'
        $before = @(Get-ChildItem -LiteralPath $history -Filter '*.json' -ErrorAction SilentlyContinue).Name
        $output = & (Join-Path $scripts 'test.ps1') Example | Out-String
        if ($LASTEXITCODE -ne $expected -or $output -notmatch $pattern -or $output -notmatch 'Log saved') {
            throw "Unexpected test summary (exit $LASTEXITCODE) $output"
        }
        $added = @(Get-ChildItem -LiteralPath $history -Filter '*.json' | Where-Object Name -NotIn $before)
        if ($added.Count -ne 1) { throw 'Expected one new verification record' }
        $record = Get-Content -LiteralPath $added[0].FullName -Raw -Encoding utf8 | ConvertFrom-Json
        if ($record.selection -ne 'filter:Example' -or !$record.platform -or !$record.sdk -or
            $record.revision -ne 'unknown' -or $record.outcome -eq 'Passed') {
            throw 'Incorrect verification metadata for failed probe'
        }
    }

    $pass = '<TestRun><ResultSummary outcome="Completed"><Counters total="1" failed="0"/></ResultSummary></TestRun>'
    Set-Content -LiteralPath $reportPath -Value $pass
    (Get-Item -LiteralPath $reportPath).LastWriteTimeUtc = [DateTime]::UtcNow.AddMinutes(10)
    Test-Report $null 0 1 'No test report'
    Test-Report '<TestRun>' 7 7 'Invalid or incomplete'
    Test-Report '<TestRun/>' 0 1 'Invalid or incomplete'
    Test-Report ($pass.Replace('failed="0"', 'failed="1"')) 0 1 'FAIL 1 tests \| 1 failed'
    $failure = '<Results><UnitTestResult testName="Example" outcome="Failed"/></Results>'
    $crash = '<RunInfos><RunInfo outcome="Error"><Text>Host crashed</Text></RunInfo></RunInfos>'
    $mixed = $pass.Replace('<ResultSummary', $failure + '<ResultSummary').Replace('</ResultSummary>', $crash + '</ResultSummary>')
    Test-Report $mixed 9 9 '(?s)FAIL 1 tests \| 1 failed.*Example.*Host crashed'

    $reader = Join-Path $root 'tools/verification.ps1'
    $rows = @(& $reader -Directory (Join-Path $results 'verification') -Build unknown -Selection filter:Example)
    if ($rows.outcome -notcontains 'NoReport' -or $rows.outcome -notcontains 'InvalidReport' -or
        $rows.outcome -notcontains 'Failed') { throw 'Missing failure evidence' }
    if (& $reader -Directory (Join-Path $results 'verification') -Build abcdef0) {
        throw 'Unrelated build returned by evidence query'
    }
}

function Test-ParallelBuild {
    $marker = Join-Path $helpers 'state'
    Set-Content -LiteralPath $marker -Value 'waiting'
    $job = Start-Job -ArgumentList $helpers,$marker -ScriptBlock {
        param($helpers, $marker)
        . (Join-Path $helpers 'common.ps1')
        Invoke-Helper {
            Set-Content -LiteralPath $marker -Value 'locked'
            Start-Sleep -Seconds 2
            Set-Content -LiteralPath $marker -Value 'released'
        }
    }
    try {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ((Get-Content -LiteralPath $marker) -eq 'waiting' -and $timer.Elapsed.TotalSeconds -lt 20) {
            Start-Sleep -Milliseconds 100
        }
        if ((Get-Content -LiteralPath $marker) -ne 'locked') { throw 'Lock holder did not start' }
        # Check at the point the build starts, before it can touch shared outputs.
        function dotnet {
            if ((Get-Content -LiteralPath $marker) -ne 'released') { throw 'Overlapping helper builds' }
            $global:LASTEXITCODE = 0
        }
        $null = & (Join-Path $helpers 'build.ps1')
        if ($LASTEXITCODE) { throw 'Concurrent build failed' }
        $null = Wait-Job $job
        if ($job.State -ne 'Completed') { throw 'Lock holder failed' }
    } finally {
        Remove-Job $job -Force
    }
}

Invoke-Helper {
    $null = New-Item -ItemType Directory -Force -Path $helpers
    $warnings = Join-Path $probe 'warnings.log'
    1..6 | ForEach-Object { "sample.cs(1,1): warning CS100$_ : example" } | Set-Content -LiteralPath $warnings
    Add-Content -LiteralPath $warnings -Value @('    6 Warning(s)', '    0 Error(s)')
    $shown = @(Show-BuildDiagnostics $warnings)
    if (($shown -match 'warning CS').Count -ne 5 -or $shown -match '0 Error') {
        throw 'Build summary hid the warnings'
    }
    Add-Content -LiteralPath $warnings -Value 'warning : Error: quoted text'
    1..5 | ForEach-Object { 'error CS9999: failure' } | Add-Content -LiteralPath $warnings
    Add-Content -LiteralPath $warnings -Value 'sample.csproj : error : missing input'
    $shown = @(Show-BuildDiagnostics $warnings)
    if ($shown[0] -notmatch 'error CS9999' -or $shown[1] -notmatch 'error : missing input') {
        throw 'Warnings hid a coded or uncoded error'
    }

    foreach ($script in 'common.ps1','test.ps1','build.ps1') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $script) -Destination $helpers
    }
    Test-ReportHandling
    $project = Join-Path $probe 'Probe.csproj'
    [xml]$xml = Get-Content -LiteralPath (Join-Path $root 'JediEdit.Tests/JediEdit.Tests.csproj') -Raw
    # The temporary project only compiles Probe.cs, without linked repository sources.
    foreach ($node in $xml.SelectNodes('//Compile|//ProjectReference|//PackageReference')) {
        if ($node.Include -notin 'Microsoft.NET.Test.Sdk','xunit.v3.mtp-off','xunit.runner.visualstudio') {
            $null = $node.ParentNode.RemoveChild($node)
        }
    }
    # Some xUnit adapters keep waiting after the probe deliberately exits its worker.
    $settings = Join-Path $probe 'probe.runsettings'
    '<RunSettings><RunConfiguration><TestSessionTimeout>20000</TestSessionTimeout></RunConfiguration></RunSettings>' |
        Set-Content -LiteralPath $settings -Encoding utf8
    $timeout = $xml.CreateElement('RunSettingsFilePath')
    $timeout.InnerText = $settings
    $null = $xml.SelectSingleNode('//PropertyGroup').AppendChild($timeout)
    $xml.Save($project)
    @'
public class Probe
{
    [Fact(Skip = "intentional")] public void SkipCase() { }
    [Fact] public void FailCase() => Assert.Fail("intentional failure");
    [Fact] public void HostExit() => Environment.Exit(23);
}
'@ | Set-Content -LiteralPath (Join-Path $probe 'Probe.cs')
    $sln = Join-Path $probe 'JediEdit.sln'
    $null = dotnet new sln --format sln --name JediEdit --output $probe --force --no-update-check
    if ($LASTEXITCODE) { throw 'Could not create probe solution' }
    $null = dotnet sln $sln add $project
    if ($LASTEXITCODE) { throw 'Could not add probe project' }

    Test-Probe SkipCase 0 'PASS 1 tests \| 0 failed \| 1 skipped'
    $skipped = & (Join-Path $root 'tools/verification.ps1') -Directory (Join-Path $probe 'obj/agent/verification') -Selection filter:SkipCase |
        Select-Object -First 1
    if ($skipped.outcome -ne 'Partial' -or $skipped.skipped -ne 1) { throw 'Skipped case counted as a pass' }
    Test-Probe HostExit 1 '(?s)FAIL Test run.*(abort|crash|FATAL ERROR)'
    $failure = '(?s)FAIL 1 tests \| 1 failed.*Probe.FailCase.*intentional failure'
    Test-Probe FailCase 1 $failure
    if ($PSVersionTable.PSEdition -ne 'Desktop' -and (Get-Command powershell.exe -ErrorAction SilentlyContinue)) {
        Test-Probe FailCase 1 $failure powershell.exe
    }
    Test-ParallelBuild
}
exit 0
