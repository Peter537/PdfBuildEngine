param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$BodyFont,
    [Parameter(Mandatory)][string]$DisplayFont,
    [ValidatePattern('^[0-9a-f]{32}$')][string]$RunId,
    [ValidateSet('Local', 'Candidate')][string]$PackageMode = 'Local',
    [string]$CandidatePackage,
    [ValidatePattern('^[0-9a-f]{64}$')][string]$CandidateSha256,
    [ValidatePattern('^[0-9a-f]{40}$')][string]$SourceCommit
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'VerificationHost.ps1')
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).ProviderPath
$output = (Resolve-Path -LiteralPath $OutputDirectory).ProviderPath
$body = (Resolve-Path -LiteralPath $BodyFont).ProviderPath
$display = (Resolve-Path -LiteralPath $DisplayFont).ProviderPath
$scratch = Join-Path $output ('.pkg-' + [Guid]::NewGuid().ToString('N'))
$build = Join-Path $repo 'src/PdfBuildEngine/bin/Release'
$packageName = 'PdfBuildEngine.0.1.0.nupkg'
$package = Join-Path $build 'PdfBuildEngine.0.1.0.nupkg'
$repositoryUrl = 'https://github.com/Peter537/PdfBuildEngine'
$feed = Join-Path $scratch 'feed'
if ($PackageMode -eq 'Candidate') {
    if (-not ($CandidatePackage -and $CandidateSha256 -and $SourceCommit)) {
        throw 'Candidate mode requires a package path, independent SHA-256 and full source commit.'
    }
    $package = (Resolve-Path -LiteralPath $CandidatePackage).ProviderPath
}
elseif ($CandidatePackage -or $CandidateSha256 -or $SourceCommit) {
    throw 'Select Candidate mode to supply a package, digest or source commit.'
}
$releaseAssembly = Join-Path $build 'net10.0/PdfBuildEngine.dll'
$pdb = Join-Path $build 'net10.0/PdfBuildEngine.pdb'

function Invoke-Dotnet([string[]]$arguments) {
    Invoke-VerificationCommand dotnet $arguments
}

