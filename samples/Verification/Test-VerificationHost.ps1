$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'VerificationHost.ps1')

function Assert-VerificationFailure([scriptblock]$Operation, [string]$Expected) {
    try { & $Operation }
    catch {
        if ($_.Exception.Message -like $Expected) { return }
        throw
    }
    throw 'The verification control unexpectedly succeeded.'
}

$shell = (Get-Process -Id $PID).Path
$probe = @('-NoProfile', '-NonInteractive', '-Command', 'if ($env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH -cne "0" -or $env:DOTNET_GENERATE_ASPNET_CERTIFICATE -cne "0") { exit 9 }; "ready"')
$fail = @('-NoProfile', '-NonInteractive', '-Command', 'exit 17')
try {
    $previous = $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH
    $previousCertificate = $env:DOTNET_GENERATE_ASPNET_CERTIFICATE
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = $null
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = $null
    if ((Invoke-VerificationCommand $shell $probe) -cne 'ready') { throw 'Child output changed.' }
    Assert-VerificationFailure { Invoke-VerificationCommand $shell $fail } '*exit code 17*'
    if (Test-Path Env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH) { throw 'Child setting escaped its scope.' }
    if (Test-Path Env:DOTNET_GENERATE_ASPNET_CERTIFICATE) { throw 'Certificate setting escaped its scope.' }
}
finally {
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = $previous
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = $previousCertificate
}

if ($IsWindows) {
    # A nested script must not turn a previously detected change into a new baseline.
    $guardPath = Join-Path $PSScriptRoot 'VerificationHost.ps1'
    & {
        $inherited = $verificationPathBaseline.Clone()
        $inherited[0] = 'SimulatedTypeChange'
        $verificationPathBaseline = $inherited
        Assert-VerificationFailure { . $guardPath } '*registry type changed*'
        Assert-VerificationFailure { . $guardPath } '*registry type changed*'
    }
    & { . $guardPath }

    # Override only the reader in this scope. Never write a real registry value.
    & {
        $verificationPathBaseline = @('ExpandString', '%EXAMPLE%', 'String', 'M')
        $state = @{ Reads = 0; ChangeAt = 2; Values = $verificationPathBaseline.Clone() }
        function Get-VerificationPathState {
            $state.Reads++
            if ($state.Reads -ge $state.ChangeAt) { return $state.Values }
            return $verificationPathBaseline
        }
        function Invoke-InterruptedProbe { throw [OperationCanceledException]::new('Simulated interruption') }
        foreach ($index in 0..3) {
            $state.Values = $verificationPathBaseline.Clone()
            $state.Values[$index] = @('String', '%example%', 'ExpandString', 'm')[$index]
            $state.Reads = 0
            Assert-VerificationFailure { Invoke-VerificationCommand 'Invoke-InterruptedProbe' @() } '*registry type changed*'
            if ($state.Reads -ne 2) { throw 'Missing comparison on failure.' }
            Assert-VerificationFailure { Invoke-VerificationCommand 'Invoke-InterruptedProbe' @() } '*registry type changed*'
            if ($state.Reads -ne 3) { throw 'Retry ran after a persistent change.' }
        }
        $state.Values = @('Absent', '', 'String')
        $state.Reads = 0
        Assert-VerificationFailure { Invoke-VerificationCommand 'Invoke-InterruptedProbe' @() } '*Incomplete saved PATH*'
        if ($state.Reads -ne 2) { throw 'Missing comparison on interruption.' }
        Assert-VerificationFailure { Invoke-VerificationCommand 'Invoke-InterruptedProbe' @() } '*Incomplete saved PATH*'
        if ($state.Reads -ne 3) { throw 'Retry ran after an incomplete check.' }
    }
}
Assert-VerificationPathState $verificationPathBaseline
'Verification host controls passed.'
