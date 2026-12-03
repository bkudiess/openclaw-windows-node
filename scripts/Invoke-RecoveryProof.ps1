# Runs the mounted recovery-panel proof for one theme with isolated tray roots.
# Usage: .\Invoke-RecoveryProof.ps1 -Theme Light|Dark -Repo <worktree>
# Published copy: the executed copy hardcoded the worktree path instead of -Repo.
param([Parameter(Mandatory)] [ValidateSet('Light', 'Dark')] [string] $Theme, [Parameter(Mandatory)] [string] $Repo)
$ErrorActionPreference = 'Stop'
$proofRoot = Split-Path -Parent $PSScriptRoot
$run = Join-Path $proofRoot "run-$($Theme.ToLowerInvariant())"
if (Test-Path $run) { throw "Run directory already exists: $run" }
foreach ($name in 'data', 'appdata', 'localappdata', 'proof', 'results') { New-Item -ItemType Directory -Path (Join-Path $run $name) | Out-Null }
for ($dir = [IO.DirectoryInfo]::new($run); $dir; $dir = $dir.Parent) {
    if ($dir.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw "Reparse point in run path: $($dir.FullName)" }
}

$env:PATH = (($env:PATH -split ';' | Where-Object { $_ -and $_ -notmatch 'session-state|\\Temp\\|od-e957' } | Select-Object -Unique) -join ';')
Get-ChildItem Env: | Where-Object Name -like 'OPENCLAW_*' | ForEach-Object { Remove-Item "Env:$($_.Name)" }
$env:OPENCLAW_REPO_ROOT = $repo
$env:OPENCLAW_UI_TEST_RESOURCE_PROFILE = 'Production'
$env:OPENCLAW_UI_TEST_APP_THEME = $Theme
$env:OPENCLAW_UI_PROOF_FREEZE_DIR = Join-Path $proofRoot 'freeze\out'
$env:OPENCLAW_UI_PROOF_MANIFEST_SHA256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData(
    [IO.File]::ReadAllBytes((Join-Path $env:OPENCLAW_UI_PROOF_FREEZE_DIR 'manifest.json'))))
$env:OPENCLAW_UI_PROOF_DIR = Join-Path $run 'proof'
$env:OPENCLAW_TRAY_DATA_DIR = Join-Path $run 'data'
$env:OPENCLAW_TRAY_APPDATA_DIR = Join-Path $run 'appdata'
$env:OPENCLAW_TRAY_LOCALAPPDATA_DIR = Join-Path $run 'localappdata'
$env:OPENCLAW_SKIP_UPDATE_CHECK = '1'
$env:OPENCLAW_VISUAL_TEST = '0'
$env:SLOW_UI_TESTS = '0'
$env:OPENCLAW_UI_RENDER_WAIT_TIMEOUT_SECONDS = '30'

Push-Location $repo
try {
    dotnet test tests\OpenClaw.Tray.UITests\OpenClaw.Tray.UITests.csproj -c Debug -r win-x64 --no-build `
        --filter 'FullyQualifiedName~OpenClaw.Tray.UITests.ConnectionPageRecoveryMountedProofTests' `
        --results-directory (Join-Path $run 'results') --logger "trx;LogFileName=Recovery-$Theme.trx" `
        --logger 'console;verbosity=normal' --blame-hang-timeout 5m *>&1 | Tee-Object (Join-Path $run 'test.log')
    "exit=$LASTEXITCODE"
}
finally { Pop-Location }