function Invoke-DocumentedExample($definition) {
    $name = $definition.Name
    $projectRoot = Join-Path $scratch $name
    $exampleCache = Join-Path $scratch "$name-cache"
    $guidePath = Join-Path $repo $definition.Guide
    $guide = Get-Content -LiteralPath $guidePath -Raw
    $snippet = [regex]::Matches($guide, '(?s)```csharp\r?\n(.+?)\r?\n```')
    if ($snippet.Count -ne 1) { throw "Expected one complete C# program in $guidePath." }
    $new = @('new', 'console', '-f', 'net10.0', '--no-restore', '-o', $name)
    $add = @('package', 'add', 'PdfBuildEngine', '--version', '0.1.0', '--no-restore')
    $commands = @(('dotnet ' + ($new -join ' ')), ('dotnet ' + ($add -join ' ')))
    Push-Location -LiteralPath $scratch
    try { Invoke-Dotnet $new | Out-Host }
    finally { Pop-Location }

    $code = Join-Path $projectRoot 'Program.cs'
    Set-Content -LiteralPath $code -Value $snippet[0].Groups[1].Value -Encoding utf8NoBOM -NoNewline
    Copy-Item -LiteralPath $font -Destination (Join-Path $projectRoot $definition.Font)
    $rejections = @()
    $snapshots = @{}
    Push-Location -LiteralPath $projectRoot
    try {
        Invoke-Dotnet $add | Out-Host
        $env:NUGET_PACKAGES = $exampleCache
        Invoke-Dotnet @('restore', '--source', $feed) | Out-Host
        $commands += 'dotnet restore --source <local-package-directory>'
        $assets = Get-Content -LiteralPath 'obj/project.assets.json' -Raw | ConvertFrom-Json -AsHashtable
        if ($assets.libraries.Count -ne 1 -or $assets.libraries['PdfBuildEngine/0.1.0'].type -cne 'package' -or
            $assets.packageFolders.Count -ne 1 -or $assets.project.restore.sources.Count -ne 1 -or
            [IO.Path]::TrimEndingDirectorySeparator(@($assets.packageFolders.Keys)[0]) -ne $exampleCache -or
            [IO.Path]::TrimEndingDirectorySeparator(@($assets.project.restore.sources.Keys)[0]) -ne $feed) {
            throw "Unexpected restore inputs for $name."
        }
        foreach ($edition in @(17, 20)) {
            $run = @('run', '--no-restore', '--', $definition.Font, $definition.Output[$edition])
            if ($edition -eq 20) { $run += '--pdf20' }
            $commands += 'dotnet ' + ($run -join ' ')
            $message = Invoke-Dotnet $run
            if ($definition.Replay) {
                $observed = $message | ConvertFrom-Json -AsHashtable
                $observed['version'] = if ($edition -eq 17) { '1.7' } else { '2.0' }
                $rejections += $observed
                $editionOutput = $definition.Output[$edition]
                $kinds = @{ 'template.json' = 'template'; 'data.json' = 'templateData';
                    'document.json' = 'document'; 'reproduction.json' = 'reproduction' }
                $expectedFiles = @($kinds.Keys) + @('recorded.pdf', 'replayed.pdf')
                $actualFiles = (Get-ChildItem -LiteralPath $editionOutput -Force).Name
                if (Compare-Object $expectedFiles $actualFiles -CaseSensitive) {
                    throw 'The recipe emitted an unexpected file or omitted a required snapshot or PDF.'
                }
                $snapshots[$observed.version] = @{}
                foreach ($filename in $kinds.Keys) {
                    $snapshot = Join-Path $editionOutput $filename
                    $saved = Get-Content -LiteralPath $snapshot -Raw | ConvertFrom-Json
                    if ($saved.schemaVersion -ne 1 -or $saved.kind -cne $kinds[$filename]) {
                        throw "Wrong archive schema or kind at $snapshot."
                    }
                    $snapshots[$observed.version][$filename] = @{
                        schemaVersion = $saved.schemaVersion
                        kind = $saved.kind
                        sha256 = (Get-FileHash -LiteralPath $snapshot).Hash.ToLowerInvariant()
                    }
                }
            }
            else { $message | Out-Host }
        }
    }
    finally { Pop-Location }

    foreach ($command in $commands) {
        if (-not $guide.Contains($command)) { throw "Undocumented command for $name`: $command" }
    }
    $assembly = Join-Path $projectRoot "bin/Debug/net10.0/$name.dll"
    $examplePackage = Join-Path $exampleCache 'pdfbuildengine/0.1.0/pdfbuildengine.0.1.0.nupkg'
    if ((Get-FileHash -LiteralPath $examplePackage).Hash -cne $packageHash -or
        (Get-FileHash -LiteralPath (Join-Path $projectRoot 'bin/Debug/net10.0/PdfBuildEngine.dll')).Hash -cne $assemblyHash) {
        throw "$name ran with a different package or library."
    }
    $proof = @{
        guideSha256 = (Get-FileHash -LiteralPath $guidePath).Hash.ToLowerInvariant()
        compiledSourceSha256 = (Get-FileHash -LiteralPath $code).Hash.ToLowerInvariant()
        fontSha256 = (Get-FileHash -LiteralPath $font).Hash.ToLowerInvariant()
        assemblySha256 = (Get-FileHash -LiteralPath $assembly).Hash.ToLowerInvariant()
        librarySha256 = $assemblyHash.ToLowerInvariant()
        packageSha256 = (Get-FileHash -LiteralPath $examplePackage).Hash.ToLowerInvariant()
        commands = $commands
    }
    if ($definition.Replay) {
        $proof.rejections = $rejections
        $proof.snapshots = $snapshots
    }
    return @{ Assembly = $assembly; Root = $projectRoot; Proof = $proof }
}

