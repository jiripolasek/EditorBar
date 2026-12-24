# Run from a checkout with the release tag available locally.
[CmdletBinding()]
param(
    [ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')]
    [string] $Release = 'v5.0.0',
    [switch] $Capture
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$tests = 'Tests\JPSoftworks.EditorBar.Configuration.Tests'
$current = Join-Path $root $tests
$fixtures = Join-Path $current "Fixtures\Roaming\$Release"
$commit = git -C $root rev-parse --verify "refs/tags/$Release^{commit}"
if ($LASTEXITCODE) { throw "Local release tag $Release is required." }
if ($Capture -and (Test-Path -LiteralPath $fixtures)) { throw "Refusing to overwrite $fixtures." }

function Invoke-RoamingTests([string] $Project, [string] $Filter) {
    $report = "$Filter.trx"
    dotnet test $Project --configuration Release --nologo --verbosity minimal --filter "FullyQualifiedName~$Filter" `
        --results-directory $work --logger "trx;LogFileName=$report"
    if ($LASTEXITCODE) { throw "Failed to verify $Filter." }
    [xml] $result = Get-Content -LiteralPath (Join-Path $work $report) -Raw
    if ([int] $result.TestRun.ResultSummary.Counters.passed -lt 1) { throw "No passing tests for $Filter." }
}

$previous = $env:EDITORBAR_ROAMING_TEST_DIR
$work = Join-Path $root ('obj\Roaming-' + [Guid]::NewGuid().ToString('N'))
$released = Join-Path $work 'release'
$archive = Join-Path $work 'release.zip'
$exchange = Join-Path $work $Release
New-Item -ItemType Directory -Path $exchange | Out-Null
try {
    Write-Host "Testing $Release ($commit) against $root"
    git -C $root archive --format=zip --output=$archive $commit -- `
        Configuration Options Dialogs Helpers Directory.Build.props Tests/JPSoftworks.EditorBar.Configuration.Tests
    if ($LASTEXITCODE) { throw 'Could not extract the release sources.' }
    Expand-Archive -LiteralPath $archive -DestinationPath $released
    $old = Join-Path $released $tests
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ReleasedRoamingTests.cs') -Destination $old
    Copy-Item -LiteralPath (Join-Path $current 'TestSettingsManager.cs') -Destination $old
    $env:EDITORBAR_ROAMING_TEST_DIR = $exchange
    Invoke-RoamingTests $old 'ReleasedRoamingTests.RecordPublishedSettings'
    if ($Capture) { New-Item -ItemType Directory -Path $fixtures | Out-Null }
    foreach ($name in 'local.json', 'published.json', 'edited.json') {
        $actual = Join-Path $exchange $name
        $expected = Join-Path $fixtures $name
        if ($Capture) { Copy-Item -LiteralPath $actual -Destination $expected }
        $recorded = [IO.File]::ReadAllText($expected).Replace("`r`n", "`n")
        if ([IO.File]::ReadAllText($actual).Replace("`r`n", "`n") -cne $recorded) {
            throw "$Release no longer matches $name."
        }
    }

    if ($Capture) { return }
    Invoke-RoamingTests $current 'CrossVersionRoamingTests'
    if (!(Test-Path -LiteralPath (Join-Path $exchange 'reply.json'))) { throw 'No response from the current version.' }
    Invoke-RoamingTests $old 'ReleasedRoamingTests.CheckCurrentReply'
    $published = Get-Content -LiteralPath (Join-Path $exchange 'published.json') -Raw | ConvertFrom-Json
    $reply = Get-Content -LiteralPath (Join-Path $exchange 'reply.json') -Raw | ConvertFrom-Json
    $response = if ($reply.schemaVersion -gt $published.schemaVersion) { 'paused-local.json' } else { 'returned.json' }
    if (!(Test-Path -LiteralPath (Join-Path $exchange $response))) { throw "Missing $response from the released version." }
    Invoke-RoamingTests $current 'CrossVersionRoamingTests.UpgradeAloneDoesNotPublishAndARealEditRetainsTheReleasedHistory'
}
finally {
    $env:EDITORBAR_ROAMING_TEST_DIR = $previous
    $scratch = Get-Item -LiteralPath $work
    if ($scratch.FullName -ne $work -or $scratch.LinkType -or $scratch.Parent.LinkType) { throw 'Unexpected scratch path.' }
    Remove-Item -LiteralPath $scratch.FullName -Recurse -Force
}
