# Exercise real VSTest reports without adding intentional failures to JediEdit.Tests.
. "$PSScriptRoot/common.ps1"
$probe = Join-Path $logs 'probe'
$helpers = Join-Path $probe 'tools'

function Test-Probe($filter, $expected, $pattern, $shell = 'pwsh') {
    $output = & $shell -NoProfile -File (Join-Path $helpers 'test.ps1') $filter 2>&1 | Out-String
    if ($LASTEXITCODE -ne $expected -or $output -notmatch $pattern) {
        throw "$shell $filter returned $LASTEXITCODE. Output was $output"
    }
}

function Test-ParallelBuild {
    $marker = Join-Path $helpers 'state'
    Set-Content $marker 'waiting'
    $job = Start-Job -ArgumentList $helpers,$marker -ScriptBlock {
        param($helpers, $marker)
        . (Join-Path $helpers 'common.ps1')
        Invoke-Helper {
            Set-Content $marker 'locked'
            Start-Sleep -Seconds 2
            Set-Content $marker 'released'
        }
    }
    try {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ((Get-Content $marker) -eq 'waiting' -and $timer.Elapsed.TotalSeconds -lt 20) {
            Start-Sleep -Milliseconds 100
        }
        if ((Get-Content $marker) -ne 'locked') { throw 'Lock holder did not start' }
        # Check at the point the build starts, before it can touch shared outputs.
        function dotnet {
            if ((Get-Content $marker) -ne 'released') { throw 'Overlapping helper builds' }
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
    1..5 | ForEach-Object { "warning CS100$_" } | Set-Content $warnings
    Add-Content $warnings 'error CS9999'
    if ((Show-BuildDiagnostics $warnings)[0] -ne 'error CS9999') { throw 'Warnings hid the error' }

    foreach ($script in 'common.ps1','test.ps1','build.ps1') {
        Copy-Item (Join-Path $PSScriptRoot $script) $helpers
    }
    $project = Join-Path $probe 'Probe.csproj'
    [xml]$xml = Get-Content (Join-Path $root 'JediEdit.Tests/JediEdit.Tests.csproj') -Raw
    foreach ($node in $xml.SelectNodes('//ProjectReference|//PackageReference')) {
        if ($node.Include -notin 'Microsoft.NET.Test.Sdk','xunit','xunit.runner.visualstudio') {
            $null = $node.ParentNode.RemoveChild($node)
        }
    }
    $xml.Save($project)
    @'
public class Probe
{
    [Fact(Skip = "intentional")] public void SkipCase() { }
    [Fact] public void FailCase() => Assert.Fail("intentional failure");
    [Fact] public void HostExit() => Environment.Exit(23);
}
'@ | Set-Content (Join-Path $probe 'Probe.cs')
    $sln = Join-Path $probe 'JediEdit.sln'
    $null = dotnet new sln --format sln --name JediEdit --output $probe --force --no-update-check
    if ($LASTEXITCODE) { throw 'Could not create probe solution' }
    $null = dotnet sln $sln add $project
    if ($LASTEXITCODE) { throw 'Could not add probe project' }

    Test-Probe SkipCase 0 'PASS 1 tests \| 0 failed \| 1 skipped'
    Test-Probe HostExit 1 '(?s)FAIL Test run.*(abort|crash)'
    $failure = '(?s)FAIL 1 tests \| 1 failed.*Probe.FailCase.*intentional failure'
    Test-Probe FailCase 1 $failure
    if (Get-Command powershell.exe -ErrorAction SilentlyContinue) {
        Test-Probe FailCase 1 $failure powershell.exe
    }
    Test-ParallelBuild
}
