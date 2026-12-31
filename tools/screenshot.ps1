# Saves UI or textured model PNGs without opening the editor.
param(
    [Parameter(Position=0, ValueFromRemainingArguments)][string[]]$Path,
    [string[]]$View = @('form'),
    [string]$Row = '',
    [string]$Section = '',
    [string]$Theme = 'dark',
    [switch]$ReduceDecoration,
    [ValidateRange(1,4000)][int]$Width = 1280,
    [ValidateRange(1,3000)][int]$Height = 800,
    [string]$Model,
    [string]$Profile = '-',
    [string]$Skin = 'Automatic',
    [int]$Frame = 0,
    [float]$Yaw = 0,
    [float]$Pitch = 0,
    [switch]$Transparent,
    [string]$Output,
    [switch]$Force
)
. "$PSScriptRoot/common.ps1"
if ($Model) {
    if (!$Path -and $Profile -eq '-') { throw 'Specify -Profile or supply PK3 paths.' }
    if (!$Output) { $Output = Join-Path $logs 'screenshots/model.png' }
} elseif ($Width -lt 400 -or $Height -lt 300) {
    throw 'UI screenshots need at least 400 by 300 pixels.'
} elseif (!$Path) { $Path = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Screenshots/Samples') -File | ForEach-Object FullName) }
$files = @(foreach ($item in $Path) { (Resolve-Path -LiteralPath $item).ProviderPath })
Invoke-Helper {
    $project = Join-Path $PSScriptRoot 'Screenshots/Screenshots.csproj'
    $log = Join-Path $logs 'screenshot.log'
    $code = Invoke-LoggedDotnet $log @('build', $project, '--nologo', '-v:minimal')
    if ($code) {
        Show-BuildDiagnostics $log
        exit $code
    }
    # Windows PowerShell drops empty arguments, so pass the options as environment variables.
    $options = @(if ($ReduceDecoration) { '--reduce-decoration' })
    $env:JEDIEDIT_SHOT_ROW = $Row
    $env:JEDIEDIT_SHOT_SECTION = $Section
    try {
        # Windows PowerShell turns native stderr into error records, which Stop would make terminating.
        if ($PSVersionTable.PSVersion.Major -eq 5) { $ErrorActionPreference = 'Continue' }
        if ($Model) {
            dotnet (Join-Path $PSScriptRoot 'Screenshots/bin/Debug/net10.0/Screenshots.dll') --model $Output $Model $Skin `
                $Frame "$Yaw" "$Pitch" $Width $Height $Transparent.IsPresent $Profile $Force.IsPresent @files
            exit $LASTEXITCODE
        }
        dotnet (Join-Path $PSScriptRoot 'Screenshots/bin/Debug/net10.0/Screenshots.dll') $root (Join-Path $logs 'screenshots') `
            $Theme $Width $Height ($View -join ',') @options @files
        exit $LASTEXITCODE
    } finally {
        Remove-Item Env:JEDIEDIT_SHOT_ROW, Env:JEDIEDIT_SHOT_SECTION -ErrorAction SilentlyContinue
    }
}
