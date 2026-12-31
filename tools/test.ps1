[CmdletBinding(DefaultParameterSetName='Fast')]
param(
    [Parameter(ParameterSetName='Class', Position=0, Mandatory)]
    [ValidatePattern('^[\w.]+$')][string]$Class,
    [Parameter(ParameterSetName='Fast')][switch]$Fast,
    [Parameter(ParameterSetName='Full')][switch]$Full,
    [ValidateSet('Debug','Release')][string]$Configuration = 'Debug'
)
. "$PSScriptRoot/common.ps1"
$mode = if ($Class) { $Class } elseif ($Full) { 'full' } else { 'fast' }
$log = Join-Path $logs "test-$mode.log"
$trx = Join-Path $logs "test-$mode.trx"
$arguments = @('test', $solution, '--configuration', $Configuration, '--nologo', '--results-directory', $logs,
    '--logger', "trx;LogFileName=test-$mode.trx", '--logger', 'console;verbosity=normal')
if ($Class) { $arguments += '--filter', "FullyQualifiedName~$Class" }
elseif (!$Full) { $arguments += '--filter', 'Category!=Corpus' }

function Get-TestRevision {
    if (!(Test-Path -LiteralPath (Join-Path $root '.git')) -or !(Get-Command git -ErrorAction SilentlyContinue)) {
        return 'unknown'
    }
    $commit = git -C $root rev-parse --verify HEAD 2>$null
    if ($LASTEXITCODE -or !$commit) { return 'unknown' }
    $changes = git -C $root status --porcelain 2>$null
    if ($LASTEXITCODE) { return 'unknown' }
    if ($changes) { return "$commit-dirty" }
    return $commit
}

function Write-TestEvidence($outcome, $total, $passed, $failed, $skipped) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path $logs 'verification'))
    $id = [Guid]::NewGuid().ToString('N')
    $path = Join-Path $folder.FullName "$($start.ToString('yyyyMMddTHHmmssZ'))-$id.json"
    $runtime = [Runtime.InteropServices.RuntimeInformation]
    $run = $null
    if ($env:GITHUB_ACTIONS -eq 'true') {
        $run = "$env:GITHUB_SERVER_URL/$env:GITHUB_REPOSITORY/actions/runs/$env:GITHUB_RUN_ID/attempts/$env:GITHUB_RUN_ATTEMPT"
    }
    $binaries = [ordered]@{}
    if ($null -ne $total) {
        foreach ($name in 'JediEdit.dll','JediEdit.Tests.dll') {
            $binary = Join-Path $root "JediEdit.Tests/bin/$Configuration/net10.0/$name"
            if (Test-Path -LiteralPath $binary -PathType Leaf) {
                $binaries[$name] = (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash
            }
        }
    }
    # Never copy raw TRX data, which includes machine names, users and local paths.
    $record = [ordered]@{
        version = 1
        id = $id
        startedUtc = $start.ToString('o')
        finishedUtc = [DateTime]::UtcNow.ToString('o')
        revision = $revision
        endRevision = Get-TestRevision
        configuration = $Configuration
        binarySha256 = $binaries
        platform = $runtime::OSDescription
        architecture = $runtime::OSArchitecture.ToString()
        sdk = $sdk
        selection = $selection
        corpusDisabled = $corpusDisabled
        outcome = $outcome
        total = $total
        passed = $passed
        failed = $failed
        skipped = $skipped
        runUrl = $run
    }
    $temp = "$path.tmp"
    try {
        [IO.File]::WriteAllText($temp, ($record | ConvertTo-Json))
        [IO.File]::Move($temp, $path)
    } finally {
        if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
    }
}

Invoke-Helper {
    # The previous run can have a future timestamp after a clock change.
    if (Test-Path -LiteralPath $trx -PathType Leaf) { Remove-Item -LiteralPath $trx }
    $selection = if ($Class) { "filter:$Class" } else { $mode }
    $revision = Get-TestRevision
    $sdk = & (Get-Command dotnet -CommandType Application | Select-Object -First 1) --version
    $start = [DateTime]::UtcNow
    # Filtered-out corpus tests still look for game files during discovery.
    $noCorpus = $env:JEDIEDIT_NO_CORPUS
    if ($mode -eq 'fast') { $env:JEDIEDIT_NO_CORPUS = '1' }
    $corpusDisabled = $env:JEDIEDIT_NO_CORPUS -eq '1'
    try { $code = Invoke-LoggedDotnet $log $arguments }
    finally { $env:JEDIEDIT_NO_CORPUS = $noCorpus }
    if (!(Test-Path -LiteralPath $trx -PathType Leaf)) {
        Write-TestEvidence 'NoReport'
        'FAIL No test report was produced'
        Show-BuildDiagnostics $log
        if (!$code) { exit 1 }
        exit $code
    }

    try {
        [xml]$report = Get-Content -LiteralPath $trx -Raw -Encoding utf8
        $summary = $report.TestRun.ResultSummary
        $counts = $summary.Counters
        if ($counts.total -notmatch '^\d+$' -or $counts.failed -notmatch '^\d+$') {
            throw 'Missing test counters'
        }
        $total = [int]$counts.total
        $failed = [int]$counts.failed
    } catch {
        Write-TestEvidence 'InvalidReport'
        "FAIL Invalid or incomplete test report at $trx"
        Show-BuildDiagnostics $log
        if (!$code) { exit 1 }
        exit $code
    }
    $results = $report.TestRun.Results.UnitTestResult
    # VSTest can leave Counters.notExecuted at zero for skipped xUnit tests.
    $skipped = @($results | Where-Object outcome -eq NotExecuted).Count
    $runErrors = @($summary.RunInfos.RunInfo | Where-Object outcome -eq Error)
    $failedResults = @($results | Where-Object outcome -eq Failed)
    $failed = [Math]::Max($failed, $failedResults.Count)
    $runFailed = $code -or $failed -or $runErrors.Count -or $summary.outcome -in 'Failed','Error','Aborted'
    $passed = @($results | Where-Object outcome -eq Passed).Count
    $outcome = if ($runFailed) { 'Failed' } elseif (!$total) { 'Empty' }
        elseif ($skipped -or $passed -ne $total) { 'Partial' } else { 'Passed' }
    Write-TestEvidence $outcome $total $passed $failed $skipped
    if ($runFailed -and !$failed) {
        'FAIL Test run did not complete successfully'
        if (!$runErrors.Count) { Get-Content -LiteralPath $log -Tail 5 }
    } elseif (!$total) {
        'FAIL 0 tests matched the selection'
    } else {
        $status = if ($runFailed) { 'FAIL' } else { 'PASS' }
        $seconds = ([DateTime]::UtcNow - $start).TotalSeconds
        '{0} {1} tests | {2} failed | {3} skipped | {4:N1}s' -f $status, $total, $failed, $skipped, $seconds
        $failedResults | Select-Object -First 3 | ForEach-Object {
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
    # A host failure can follow an assertion failure. Avoid repeating xUnit's per-test notices.
    $runErrors | Where-Object { !$failed -or $_.Text -notmatch '\[FAIL\]\s*$' } |
        Select-Object -First 2 | ForEach-Object {
            $message = [string]$_.Text
            $message.Substring(0, [Math]::Min(400, $message.Length))
        }
    if ($runFailed -or !$total) {
        "Log saved to $log"
        if (!$code) { exit 1 }
    }
    exit $code
}
