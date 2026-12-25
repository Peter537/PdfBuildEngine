#requires -Version 7.0
# Dot-source from PowerShell 7. Only the child process environment may change.
function Get-VerificationPathState {
    if (-not $IsWindows) { return }
    foreach ($entry in @(
        @([Microsoft.Win32.Registry]::CurrentUser, 'Environment'),
        @([Microsoft.Win32.Registry]::LocalMachine, 'SYSTEM\CurrentControlSet\Control\Session Manager\Environment')
    )) {
        $key = $entry[0].OpenSubKey($entry[1], $false)
        if ($null -eq $key) { throw 'Cannot inspect the saved Windows environment.' }
        try {
            if ($key.GetValueNames() -notcontains 'Path') {
                'Absent'
                ''
                continue
            }
            $kind = $key.GetValueKind('Path')
            $value = $key.GetValue('Path', $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            if ($kind -notin 'String', 'ExpandString' -or $value -isnot [string]) {
                throw 'Cannot verify the saved PATH value and registry type.'
            }
            $kind.ToString()
            $value
        }
        finally { $key.Dispose() }
    }
}

function Assert-VerificationPathState([string[]]$Expected) {
    if (-not $IsWindows) { return }
    $current = @(Get-VerificationPathState)
    if ($Expected.Count -ne 4 -or $current.Count -ne 4) {
        throw 'Incomplete saved PATH check. Stop verification.'
    }
    for ($i = 0; $i -lt 4; $i++) {
        if (-not [string]::Equals($Expected[$i], $current[$i], [StringComparison]::Ordinal)) {
            throw 'Saved Windows PATH or registry type changed. Stop verification and review host settings.'
        }
    }
}

# A package script or retry can inherit the caller's guard. Check it before
# running anything, without replacing the original snapshot in a child scope.
if (Get-Variable -Name verificationPathBaseline -ErrorAction SilentlyContinue) {
    Assert-VerificationPathState $verificationPathBaseline
}
else {
    $verificationPathBaseline = @(Get-VerificationPathState)
}

# Setup runs in a separate Actions process. Carry only a digest across that boundary.
function Get-VerificationPathDigest {
    Assert-VerificationPathState $verificationPathBaseline
    $bytes = [Text.Encoding]::Unicode.GetBytes($verificationPathBaseline -join [char]0)
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}

function Invoke-VerificationCommand([string]$Program, [string[]]$Arguments) {
    $ErrorActionPreference = 'Stop'
    Assert-VerificationPathState $verificationPathBaseline
    $previous = [Environment]::GetEnvironmentVariable('DOTNET_ADD_GLOBAL_TOOLS_TO_PATH')
    $previousCertificate = [Environment]::GetEnvironmentVariable('DOTNET_GENERATE_ASPNET_CERTIFICATE')
    try {
        $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
        $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = '0'
        & $Program @Arguments
        if ($LASTEXITCODE -ne 0) { throw "Verification process failed with exit code $LASTEXITCODE." }
    }
    finally {
        $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = $previous
        $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = $previousCertificate
        Assert-VerificationPathState $verificationPathBaseline
    }
}
