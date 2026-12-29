# Saves PNGs of the real views without opening the app or reading its settings.
param(
    [Parameter(Position=0, ValueFromRemainingArguments)][string[]]$Path,
    [string[]]$View = @('form'),
    [string]$Row = '',
    [string]$Section = '',
    [string]$Theme = 'dark',
    [ValidateRange(400,4000)][int]$Width = 1280,
    [ValidateRange(300,3000)][int]$Height = 800
)
. "$PSScriptRoot/common.ps1"
if (!$Path) { $Path = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Screenshots/Samples') -File | ForEach-Object FullName) }
$files = @($Path | ForEach-Object { (Resolve-Path -LiteralPath $_).ProviderPath })
Invoke-Helper {
    $project = Join-Path $PSScriptRoot 'Screenshots/Screenshots.csproj'
    $log = Join-Path $logs 'screenshot.log'
    $code = Invoke-LoggedDotnet $log @('build', $project, '--nologo', '-v:minimal')
    if ($code) {
        Show-BuildDiagnostics $log
        exit $code
    }
    # Windows PowerShell drops empty arguments, so pass the options as environment variables.
    $env:JEDIEDIT_SHOT_ROW = $Row
    $env:JEDIEDIT_SHOT_SECTION = $Section
    try {
        # Windows PowerShell turns native stderr into error records, which Stop would make terminating.
        if ($PSVersionTable.PSVersion.Major -eq 5) { $ErrorActionPreference = 'Continue' }
        dotnet (Join-Path $PSScriptRoot 'Screenshots/bin/Debug/net10.0/Screenshots.dll') $root (Join-Path $logs 'screenshots') `
            $Theme $Width $Height ($View -join ',') @files
        exit $LASTEXITCODE
    } finally {
        Remove-Item Env:JEDIEDIT_SHOT_ROW, Env:JEDIEDIT_SHOT_SECTION -ErrorAction SilentlyContinue
    }
}
