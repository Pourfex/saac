<#
.SYNOPSIS
  One-command local loop for Logigram 1 work (build -> viz -> analysis -> PsiStudio).

.DESCRIPTION
  Extensible step pipeline under saac/scripts. Default runs everything needed to scrub
  Casper5 video + Logigram State/Outcome (+ Spike42 Generateur gaze-hit streams) in PsiStudio
  with the Logigram layout. Unit tests are opt-in via -Tests.

  Add new steps in the script's $StepOrder / switch as stories grow (graph viz, node 3, CSV, ...).

.EXAMPLE
  .\scripts\Run-Logigram1.ps1

.EXAMPLE
  # Same loop, plus unit tests after Build
  .\scripts\Run-Logigram1.ps1 -Tests

.EXAMPLE
  # Code + viz only; reuse existing analysis store; open PsiStudio
  .\scripts\Run-Logigram1.ps1 -SkipAnalysis

.EXAMPLE
  # Recompute analysis + reopen (no rebuild)
  .\scripts\Run-Logigram1.ps1 -Steps Analysis,Open

.EXAMPLE
  # Nudge State/Outcome + gaze-hit timelines vs video (+1.5s), rebuild + reopen
  .\scripts\Run-Logigram1.ps1 -Steps Analysis,GazeHits,Open -ScrubDelaySec 1.5

.EXAMPLE
  # Delayed copy of VideoRemoteApp/FullScreen into a sibling PostProcess store (+1.5s), then reopen
  .\scripts\Run-Logigram1.ps1 -Steps DelayVideo,Open -VideoDelaySec 1.5

.EXAMPLE
  # Develop on default/.081, then validate the same logigram1.json on another PreTest
  .\scripts\Run-Logigram1.ps1 -Steps Analysis
  .\scripts\Run-Logigram1.ps1 -Steps Analysis -PreTest PreTest.054
#>
[CmdletBinding()]
param(
    # Pipeline steps. Use All (default) or a subset.
    [ValidateSet('All', 'Build', 'Test', 'Viz', 'Analysis', 'GazeHits', 'DelayVideo', 'Open')]
    [string[]]$Steps = @('All'),

    [string]$Configuration = 'Debug',
    [string]$Platform = 'x64',

    [string]$CasperPds = 'C:\Users\alexi\Documents\Dev\Ressources\Casper81\Casper5\Casper5.pds',
    [string]$Logigram1Config = '',
    [string]$PsiStudio = 'C:\Users\alexi\Documents\Dev\psi\Sources\Tools\PsiStudio\Microsoft.Psi.PsiStudio\bin\Release\net472\Microsoft.Psi.PsiStudio.exe',
    [string]$Layout = 'Logigram',

    # Optional PreTest / session for Analysis input+output, GazeHits Server, DelayVideo, and Open
    # (e.g. PreTest.054). Explicit non-.081 scopes session catalog + analysis sibling
    # (Casper5.<PreTest>.pds / .Logigram1Analysis.pds). Omitted / .081 / Decision B sole non-.081
    # without override stay unscoped Casper5.*. When omitted: prefer PreTest.081 if present in the
    # .pds, else the sole Server, else fail asking for -PreTest.
    [Alias('Session')]
    [string]$PreTest = '',

    # Signed seconds added to Logigram1.State / Logigram1.Outcome and Spike42.GazeHit OTs (video sync).
    [double]$ScrubDelaySec = 0,

    # Alias for -ScrubDelaySec (kept for the GazeHits-only workflow).
    [double]$GazeDelaySec = 0,

    # Signed seconds added to the PostProcess copy of VideoRemoteApp/FullScreen (DelayVideo step only).
    # Independent of -ScrubDelaySec; positive = video later on the timeline. DelayVideo is opt-in (not in All).
    [double]$VideoDelaySec = 0,

    # Opt-in: run unit tests after Build (not part of default All).
    [switch]$Tests,

    # Convenience skips (same as omitting from -Steps when using All).
    [switch]$SkipBuild,
    [switch]$SkipViz,
    [switch]$SkipAnalysis,
    [switch]$SkipGazeHits,
    [switch]$SkipOpen,

    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$saacRoot = Split-Path $PSScriptRoot -Parent
Set-Location $saacRoot

function Write-Step([string]$name) {
    Write-Host ""
    Write-Host "=== $name ===" -ForegroundColor Cyan
}

function Invoke-DotNet([string[]]$DotNetArgs) {
    & dotnet @DotNetArgs
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($DotNetArgs -join ' ') failed with exit $LASTEXITCODE"
    }
}

