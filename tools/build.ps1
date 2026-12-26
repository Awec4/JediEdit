. "$PSScriptRoot/common.ps1"
Invoke-Helper {
    $log = Join-Path $logs 'build.log'
    $code = Invoke-LoggedDotnet $log @('build', $solution, '--nologo', '-v:minimal')
    if ($code -or (Select-String -LiteralPath $log -Pattern '\bwarning\s+\w+\s*:' -Quiet)) {
        Show-BuildDiagnostics $log
    }
    if (!$code) { 'Build succeeded' }
    exit $code
}