$ownsScratch = $false
$isolation = @{
    DOTNET_CLI_HOME = (Join-Path $scratch 'dotnet-cli')
    DOTNET_GENERATE_ASPNET_CERTIFICATE = '0'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    DOTNET_CLI_TELEMETRY_OPTOUT = 'true'
    DOTNET_NOLOGO = 'true'
}
$previousEnvironment = @{}
Push-Location -LiteralPath $repo
try {
    New-Item -ItemType Directory -Path $scratch | Out-Null
    $ownsScratch = $true
    foreach ($name in $isolation.Keys) {
        $previousEnvironment[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $isolation[$name])
    }
    $assemblyHash = (Get-FileHash -LiteralPath $releaseAssembly).Hash
    if ($PackageMode -eq 'Local') {
        Invoke-Dotnet @('pack', 'src/PdfBuildEngine/PdfBuildEngine.csproj', '-c', 'Release', '--no-build')
    }
    $api = Join-Path $repo 'docs/api-0.1.0.txt'
    $packageStream = [IO.File]::OpenRead($package)
    $archive = $null
    try {
        $packageHash = (Get-FileHash -InputStream $packageStream).Hash
        if ($PackageMode -eq 'Candidate' -and $packageHash.ToLowerInvariant() -cne $CandidateSha256) {
            throw 'The supplied candidate SHA-256 differs from the expected digest.'
        }
        $packageStream.Position = 0
        $archive = [IO.Compression.ZipArchive]::new($packageStream, [IO.Compression.ZipArchiveMode]::Read, $true)
        $paths = $archive.Entries.FullName
        $expected = @('[Content_Types].xml', '_rels/.rels', 'PdfBuildEngine.nuspec', 'LICENSE', 'README.md',
            'docs/api-0.1.0.txt', 'docs/getting-started.md', 'docs/usage.md', 'docs/persistence.md', 'docs/record-and-replay.md', 'docs/verification.md',
            'docs/reference/README.md', 'docs/reference/composition.md', 'docs/reference/persistence.md',
            'docs/reference/rendering.md',
            'lib/net10.0/PdfBuildEngine.dll', 'lib/net10.0/PdfBuildEngine.xml')
        $properties = @($paths | Where-Object { $_ -match '^package/services/metadata/core-properties/(?:nuget|[0-9a-f]{32})\.psmdcp$' })
        if ($properties.Count -ne 1 -or (Compare-Object ($expected + $properties) $paths -CaseSensitive)) {
            throw 'The local package contains unexpected files or omits intended ones.'
        }
        $library = $archive.GetEntry('lib/net10.0/PdfBuildEngine.dll').Open()
        try {
            if ((Get-FileHash -InputStream $library).Hash -cne $assemblyHash) {
                throw 'The package library differs from the Release assembly.'
            }
        }
        finally {
            $library.Dispose()
        }
        foreach ($document in @($expected | Where-Object { $_ -like 'docs/*' -or $_ -in @('README.md', 'LICENSE') })) {
            $content = $archive.GetEntry($document).Open()
            try {
                if ((Get-FileHash -InputStream $content).Hash -cne (Get-FileHash -LiteralPath (Join-Path $repo $document)).Hash) {
                    throw "Packaged documentation differs from the checkout at $document."
                }
            }
            finally {
                $content.Dispose()
            }
        }
        $reader = [System.IO.StreamReader]::new($archive.GetEntry('PdfBuildEngine.nuspec').Open())
        try {
            $metadata = ([xml]$reader.ReadToEnd()).package.metadata
            if ($metadata.id -cne 'PdfBuildEngine' -or $metadata.version -cne '0.1.0' -or
                $metadata.authors -cne 'Peter537' -or $metadata.license.type -cne 'expression' -or
                $metadata.license.InnerText -cne 'MIT' -or $metadata.readme -cne 'README.md' -or
                @($metadata.dependencies.group).Count -ne 1 -or
                $metadata.dependencies.group.targetFramework -cne 'net10.0' -or $metadata.dependencies.SelectSingleNode('.//*[local-name()="dependency"]')) {
                throw 'The package identity, license or dependency graph differs from its release contract.'
            }
            if ($PackageMode -eq 'Candidate') {
                if (@($metadata.repository).Count -ne 1 -or $metadata.repository.type -cne 'git' -or
                    $metadata.repository.url -cne $repositoryUrl -or $metadata.repository.commit -cne $SourceCommit) {
                    throw 'The candidate repository metadata differs from the expected Git URL or source commit.'
                }
            }
            elseif ($metadata.repository) {
                throw 'A local worktree package must omit repository metadata.'
            }
        }
        finally {
            $reader.Dispose()
        }
        $reader = [System.IO.StreamReader]::new($archive.GetEntry('lib/net10.0/PdfBuildEngine.xml').Open())
        try {
            $docs = [xml]$reader.ReadToEnd()
            if ($docs.doc.assembly.name -cne 'PdfBuildEngine' -or $docs.doc.members.member.Count -lt 100) {
                throw 'The package XML reference is incomplete.'
            }
        }
        finally {
            $reader.Dispose()
        }
    }
    finally {
        if ($archive) { $archive.Dispose() }
        $packageStream.Dispose()
    }

    New-Item -ItemType Directory -Path $feed | Out-Null
    $feedPackage = Join-Path $feed $packageName
    Copy-Item -LiteralPath $package -Destination $feedPackage
    if ((Get-FileHash -LiteralPath $feedPackage).Hash -cne $packageHash) {
        throw 'The package changed while copying it into the isolated feed.'
    }

    $project = Join-Path $scratch 'Consumer.csproj'
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <DisableImplicitLibraryPacksFolder>true</DisableImplicitLibraryPacksFolder>
    <NuGetAudit>false</NuGetAudit>
    <UseSharedCompilation>false</UseSharedCompilation>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="PdfBuildEngine" Version="[0.1.0]" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath $project -Encoding utf8
    $config = Join-Path $scratch 'NuGet.Config'
    @'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources><clear /></packageSources>
  <fallbackPackageFolders><clear /></fallbackPackageFolders>
</configuration>
'@ | Set-Content -LiteralPath $config -Encoding utf8
    foreach ($source in @('PackageConsumer.cs', 'PackageReleaseExamples.cs', 'BrowserExpectation.cs')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $source) -Destination $scratch
    }
    foreach ($source in @('PdfInspector.cs', 'TagInspector.cs')) {
        Copy-Item -LiteralPath (Join-Path $repo "tests/PdfBuildEngine.Tests/$source") -Destination $scratch
    }
    $pixelFile = Join-Path $scratch 'supplied-markers.rgb'
    [IO.File]::WriteAllBytes($pixelFile, [byte[]](43, 109, 199, 234, 173, 64, 20, 118, 95, 147, 63, 117))

    $cache = Join-Path $scratch 'packages'
    Invoke-Dotnet @('restore', $project, '--configfile', $config, '--packages', $cache, '--source', $feed,
        '--disable-build-servers', '-p:ImportDirectoryBuildProps=false')
    $resolved = Get-Content -LiteralPath (Join-Path $scratch 'obj/project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
    if ($resolved.libraries.Count -ne 1 -or $resolved.libraries['PdfBuildEngine/0.1.0'].type -cne 'package' -or
        $resolved.packageFolders.Count -ne 1 -or $resolved.project.restore.sources.Count -ne 1 -or
        [IO.Path]::TrimEndingDirectorySeparator(@($resolved.packageFolders.Keys)[0]) -ne $cache -or
        [IO.Path]::TrimEndingDirectorySeparator(@($resolved.project.restore.sources.Keys)[0]) -ne $feed) {
        throw 'Restore used a package, source or cache outside the local consumer contract.'
    }
    $restored = Join-Path $cache 'pdfbuildengine/0.1.0/pdfbuildengine.0.1.0.nupkg'
    $restoredHash = (Get-FileHash -LiteralPath $restored).Hash
    if ($restoredHash -cne $packageHash) {
        throw 'The restored archive differs from the packed bytes.'
    }
    Invoke-Dotnet @('build', $project, '-c', 'Release', '--no-restore', '--disable-build-servers',
        '-p:ImportDirectoryBuildProps=false')
    $consumerAssembly = Join-Path $scratch 'bin/Release/net10.0/PdfBuildEngine.dll'
    if ((Get-FileHash -LiteralPath $consumerAssembly).Hash -cne $assemblyHash) {
        throw 'The isolated consumer library differs from the Release assembly.'
    }
    $executable = Join-Path $scratch 'bin/Release/net10.0/Consumer.dll'
    $staged = Join-Path $scratch 'output'
    New-Item -ItemType Directory -Path $staged | Out-Null
    $exampleEnvironment = @{
        ImportDirectoryBuildProps = 'false'
        UseSharedCompilation = 'false'
        DisableImplicitLibraryPacksFolder = 'true'
        NuGetAudit = 'false'
        NUGET_PACKAGES = $cache
    }
    foreach ($name in $exampleEnvironment.Keys) {
        $previousEnvironment[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $exampleEnvironment[$name])
    }
    $examples = Join-Path $repo 'samples/PdfBuildEngine.Samples/Assets'
    $font = Join-Path $examples 'LiberationSans-Regular.ttf'
    $photo = Join-Path $examples 'upper-housing.jpg'
    $tutorial = Invoke-DocumentedExample @{
        Name = 'FirstPdf'; Guide = 'docs/getting-started.md'; Font = 'letter-font.ttf'
        Output = @{ 17 = 'welcome-pdf17.pdf'; 20 = 'welcome-pdf20.pdf' }
    }
    $recipe = Invoke-DocumentedExample @{
        Name = 'WorkshopReport'; Guide = 'docs/record-and-replay.md'; Font = 'recipe-font.ttf'; Replay = $true
        Output = @{ 17 = 'pdf17'; 20 = 'pdf20' }
    }
    Invoke-Dotnet @($executable, $body, $display, $pixelFile, $staged, $pdb, $api,
        $tutorial.Assembly, $tutorial.Root, $font, $photo, $recipe.Root)
    $consumer = Get-Content -Raw -LiteralPath (Join-Path $staged 'consumer-results.json') | ConvertFrom-Json
    if ($consumer.loadedLibrarySha256 -cne $assemblyHash -or
        (Get-FileHash -LiteralPath $consumerAssembly).Hash -cne $assemblyHash -or
        (Get-FileHash -LiteralPath $package).Hash -cne $packageHash -or
        (Get-FileHash -LiteralPath $restored).Hash -cne $restoredHash) {
        throw 'The packaged, restored or loaded bytes differ from the inspected inputs.'
    }
    $files = foreach ($case in @('package-consumer', 'package-settlement', 'package-settlement-sign-fault',
            'package-exposure-audit', 'package-exposure-alpha-control',
            'package-tutorial', 'package-localized-photo', 'package-localized-photo-alpha-control',
            'package-workshop-recorded', 'package-workshop-replayed')) {
        foreach ($edition in @(17, 20)) { "$case-pdf$edition.pdf" }
    }
    if (@($consumer.outputs).Count -ne $files.Count -or
        (Compare-Object $files $consumer.outputs.file -CaseSensitive)) {
        throw 'The isolated consumer returned incomplete or unexpected edition identities.'
    }
    $outputs = foreach ($result in $consumer.outputs) {
        $pdf = Join-Path $staged $result.file
        $sidecar = "$pdf.json"
        if ((Get-Item -LiteralPath $pdf).Length -ne $result.bytes -or
            (Get-FileHash -LiteralPath $pdf).Hash -cne $result.sha256 -or
            (Get-FileHash -LiteralPath $sidecar).Hash -cne $result.sidecarSha256) {
            throw 'An isolated consumer result differs from the completed render.'
        }
        @{
            file = $result.file
            bytes = $result.bytes
            sha256 = $result.sha256.ToLowerInvariant()
            sidecarSha256 = $result.sidecarSha256.ToLowerInvariant()
        }
    }
    $identity = 'package-consumer-identity.json'
    @{
        runId = $RunId
        packageMode = $PackageMode.ToLowerInvariant()
        repositoryUrl = if ($PackageMode -eq 'Candidate') { $repositoryUrl } else { $null }
        sourceCommit = if ($PackageMode -eq 'Candidate') { $SourceCommit } else { $null }
        packageSha256 = $packageHash.ToLowerInvariant()
        restoredPackageSha256 = $restoredHash.ToLowerInvariant()
        loadedLibrarySha256 = $assemblyHash.ToLowerInvariant()
        fontSha256 = @{
            body = (Get-FileHash -LiteralPath $body).Hash.ToLowerInvariant()
            display = (Get-FileHash -LiteralPath $display).Hash.ToLowerInvariant()
        }
        tutorial = $tutorial.Proof
        recipe = $recipe.Proof
        outputs = @($outputs)
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $staged $identity) -Encoding utf8NoBOM
    foreach ($filename in $files) {
        foreach ($name in @($filename, "$filename.json")) {
            Move-Item -LiteralPath (Join-Path $staged $name) -Destination (Join-Path $output $name)
        }
    }
    Move-Item -LiteralPath (Join-Path $staged $identity) -Destination (Join-Path $output $identity)
}
finally {
    Pop-Location
    foreach ($name in $previousEnvironment.Keys) {
        Set-Item -LiteralPath "Env:$name" -Value $previousEnvironment[$name]
    }
    if ($ownsScratch -and (Test-Path -LiteralPath $scratch)) {
        $resolvedScratch = (Resolve-Path -LiteralPath $scratch).ProviderPath
        if ($resolvedScratch -ne $scratch -or (Split-Path -Parent $resolvedScratch) -ne $output -or
            ((Get-Item -LiteralPath $resolvedScratch).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-ChildItem -LiteralPath $resolvedScratch -Force -Recurse -Attributes ReparsePoint | Select-Object -First 1)) {
            throw 'The local package scratch directory moved outside its expected location.'
        }
        Remove-Item -LiteralPath $resolvedScratch -Recurse -Force
        if (Test-Path -LiteralPath $resolvedScratch) {
            throw 'The local package scratch directory was not removed.'
        }
    }
}
