param(
    [ValidateSet('Validate', 'Prepare', 'EditMode', 'PlayMode', 'Build', 'Open', 'Capture')]
    [string]$Action = 'Prepare',
    [string]$WindowsRoot = 'C:\Projects\attack_defense_demo',
    [string]$EditorPath = 'C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe'
)

$ErrorActionPreference = 'Stop'
$sourceRoot = Split-Path $PSScriptRoot -Parent
$marker = Join-Path $WindowsRoot '.fixed-duel-mirror.json'
if (-not (Test-Path -LiteralPath $EditorPath)) { throw "Unity executable not found: $EditorPath" }
if (Test-Path -LiteralPath $WindowsRoot) {
    if (-not (Test-Path -LiteralPath $marker)) {
        throw "Destination exists but is not a managed Fixed Duel mirror: $WindowsRoot. Delete that directory or pass another -WindowsRoot."
    }
    $ownership = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
    if ($ownership.source -ne $sourceRoot) {
        throw "Destination $WindowsRoot belongs to source '$($ownership.source)', not '$sourceRoot'. Delete '$marker' to adopt the existing copy, or pass another -WindowsRoot."
    }
} else {
    New-Item -ItemType Directory -Path $WindowsRoot | Out-Null
    @{ source = $sourceRoot; editor = $EditorPath } | ConvertTo-Json | Set-Content -LiteralPath $marker -Encoding UTF8
}

$project = Join-Path $WindowsRoot 'UnityProject'
$reports = Join-Path $WindowsRoot 'Reports'
New-Item -ItemType Directory -Force -Path $project, $reports | Out-Null
foreach ($directory in @('Assets', 'Packages', 'ProjectSettings')) {
    $source = Join-Path $sourceRoot "UnityProject\$directory"
    $target = Join-Path $project $directory
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    Copy-Item -Path (Join-Path $source '*') -Destination $target -Recurse -Force
}

if ($Action -eq 'Open') {
    Start-Process -FilePath $EditorPath -ArgumentList @('-projectPath', ('"' + $project + '"'))
    Write-Output "Opened project: $project"
    exit 0
}

if ($Action -eq 'Capture') {
    $playerPath = Join-Path $WindowsRoot 'Builds\Windows\FixedDuel.exe'
    if (-not (Test-Path -LiteralPath $playerPath)) { throw 'Build the Windows player before capturing previews.' }
    $preview = Join-Path $reports 'Preview'
    New-Item -ItemType Directory -Force -Path $preview | Out-Null
    $playerArgs = @('--capture-preview', '--capture-output', ('"' + $preview + '"'), '-screen-width', '1280', '-screen-height', '720', '-screen-fullscreen', '0', '-logFile', ('"' + (Join-Path $reports 'Player.log') + '"'))
    $player = Start-Process -FilePath $playerPath -ArgumentList $playerArgs -PassThru
    if (-not $player.WaitForExit(60000)) { $player.Kill(); throw 'Preview capture timed out after 60 seconds.' }
    if ($player.ExitCode -ne 0) { throw "Preview player failed with code $($player.ExitCode)." }
    $sourceReports = Join-Path $sourceRoot 'Reports'
    New-Item -ItemType Directory -Force -Path $sourceReports | Out-Null
    Copy-Item -Path (Join-Path $reports '*') -Destination $sourceReports -Recurse -Force
    Write-Output "Previews captured in $preview"
    exit 0
}

function Export-GeneratedFiles {
    # Preserve Unity GUIDs and settings; keep Library and build caches on Windows.
    foreach ($directory in @('Assets', 'Packages', 'ProjectSettings')) {
        Copy-Item -Path (Join-Path $project "$directory\*") -Destination (Join-Path $sourceRoot "UnityProject\$directory") -Recurse -Force
    }
    $sourceReports = Join-Path $sourceRoot 'Reports'
    New-Item -ItemType Directory -Force -Path $sourceReports | Out-Null
    Copy-Item -Path (Join-Path $reports '*') -Destination $sourceReports -Recurse -Force
}

$steps = if ($Action -eq 'Validate') { @('Prepare', 'EditMode', 'PlayMode', 'Build') } else { @($Action) }
foreach ($step in $steps) {
    $log = Join-Path $reports ($step + '.log')
    $arguments = @('-batchmode', '-projectPath', $project, '-logFile', $log)
    if ($step -eq 'Prepare') { $arguments += @('-nographics', '-quit', '-executeMethod', 'FixedDuel.Editor.ProjectBootstrap.PrepareProject') }
    if ($step -eq 'Build') { $arguments += @('-quit', '-buildTarget', 'Win64', '-executeMethod', 'FixedDuel.Editor.ProjectBootstrap.BuildWindows') }
    if ($step -eq 'EditMode' -or $step -eq 'PlayMode') {
        $newResults = Join-Path $reports ($step + '.xml')
        # Keep the last known-good report: a run that fails before producing results must not erase it.
        if (Test-Path -LiteralPath $newResults) {
            Move-Item -LiteralPath $newResults -Destination (Join-Path $reports ($step + '.previous.xml')) -Force
        }
        $arguments += @('-nographics', '-runTests', '-testPlatform', $step, '-testResults', (Join-Path $reports ($step + '.xml')))
    }
    Write-Output "Unity $step in $project"
    $quoted = $arguments | ForEach-Object { '"' + $_ + '"' }
    $process = Start-Process -FilePath $EditorPath -ArgumentList $quoted -Wait -PassThru
    $code = $process.ExitCode
    Export-GeneratedFiles
    Write-Output "Unity exit code: $code; log: $log"
    if ($code -ne 0) {
        if ($code -eq 198) {
            Write-Output 'Unity refused to start: no valid Editor license (exit 198). Sign in to Unity Hub to refresh it, then rerun this action.'
        }
        if (Test-Path -LiteralPath $log) {
            Select-String -LiteralPath $log -Pattern 'error CS\d+|Exception:|Unhandled log message' | Select-Object -First 8 | ForEach-Object { Write-Output $_.Line }
            Get-Content -LiteralPath $log -Tail 12
        }
        $failedResults = Join-Path $reports ($step + '.xml')
        if (Test-Path -LiteralPath $failedResults) {
            [xml]$failedXml = Get-Content -LiteralPath $failedResults
            foreach ($failure in $failedXml.SelectNodes('//test-case[@result="Failed"]')) {
                $message = $failure.SelectSingleNode('failure/message').InnerText
                Write-Output "$($failure.name): $message"
            }
        }
        exit $code
    }
    if ($step -eq 'EditMode' -or $step -eq 'PlayMode') {
        $resultsFile = Join-Path $reports ($step + '.xml')
        if (-not (Test-Path -LiteralPath $resultsFile)) { throw 'Unity returned without a test results file.' }
        [xml]$results = Get-Content -LiteralPath $resultsFile
        Write-Output "Tests: $($results.'test-run'.passed) passed, $($results.'test-run'.failed) failed"
        if ([int]$results.'test-run'.failed -gt 0) { exit 1 }
    }
}


