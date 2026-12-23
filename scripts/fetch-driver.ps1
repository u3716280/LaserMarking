$ErrorActionPreference = 'Stop'
$revision = '2023b7293758abc6116db198c5cadc94e24dd11d'
$driver = Join-Path $PSScriptRoot '..\third_party\CtrlBSL'

if (-not (Test-Path (Join-Path $driver 'rust\Cargo.toml'))) {
    New-Item -ItemType Directory -Force (Split-Path $driver) | Out-Null
    git clone https://github.com/gamerpaddy/CtrlBSL.git $driver
    if ($LASTEXITCODE -ne 0) { throw 'Could not clone CtrlBSL.' }
}

git -C $driver fetch origin $revision
if ($LASTEXITCODE -ne 0) { throw 'Could not fetch pinned CtrlBSL revision.' }
git -C $driver checkout --detach $revision
if ($LASTEXITCODE -ne 0) { throw 'Could not select pinned CtrlBSL revision.' }
$actual = (git -C $driver rev-parse HEAD).Trim()
if ($actual -ne $revision) { throw "Unexpected driver revision: $actual" }
Write-Host "CtrlBSL source checked out at $actual"
