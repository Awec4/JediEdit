[CmdletBinding()]
param([Parameter(Mandatory)][string]$Converter)
. "$PSScriptRoot/common.ps1"

$exe = (Get-Item -LiteralPath $Converter -ErrorAction Stop).FullName
$trial = Join-Path $logs ("two-bone-" + [guid]::NewGuid().ToString("N"))
$relative = 'models/players/twobone'
$source = Join-Path "$PSScriptRoot/fixtures/two-bone" $relative
$target = Join-Path $trial "first/$relative"

Write-Output "Trial folder $trial"
# Two clean builds in separate game roots must produce the same bytes.
foreach ($run in 'first', 'second') {
    $base = Join-Path $trial $run
    $folder = Join-Path $base $relative
    $null = New-Item -ItemType Directory -Path $folder
    # Never seed the output directory with the expected animation.cfg.
    foreach ($name in 'test_turn.xsi', 'twobone.car') {
        Copy-Item -LiteralPath (Join-Path $source $name) -Destination $folder
    }
    Push-Location -LiteralPath $base
    try {
        & $exe build "$folder/twobone.car" -basedir $base -nocache -newskel -only 'gla,glm,cfg' *> build.log
        if ($LASTEXITCODE) { throw "G2C failed. See $base/build.log" }
    }
    finally { Pop-Location }
}
foreach ($name in 'twobone.glm', 'twobone.gla', 'animation.cfg') {
    $hashes = foreach ($run in 'first', 'second') {
        (Get-FileHash -LiteralPath (Join-Path $trial "$run/$relative/$name") -Algorithm SHA256).Hash
    }
    if ($hashes[0] -ne $hashes[1]) { throw "$name differs between two clean builds. See $trial" }
    Write-Output "$name SHA-256 $($hashes[0]) in both builds"
}

Invoke-Helper {
    $log = Join-Path $trial 'measure.log'
    $result = Invoke-LoggedDotnet $log @('run', '--project', "$root/tools/Inspector", '--', 'two-bone',
        "$target/twobone.glm", "$target/twobone.gla", "$target/animation.cfg")
    Get-Content -LiteralPath $log -Tail 6
    if ($result) { throw "Pose check failed. See $log" }
}
