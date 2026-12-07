# Thin wrapper — prefer Run-Logigram1.ps1 for the full loop.
# Equivalent to: .\scripts\Run-Logigram1.ps1 -Steps Open
# Forwards -PreTest / -Session so non-.081 Open matches the full script.

param(
    [string]$CasperPds = 'C:\Users\alexi\Documents\Dev\Ressources\Casper81\Casper5\Casper5.pds',
    [string]$PsiStudio = 'C:\Users\alexi\Documents\Dev\psi\Sources\Tools\PsiStudio\Microsoft.Psi.PsiStudio\bin\Release\net472\Microsoft.Psi.PsiStudio.exe',
    [string]$Layout = 'Logigram',
    [Alias('Session')]
    [string]$PreTest = '',
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$runParams = @{
    Steps = 'Open'
    CasperPds = $CasperPds
    PsiStudio = $PsiStudio
    Layout = $Layout
    SkipBuild = $false
    NoLaunch = $NoLaunch
}
if ($PreTest) {
    $runParams.PreTest = $PreTest
}

& (Join-Path $PSScriptRoot 'Run-Logigram1.ps1') @runParams
# Analysis / GazeHits / PostProcess paths are resolved by Run-Logigram1 Open
# (scoped when -PreTest is an explicit non-.081 value).
exit $LASTEXITCODE
