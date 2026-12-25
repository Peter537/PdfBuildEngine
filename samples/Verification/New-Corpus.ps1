param(
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9][a-z0-9-]{0,60}$')][string]$RunName,
    [Parameter(Mandatory)][string]$BodyFont,
    [Parameter(Mandatory)][string]$DisplayFont,
    [Parameter(Mandatory)][string]$ItalicFont,
    [Parameter(Mandatory)][string]$IdentifierFont,
    [ValidateSet('Local', 'Candidate')][string]$PackageMode = 'Local',
    [string]$CandidatePackage,
    [ValidatePattern('^[0-9a-f]{64}$')][string]$CandidateSha256,
    [ValidatePattern('^[0-9a-f]{40}$')][string]$SourceCommit
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'VerificationHost.ps1')
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).ProviderPath
$body = (Resolve-Path -LiteralPath $BodyFont).ProviderPath
$display = (Resolve-Path -LiteralPath $DisplayFont).ProviderPath
$italic = (Resolve-Path -LiteralPath $ItalicFont).ProviderPath
$identifier = (Resolve-Path -LiteralPath $IdentifierFont).ProviderPath
$galleryFont = (Resolve-Path -LiteralPath (Join-Path $repo 'samples/PdfBuildEngine.Samples/Assets/LiberationSans-Regular.ttf')).ProviderPath
$candidateArgs = @()
$packageArgs = @{ PackageMode = $PackageMode }
if ($PackageMode -eq 'Candidate') {
    if (-not ($CandidatePackage -and $CandidateSha256 -and $SourceCommit)) {
        throw 'Candidate mode requires a package path, independent SHA-256 and full source commit.'
    }
    $packageArgs.CandidatePackage = (Resolve-Path -LiteralPath $CandidatePackage).ProviderPath
    $packageArgs.CandidateSha256 = $CandidateSha256
    $packageArgs.SourceCommit = $SourceCommit
    $candidateArgs = @('--candidate-package', $packageArgs.CandidatePackage, '--candidate-sha256', $CandidateSha256,
        '--source-commit', $SourceCommit)
}
elseif ($CandidatePackage -or $CandidateSha256 -or $SourceCommit) {
    throw 'Select Candidate mode to supply a package, digest or source commit.'
}
$run = Join-Path (Join-Path $PSScriptRoot 'bin/Release') $RunName
if (Test-Path -LiteralPath $run) {
    throw 'Supply a new verification run name.'
}

function Invoke-Sample([string]$project, [string[]]$arguments) {
    Invoke-VerificationCommand dotnet (@('run', '--project', $project, '-c', 'Release', '--no-build', '--') +
        $arguments + '--evidence')
}

New-Item -ItemType Directory -Path $run | Out-Null
Set-Content -LiteralPath (Join-Path $run '.corpus-run') -Value 'generated-fixtures-with-package' -Encoding ascii
$corpus = Join-Path $PSScriptRoot 'corpus.py'
Invoke-VerificationCommand python (@('-B', $corpus, 'freeze', $run, '--fonts', $body, $display, $italic, $identifier) +
    $candidateArgs)
$runId = (Get-Content -Raw -LiteralPath (Join-Path $run 'gate-inputs.json') | ConvertFrom-Json).runId
Push-Location -LiteralPath $repo
try {
    $stress = 'samples/PdfBuildEngine.StressSamples'
    Invoke-Sample $stress @((Join-Path $run 'checks'), $body, $display, '--checks', '--proof-fonts', $italic, $identifier)
    Invoke-Sample $stress @((Join-Path $run 'supplemental'), $body, $display, '--checks', 'type-lost-property-register')
    Invoke-Sample $stress @((Join-Path $run 'default'), $body, $display)
    Invoke-Sample $stress @((Join-Path $run 'campaign'), $body, $display, '--campaign')

    $public = Join-Path $run 'public'
    $standalone = Join-Path $run 'standalone'
    New-Item -ItemType Directory -Path $public | Out-Null
    New-Item -ItemType Directory -Path $standalone | Out-Null
    foreach ($version in @('17', '20')) {
        $versionOption = @()
        if ($version -eq '20') {
            $versionOption += '--pdf20'
        }
        foreach ($mode in @('fixed', 'flow', 'media')) {
            $options = @((Join-Path $public "$mode-pdf$version.pdf"), '--demo-font')
            if ($mode -ne 'fixed') {
                $options += "--$mode"
            }
            $options += $versionOption
            Invoke-Sample 'samples/PdfBuildEngine.Samples' $options
        }
        $options = @($body, (Join-Path $public "getting-started-pdf$version.pdf")) + $versionOption + @('--legacy-fixture')
        Invoke-Sample 'samples/PdfBuildEngine.GettingStarted' $options
        $options = @($display, (Join-Path $standalone "getting-started-pdf$version.pdf")) + $versionOption + @('--legacy-fixture')
        Invoke-Sample 'samples/PdfBuildEngine.GettingStarted' $options
        Invoke-Sample 'samples/PdfBuildEngine.GettingStarted' (@($galleryFont, (Join-Path $public "intro-letter-pdf$version.pdf")) + $versionOption)
        foreach ($sample in @('invoice', 'receipt', 'shipping-label', 'annual-report', 'field-manual',
                'photo-inspection', 'catalogue', 'event-programme', 'landscape-schedule')) {
            $options = @((Join-Path $public "$sample-pdf$version.pdf"), $galleryFont, '--sample', $sample) + $versionOption
            Invoke-Sample 'samples/PdfBuildEngine.Samples' $options
        }
        $options = @((Join-Path $public "photo-caption-fault-pdf$version.pdf"), $galleryFont,
            '--sample', 'photo-inspection') + $versionOption + @('--caption-control')
        Invoke-Sample 'samples/PdfBuildEngine.Samples' $options
    }

    Invoke-VerificationCommand python @('-B', $corpus, 'enroll', $run)
    Assert-VerificationPathState $verificationPathBaseline
    try {
        & (Join-Path $PSScriptRoot 'Test-LocalPackage.ps1') -OutputDirectory $public -BodyFont $body -DisplayFont $display -RunId $runId @packageArgs
    }
    finally { Assert-VerificationPathState $verificationPathBaseline }

    Invoke-Sample $stress @((Join-Path $run 'organisation'), $body, $display, '--organisations')
    Invoke-VerificationCommand python @('-B', $corpus, 'seal', $run)
}
finally {
    Pop-Location
}
