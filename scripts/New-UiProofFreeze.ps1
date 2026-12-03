# Writes the source/build freeze that OnboardingNativeProof.ReadSourceIdentity verifies.
# Usage: .\New-UiProofFreeze.ps1 -Repo <worktree> -BinDir <UITests output dir> -OutDir <freeze dir>
param(
    [Parameter(Mandatory)] [string] $Repo,
    [Parameter(Mandatory)] [string] $BinDir,
    [Parameter(Mandatory)] [string] $OutDir
)
$ErrorActionPreference = 'Stop'

function Invoke-Git([string[]] $Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new('git')
    $start.WorkingDirectory = $Repo
    $start.RedirectStandardOutput = $true
    $start.UseShellExecute = $false
    $start.StandardOutputEncoding = [Text.UTF8Encoding]::new($false)
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($start)
    $text = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "git $Arguments exited $($process.ExitCode)" }
    $text
}

function Get-UpperSha([string] $Path) {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([IO.File]::ReadAllBytes($Path)))
}

$head = (Invoke-Git @('rev-parse', 'HEAD')).Trim()
[string[]] $relative = (Invoke-Git @('ls-files', '-z', '--cached', '--others', '--exclude-standard')).Split([char]0, [StringSplitOptions]::RemoveEmptyEntries) |
    Select-Object -Unique
[Array]::Sort($relative, [StringComparer]::Ordinal)
$source = [Collections.Generic.List[object]]::new()
foreach ($path in $relative) {
    $full = Join-Path $Repo ($path.Replace('/', [IO.Path]::DirectorySeparatorChar))
    $sha = if ([IO.File]::Exists($full)) { Get-UpperSha $full } else { 'deleted' }
    $source.Add([ordered]@{ path = $path; sha256 = $sha })
}

$build = [Collections.Generic.List[object]]::new()
foreach ($name in 'OpenClaw.Tray.UITests.dll', 'OpenClaw.SetupEngine.UI.dll', 'OpenClaw.SetupEngine.dll', 'OpenClaw.TestSupport.dll') {
    $full = Join-Path $BinDir $name
    if (-not [IO.File]::Exists($full)) { throw "Missing build output $full" }
    $build.Add([ordered]@{ path = "build\ui-tests\$name"; sha256 = Get-UpperSha $full })
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$utf8 = [Text.UTF8Encoding]::new($false)
$sourcePath = Join-Path $OutDir 'full-source-manifest.json'
$buildPath = Join-Path $OutDir 'build-manifest.json'
[IO.File]::WriteAllText($sourcePath, (ConvertTo-Json -InputObject $source.ToArray() -Depth 3), $utf8)
[IO.File]::WriteAllText($buildPath, (ConvertTo-Json -InputObject $build.ToArray() -Depth 3), $utf8)
$manifest = [ordered]@{
    head = $head
    fullSourceManifestSha = Get-UpperSha $sourcePath
    buildManifestSha = Get-UpperSha $buildPath
    sourceFileCount = $source.Count
}
$manifestPath = Join-Path $OutDir 'manifest.json'
[IO.File]::WriteAllText($manifestPath, (ConvertTo-Json -InputObject $manifest -Depth 3), $utf8)
[pscustomobject]@{ head = $head; files = $source.Count; manifestSha = Get-UpperSha $manifestPath }
