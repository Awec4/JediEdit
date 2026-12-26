[CmdletBinding(DefaultParameterSetName='Fast')]
param(
    [Parameter(ParameterSetName='Class', Position=0, Mandatory)]
    [ValidatePattern('^[\w.]+$')][string]$Class,
    [Parameter(ParameterSetName='Fast')][switch]$Fast,
    [Parameter(ParameterSetName='Full')][switch]$Full
)
. "$PSScriptRoot/common.ps1"
$mode = if ($Class) { $Class } elseif ($Full) { 'full' } else { 'fast' }
$log = Join-Path $logs "test-$mode.log"
$trx = Join-Path $logs "test-$mode.trx"
$arguments = @('test', $solution, '--nologo', '--results-directory', $logs,
    '--logger', "trx;LogFileName=test-$mode.trx", '--logger', 'console;verbosity=normal')
if ($Class) { $arguments += '--filter', "FullyQualifiedName~$Class" }
elseif (!$Full) { $arguments += '--filter', 'Category!=Corpus' }

Invoke-Helper {
    $start = [DateTime]::UtcNow
    $code = Invoke-LoggedDotnet $log $arguments
    if (!(Test-Path -LiteralPath $trx) -or (Get-Item -LiteralPath $trx).LastWriteTimeUtc -lt $start) {
        Show-BuildDiagnostics $log
        if (!$code) { exit 1 }
        exit $code
    }

    [xml]$report = Get-Content -LiteralPath $trx -Raw -Encoding utf8
    $summary = $report.TestRun.ResultSummary
    $counts = $summary.Counters
    $results = $report.TestRun.Results.UnitTestResult
    # VSTest can leave Counters.notExecuted at zero for skipped xUnit tests.
    $skipped = @($results | Where-Object outcome -eq NotExecuted).Count
    $runErrors = @($summary.RunInfos.RunInfo | Where-Object outcome -eq Error)
    $runFailed = $code -or $runErrors.Count -or $summary.outcome -in 'Failed','Error','Aborted'
    if ($runFailed -and [int]$counts.failed -eq 0) {
        'FAIL Test run did not complete successfully'
        if ($runErrors.Count) {
            $message = [string]$runErrors[0].Text
            $message.Substring(0, [Math]::Min(400, $message.Length))
        } else {
            Get-Content -LiteralPath $log -Tail 5
        }
    } elseif ([int]$counts.total -eq 0) {
        'FAIL 0 tests matched the selection'
    } else {
        $status = if ($runFailed) { 'FAIL' } else { 'PASS' }
        $seconds = ([DateTime]::UtcNow - $start).TotalSeconds
        '{0} {1} tests | {2} failed | {3} skipped | {4:N1}s' -f $status, $counts.total, $counts.failed, $skipped, $seconds
        $results | Where-Object outcome -eq Failed | Select-Object -First 3 | ForEach-Object {
            $_.testName
            $info = $_.Output.ErrorInfo
            foreach ($part in $info.Message, $info.StackTrace) {
                if ($part) {
                    $part -split '\r?\n' | Select-Object -First 4 | ForEach-Object {
                        $_.Substring(0, [Math]::Min(300, $_.Length))
                    }
                }
            }
        }
    }
    if ($runFailed -or [int]$counts.total -eq 0) {
        "Log saved to $log"
        if (!$code) { exit 1 }
    }
    exit $code
}
