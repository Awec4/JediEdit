param([Parameter(Mandatory, Position=0)][string]$Name, [string]$Field, [ValidateRange(1,100)][int]$Limit = 20)
. "$PSScriptRoot/common.ps1"
Invoke-Inspector template $Name $Limit $Field