function Find-BuiltExe([string]$name) {
    $candidates = @(
        (Join-Path $saacRoot "build\bin\$name\$Platform\$Configuration\$name.exe"),
        (Join-Path $saacRoot "build\bin\$name\$Configuration\$name.exe")
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    throw "Built exe not found for $name. Looked under build\bin\$name\"
}

function Get-PsiStudioProcesses {
    # Avoid Get-Process -Name (dots/wildcards); match by ProcessName / path.
    Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $_.ProcessName -eq 'Microsoft.Psi.PsiStudio' -or
        $_.ProcessName -like '*PsiStudio*' -or
        ($_.Path -and $_.Path -like '*Microsoft.Psi.PsiStudio.exe')
    }
}

function Stop-PsiStudioIfRunning {
    $procs = @(Get-PsiStudioProcesses)
    if ($procs.Count -eq 0) { return }
    $ids = $procs.Id -join ', '
    Write-Host "Stopping PsiStudio so Visualizations.dll can rebuild (PID(s): $ids) ..."
    $procs | Stop-Process -Force -ErrorAction SilentlyContinue
    $deadline = (Get-Date).AddSeconds(15)
    do {
        Start-Sleep -Milliseconds 500
        $procs = @(Get-PsiStudioProcesses)
    } while ($procs.Count -gt 0 -and (Get-Date) -lt $deadline)
    if ($procs.Count -gt 0) {
        throw "PsiStudio still running after stop (PID(s): $($procs.Id -join ', ')). Close it manually and re-run."
    }
    # Extra beat so Windows releases DLL file locks.
    Start-Sleep -Seconds 2
}

# Resolve step list (default All = no tests; -Tests or -Steps Test adds them)
$order = @('Build', 'Test', 'Viz', 'Analysis', 'GazeHits', 'DelayVideo', 'Open')
if ($Steps -contains 'All') {
    $active = [System.Collections.Generic.List[string]]@('Build', 'Viz', 'Analysis', 'GazeHits', 'Open')
} else {
    $active = [System.Collections.Generic.List[string]]@($Steps | Select-Object -Unique)
}

if ($Tests -and -not ($active -contains 'Test')) {
    $buildIdx = $active.IndexOf('Build')
    if ($buildIdx -ge 0) {
        $active.Insert($buildIdx + 1, 'Test')
    } else {
        $active.Insert(0, 'Test')
    }
}

if ($SkipBuild) { [void]$active.Remove('Build') }
if ($SkipViz) { [void]$active.Remove('Viz') }
if ($SkipAnalysis) { [void]$active.Remove('Analysis') }
if ($SkipGazeHits) { [void]$active.Remove('GazeHits') }
if ($SkipOpen) { [void]$active.Remove('Open') }

$devRoot = Split-Path $saacRoot -Parent
$spikeDumpDir = Join-Path $devRoot 'Ressources\_analysis-out\_tmp-dump'
$casperDir = Split-Path $CasperPds -Parent
$pdsBase = [IO.Path]::GetFileNameWithoutExtension($CasperPds)
# Explicit non-.081 -PreTest isolates Analysis / GazeHits / PostProcess; default/.081 stays Casper5.*.
# (Decision B sole non-.081 without -PreTest does not scope — same rule as DelayedStreamCopyConsole.)
$preTestTrimmed = if ($PreTest) { $PreTest.Trim() } else { '' }
$artifactSuffix = if ($preTestTrimmed -and -not [string]::Equals($preTestTrimmed, 'PreTest.081', [StringComparison]::OrdinalIgnoreCase)) { ".$preTestTrimmed" } else { '' }
$sessionPds = Join-Path $casperDir ($pdsBase + $artifactSuffix + $(if ($artifactSuffix) { '.pds' } else { '' }))
# When scoped: Casper5.PreTest.023.pds; when default: reuse $CasperPds as-is.
if (-not $artifactSuffix) { $sessionPds = $CasperPds }
$analysisOutPds = Join-Path $casperDir ($pdsBase + $artifactSuffix + '.Logigram1Analysis.pds')
$gazeHitsOutRoot = Join-Path $casperDir ($pdsBase + $artifactSuffix + '.Spike42GazeHits')
$postProcessOutRoot = Join-Path $casperDir ($pdsBase + $artifactSuffix + '.PostProcess')
$videoDelayInvariant = $VideoDelaySec.ToString([cultureinfo]::InvariantCulture)

