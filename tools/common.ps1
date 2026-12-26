$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path $PSScriptRoot
$logs = Join-Path $root 'obj/agent'
$null = New-Item -ItemType Directory -Force -Path $logs
$solution = Join-Path $root 'JediEdit.sln'

# Keep the outputs stable until the test host or inspector has finished using them.
function Invoke-Helper([scriptblock]$action) {
    $path = Join-Path $logs 'helpers.lock'
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        try {
            $lock = [IO.File]::Open($path, 'OpenOrCreate', 'ReadWrite', 'None')
            break
        } catch [IO.IOException] {
            if ($timer.Elapsed.TotalMinutes -ge 10) { throw }
            Start-Sleep -Milliseconds 150
        }
    }
    try { & $action }
    finally { $lock.Dispose() }
}

function Invoke-LoggedDotnet($log, [string[]]$arguments) {
    # Windows PowerShell turns redirected native stderr into error records.
    if ($PSVersionTable.PSVersion.Major -eq 5) { $ErrorActionPreference = 'Continue' }
    dotnet @arguments *> $log
    return $LASTEXITCODE
}

function Show-BuildDiagnostics($log) {
    $issues = @(Select-String -LiteralPath $log -Pattern '\berror\b' |
        Select-Object -ExpandProperty Line -Unique -First 5)
    if (!$issues) {
        $issues = Select-String -LiteralPath $log -Pattern '\bwarning\b' |
            Select-Object -ExpandProperty Line -Unique -First 5
    }
    if (!$issues) { $issues = Get-Content -LiteralPath $log -Tail 6 }
    foreach ($line in $issues) { $line.Substring(0, [Math]::Min(400, $line.Length)) }
    "Log saved to $log"
}

function Invoke-Inspector($kind, $name, $limit, $query) {
    Invoke-Helper {
        $project = Join-Path $PSScriptRoot 'Inspector/Inspector.csproj'
        $log = Join-Path $logs "inspect-$kind.log"
        $code = Invoke-LoggedDotnet $log @('build', $project, '--nologo', '-v:minimal')
        if ($code) {
            Show-BuildDiagnostics $log
            exit $code
        }
        $arguments = @((Join-Path $root 'Templates'), $kind, $name, $limit)
        if ($query) { $arguments += $query }
        dotnet (Join-Path $PSScriptRoot 'Inspector/bin/Debug/net10.0/Inspector.dll') @arguments
        exit $LASTEXITCODE
    }
}
