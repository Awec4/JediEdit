[CmdletBinding()]
param([Parameter(Mandatory)][string]$Converter)
. "$PSScriptRoot/common.ps1"

$exe = (Get-Item -LiteralPath $Converter -ErrorAction Stop).FullName
$trial = Join-Path $logs ("two-bone-" + [guid]::NewGuid().ToString("N"))
$relative = 'models/players/twobone'
$source = Join-Path "$PSScriptRoot/fixtures/two-bone" $relative
$target = Join-Path $trial $relative
$null = New-Item -ItemType Directory -Path $target
# Never seed the output directory with the expected animation.cfg.
foreach ($name in 'test_turn.xsi', 'twobone.car') {
    Copy-Item -LiteralPath (Join-Path $source $name) -Destination $target
}

Write-Output "Trial folder $trial"
Push-Location -LiteralPath $trial
try {
    & $exe build "$target/twobone.car" -basedir $trial -nocache -newskel -only 'gla,glm,cfg' *> build.log
    if ($LASTEXITCODE) { throw "G2C failed. See $trial/build.log" }
}
finally { Pop-Location }

Invoke-Helper {
    $log = Join-Path $trial 'measure.log'
    $result = Invoke-LoggedDotnet $log @('run', '--project', "$root/tools/Inspector", '--', 'two-bone',
        "$target/twobone.glm", "$target/twobone.gla", "$target/animation.cfg")
    Get-Content -LiteralPath $log -Tail 6
    if ($result) { throw "Pose check failed. See $log" }
}