function Ensure-OpenLogigramPsiStudio {
    $launcher = $null
    try {
        $launcher = Find-BuiltExe 'OpenLogigramPsiStudio'
    } catch {
        Write-Host "Building OpenLogigramPsiStudio..."
        Invoke-DotNet @(
            'build', 'Applications\OpenLogigramPsiStudio\OpenLogigramPsiStudio.csproj',
            '-c', $Configuration, '-p:Platform=x64'
        )
        $launcher = Find-BuiltExe 'OpenLogigramPsiStudio'
    }
    return $launcher
}

function Write-PreTestSessionPds {
    param(
        [Parameter(Mandatory = $true)][string]$Pds,
        [Parameter(Mandatory = $true)][string]$OutPds,
        [string]$PreTestOverride = ''
    )
    $launcher = Ensure-OpenLogigramPsiStudio
    $args = @('--write-session-pds', $OutPds, '--casper', $Pds)
    if ($PreTestOverride) {
        $args += @('--pretest', $PreTestOverride)
    }
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $output = & $launcher @args 2>&1
    $exit = $LASTEXITCODE
    $ErrorActionPreference = $prevEap
    if ($exit -ne 0) {
        throw ("Failed to write session Dataset: " + (($output | Out-String).Trim()))
    }
    if (-not (Test-Path -LiteralPath $OutPds)) {
        throw "Session Dataset not written: $OutPds. Output: $($output | Out-String)"
    }
    Write-Host "Session Dataset: $OutPds"
}

function Resolve-CasperServerStoreRoot {
    param(
        [Parameter(Mandatory = $true)][string]$Pds,
        [string]$PreTestOverride = ''
    )
    $launcher = Ensure-OpenLogigramPsiStudio

    $resolveArgs = @('--resolve-server-root', '--casper', $Pds)
    if ($PreTestOverride) {
        $resolveArgs += @('--pretest', $PreTestOverride)
    }

    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $output = & $launcher @resolveArgs 2>&1
    $exit = $LASTEXITCODE
    $ErrorActionPreference = $prevEap

    if ($exit -ne 0) {
        $msg = ($output | Out-String).Trim()
        if (-not $msg) { $msg = "OpenLogigramPsiStudio --resolve-server-root exited $exit" }
        throw $msg
    }

    $pathLine = $output | Where-Object { $_ -is [string] -or $_.ToString() } | ForEach-Object { $_.ToString() } |
        Where-Object { $_ -and ($_ -notmatch '^(Exception|Error|InvalidOperation)') } |
        Select-Object -Last 1
    if (-not $pathLine) {
        throw "OpenLogigramPsiStudio --resolve-server-root returned no PreTest path. Output: $($output | Out-String)"
    }

    $resolved = $pathLine.Trim()
    if (-not (Test-Path -LiteralPath $resolved)) {
        throw "Casper Server / PreTest path not found: $resolved (from Dataset / -PreTest). No fallback to PreTest.081."
    }
    return $resolved
}

# One scrub offset for State/Outcome + GazeHits (-GazeDelaySec is an alias when ScrubDelaySec left at 0).
$effectiveScrubDelaySec = $ScrubDelaySec
if ($GazeDelaySec -ne 0 -and $ScrubDelaySec -eq 0) {
    $effectiveScrubDelaySec = $GazeDelaySec
}
elseif ($GazeDelaySec -ne 0 -and $ScrubDelaySec -ne 0 -and $GazeDelaySec -ne $ScrubDelaySec) {
    Write-Warning "Both -ScrubDelaySec ($ScrubDelaySec) and -GazeDelaySec ($GazeDelaySec) set; using ScrubDelaySec."
}
$scrubDelayInvariant = $effectiveScrubDelaySec.ToString([cultureinfo]::InvariantCulture)

if ($active.Count -eq 0) {
    throw "No steps left to run. Check -Steps / -Skip* flags."
}

Write-Host "Run-Logigram1 steps: $($active -join ' -> ')" -ForegroundColor Green

if (-not $Logigram1Config) {
    $Logigram1Config = Join-Path $saacRoot 'Applications\Logigram1Analysis\logigram1.json'
}

