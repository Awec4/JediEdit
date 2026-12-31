[CmdletBinding()]
param(
    [string]$Build,
    [string]$Platform,
    [string]$Selection,
    [string]$Directory = (Join-Path $PSScriptRoot '../obj/agent/verification')
)
$ErrorActionPreference = 'Stop'

# A clean build query must never match a dirty checkout at the same commit.
if (!(Test-Path -LiteralPath $Directory -PathType Container)) { return }
Get-ChildItem -LiteralPath $Directory -File -Filter '*.json' |
    Sort-Object Name -Descending | ForEach-Object {
        $record = Get-Content -LiteralPath $_.FullName -Raw -Encoding utf8 | ConvertFrom-Json
        if ($record.version -ne 1) { throw "Unknown evidence schema in $($_.Name)" }
        if ($Build -and ($record.revision -ne $Build -or $record.endRevision -ne $Build)) { return }
        if ($Platform -and $record.platform -notlike "*$Platform*") { return }
        if ($Selection -and $record.selection -ne $Selection) { return }
        $record
    }