# Unlock Visualizations.dll before Test/Viz copy (PsiStudio holds those files open).
if ($active -contains 'Test' -or $active -contains 'Viz') {
    Stop-PsiStudioIfRunning
}

foreach ($step in $order) {
    if (-not ($active -contains $step)) { continue }

    switch ($step) {
        'Build' {
            Write-Step 'Build (Logigram1 + Logic + Analysis + launcher)'
            Invoke-DotNet @(
                'build', 'Components\Logigram1\Logigram1.csproj',
                '-c', $Configuration, '-p:Platform=x64'
            )
            Invoke-DotNet @(
                'build', 'Components\Logigram1.Logic\Logigram1.Logic.csproj',
                '-c', $Configuration, '-p:Platform=x64'
            )
            Invoke-DotNet @(
                'build', 'Applications\Logigram1Analysis\Logigram1Analysis.csproj',
                '-c', $Configuration, '-p:Platform=x64'
            )
            Invoke-DotNet @(
                'build', 'Applications\OpenLogigramPsiStudio\OpenLogigramPsiStudio.csproj',
                '-c', $Configuration, '-p:Platform=x64'
            )
            Invoke-DotNet @(
                'build', 'Applications\DelayedStreamCopy\DelayedStreamCopy.csproj',
                '-c', $Configuration, '-p:Platform=x64'
            )
        }

        'Test' {
            Write-Step 'Test (Logic + Analysis + contracts + Visualizations)'
            Invoke-DotNet @(
                'test', 'UnitTests\Logigram1.Logic.Tests\Logigram1.Logic.Tests.csproj',
                '-c', $Configuration, '-p:Platform=x64', '--no-restore'
            )
            Invoke-DotNet @(
                'test', 'UnitTests\Logigram1Analysis.Tests\Logigram1Analysis.Tests.csproj',
                '-c', $Configuration, '-p:Platform=x64', '--no-restore'
            )
            Invoke-DotNet @(
                'test', 'UnitTests\Logigram1.Tests\Logigram1.Tests.csproj',
                '-c', $Configuration, '-p:Platform=x64', '--no-restore'
            )
            Invoke-DotNet @(
                'test', 'UnitTests\DelayedStreamCopy.Tests\DelayedStreamCopy.Tests.csproj',
                '-c', $Configuration, '-p:Platform=x64', '--no-restore'
            )
            Invoke-DotNet @(
                'test', 'UnitTests\OpenLogigramPsiStudio.Tests\OpenLogigramPsiStudio.Tests.csproj',
                '-c', $Configuration, '-p:Platform=x64', '--no-restore'
            )
            try {
                Invoke-DotNet @(
                    'test', 'UnitTests\Visualizations.Tests\Visualizations.Tests.csproj',
                    '-c', $Configuration, '-p:Platform=x64', '--no-restore'
                )
            } catch {
                Write-Warning "Visualizations.Tests failed (often PsiStudio DLL lock). Quit PsiStudio and re-run, or use -Steps Viz first. $_"
            }
        }

        'Viz' {
            Write-Step 'Viz (rebuild Visualizations.dll for PsiStudio Additional Assemblies)'
            Stop-PsiStudioIfRunning
            Invoke-DotNet @(
                'build', 'Components\Visualizations\Visualizations.csproj',
                '-c', $Configuration, '-p:Platform=x64'
            )
            Write-Host "Plugin output: build\bin\Components\Visualizations\$Platform\$Configuration\net48\Visualizations.dll"
        }

        'Analysis' {
            Write-Step 'Analysis (re-run Logigram1Analysis -> sibling *.Logigram1Analysis.pds)'
            if (-not (Test-Path $Logigram1Config)) {
                throw "Config not found: $Logigram1Config"
            }
            if ($artifactSuffix) {
                Write-PreTestSessionPds -Pds $CasperPds -OutPds $sessionPds -PreTestOverride $PreTest
            }
            $analysisExe = Find-BuiltExe 'Logigram1Analysis'
            Write-Host "Exe: $analysisExe"
            Write-Host "Config: $Logigram1Config"
            Write-Host "Store: $sessionPds"
            Write-Host "Output: $analysisOutPds"
            if ($PreTest) { Write-Host "PreTest: $PreTest" }
            Write-Host "ScrubDelaySec: $scrubDelayInvariant (State/Outcome OT shift)"
            $analysisArgs = @(
                '--config', $Logigram1Config,
                '--store', $sessionPds,
                '--output-path', $analysisOutPds,
                '--scrub-delay-sec', $scrubDelayInvariant
            )
            & $analysisExe @analysisArgs
            if ($LASTEXITCODE -ne 0) {
                throw "Logigram1Analysis exited $LASTEXITCODE"
            }
        }

        'GazeHits' {
            Write-Step 'GazeHits (Spike42 sphere-raycast Generateur hits -> scrub streams)'
            $csproj = Join-Path $spikeDumpDir 'Spike42GazeHits.csproj'
            if (-not (Test-Path $csproj)) {
                throw "Spike42GazeHits.csproj not found: $csproj"
            }
            $casperServerPath = Resolve-CasperServerStoreRoot -Pds $CasperPds -PreTestOverride $PreTest
            Invoke-DotNet @(
                'build', $csproj,
                '-c', 'Release'
            )
            $gazeExe = Join-Path $spikeDumpDir 'bin\Release\net48\Spike42GazeHits.exe'
            if (-not (Test-Path $gazeExe)) {
                throw "Spike42GazeHits.exe not found after build: $gazeExe"
            }
            Write-Host "Exe: $gazeExe"
            Write-Host "Server (resolved PreTest): $casperServerPath"
            if ($PreTest) { Write-Host "PreTest override: $PreTest" }
            Write-Host "Out: $gazeHitsOutRoot"
            Write-Host "ScrubDelaySec: $scrubDelayInvariant (Spike42.GazeHit OT = raw + delay)"
            & $gazeExe `
                '--store-name' 'Server' `
                '--store-path' $casperServerPath `
                '--out-root' $gazeHitsOutRoot `
                '--delay-sec' $scrubDelayInvariant
            if ($LASTEXITCODE -ne 0) {
                throw "Spike42GazeHits exited $LASTEXITCODE"
            }
        }

        'DelayVideo' {
            Write-Step 'DelayVideo (VideoRemoteApp/FullScreen -> sibling PostProcess store, OT = raw + VideoDelaySec)'
            Invoke-DotNet @(
                'build', 'Applications\DelayedStreamCopy\DelayedStreamCopy.csproj',
                '-c', $Configuration, '-p:Platform=x64'
            )
            $delayExe = Find-BuiltExe 'DelayedStreamCopy'
            Write-Host "Exe: $delayExe"
            Write-Host "Casper: $CasperPds (input, never modified)"
            if ($PreTest) { Write-Host "PreTest: $PreTest" }
            Write-Host "Out: $postProcessOutRoot (store PostProcess)"
            Write-Host "VideoDelaySec: $videoDelayInvariant (PostProcess/FullScreen OT = raw + delay)"
            $delayArgs = @(
                '--casper', $CasperPds,
                '--out-root', $postProcessOutRoot,
                '--delay-sec', $videoDelayInvariant
            )
            if ($PreTest) {
                $delayArgs += @('--pretest', $PreTest)
            }
            & $delayExe @delayArgs
            if ($LASTEXITCODE -ne 0) {
                throw "DelayedStreamCopy exited $LASTEXITCODE"
            }
        }

        'Open' {
            Write-Step 'Open (combined Casper + analysis [+ GazeHits] [+ PostProcess] Dataset -> PsiStudio / Logigram layout)'
            $launcher = Ensure-OpenLogigramPsiStudio
            # Ensure launcher is current even if Build was skipped
            if (-not ($active -contains 'Build')) {
                Invoke-DotNet @(
                    'build', 'Applications\OpenLogigramPsiStudio\OpenLogigramPsiStudio.csproj',
                    '-c', $Configuration, '-p:Platform=x64'
                )
                $launcher = Find-BuiltExe 'OpenLogigramPsiStudio'
            }
            $argList = @(
                '--casper', $CasperPds,
                '--psi-studio', $PsiStudio,
                '--layout', $Layout,
                '--analysis', $analysisOutPds,
                '--gaze-hits', $gazeHitsOutRoot,
                '--post-process', $postProcessOutRoot
            )
            if ($PreTest) {
                $argList += @('--pretest', $PreTest)
            }
            if ($NoLaunch) { $argList += '--no-launch' }
            & $launcher @argList
            if ($LASTEXITCODE -ne 0) {
                throw "OpenLogigramPsiStudio exited $LASTEXITCODE"
            }
        }
    }
}

Write-Host ""
Write-Host "Run-Logigram1 finished: $($active -join ' -> ')" -ForegroundColor Green
