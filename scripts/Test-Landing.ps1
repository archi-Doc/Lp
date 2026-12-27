#Requires -Version 7
<#
.SYNOPSIS
Verifies the current checkout before it lands on main.

.DESCRIPTION
1. Builds the solution. Warnings are errors.
2. Runs all tests.
3. Starts and stops LpConsole twice in a disposable data directory: with new data, then with the saved data.

Exit codes:
0: every step passed, and everything is committed. The commit may land.
1: a step failed. Its output is shown and kept in artifacts/landing.
2: every step passed, but there are uncommitted changes, so the commit itself is not verified.

The build servers of .NET keep running for the next build, and end by themselves.

.EXAMPLE
./scripts/Test-Landing.ps1
#>

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$outputDirectory = Join-Path $projectRoot 'artifacts/landing'
$timeout = [TimeSpan]::FromMinutes(5)
$lifespan = 3 # Seconds until LpConsole terminates by itself.

function Start-Step([string]$Name, [string[]]$Arguments, [switch]$CleanEnvironment) {
    $info = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $info.WorkingDirectory = $projectRoot
    $info.RedirectStandardInput = $true # Stays open: LpConsole ends at the end of its input.
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $info.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($x in $Arguments) { $info.ArgumentList.Add($x) }

    if ($CleanEnvironment) {
        # The options of Lp are also read from environment variables, which may contain real keys and the directory of real data.
        $names = 'PATH', 'HOME', 'USERPROFILE', 'TEMP', 'TMP', 'TMPDIR', 'SystemRoot', 'APPDATA', 'LOCALAPPDATA', 'DOTNET_ROOT'
        foreach ($x in @($info.Environment.Keys)) {
            if ($x -notin $names) { $null = $info.Environment.Remove($x) }
        }
    }

    $process = [Diagnostics.Process]::Start($info)
    $processes.Add($process)
    [pscustomobject]@{
        Name = $Name
        Process = $process
        Watch = [Diagnostics.Stopwatch]::StartNew()
        Output = $process.StandardOutput.ReadToEndAsync()
        Error = $process.StandardError.ReadToEndAsync()
    }
}

function Complete-Step($Step, [scriptblock]$Check) {
    $remaining = [Math]::Max(0, ($timeout - $Step.Watch.Elapsed).TotalMilliseconds) # Another step may have used the time.
    $exited = $Step.Process.WaitForExit([TimeSpan]::FromMilliseconds($remaining))
    if (-not $exited) { $Step.Process.Kill($true) }
    $text = $Step.Output.GetAwaiter().GetResult() + $Step.Error.GetAwaiter().GetResult()
    $path = Join-Path $outputDirectory "$($Step.Name).log"
    Set-Content -LiteralPath $path -Value $text

    $failure = if (-not $exited) { "did not end within $timeout" }
        elseif ($Step.Process.ExitCode -ne 0) { "exit code $($Step.Process.ExitCode)" }
        elseif ($Check) { & $Check }
    $seconds = ($Step.Process.ExitTime - $Step.Process.StartTime).TotalSeconds
    if (-not $failure) {
        Write-Host ('{0,-20} passed ({1:f1} s)' -f $Step.Name, $seconds)
        return
    }

    Get-Content -LiteralPath $path -Tail 40 | Write-Host
    Write-Host ('{0,-20} FAILED: {1}. Output: {2}' -f $Step.Name, $failure, $path) -ForegroundColor Red
    $script:failed = $true
}

function Get-LogFailure([string]$DataDirectory, [int]$Runs) {
    # Checks the log file, because the exit code is also 0 if the startup is aborted or the data is not saved.
    $log = @(Get-ChildItem (Join-Path $DataDirectory 'Logs') -Filter 'Log*.txt' -ErrorAction Ignore | Sort-Object Name | Get-Content)
    $errors = @($log -match '\[(FTL|ERR(?! NtpCorrection\]))') # A time server may not answer.
    if ($errors.Count -gt 0) { return "an error was logged: $($errors[0])" }
    if (@($log -match '\[INF\] Terminated$').Count -ne $Runs) { return 'the shutdown was not completed' }
}

Remove-Item -LiteralPath $outputDirectory -Recurse -Force -ErrorAction Ignore
$null = New-Item -ItemType Directory -Force $outputDirectory
$failed = $false
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$watch = [Diagnostics.Stopwatch]::StartNew()

Push-Location $projectRoot
try {
    $commit = git rev-parse --short HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Could not get the commit.' }
    $changes = @(git status --porcelain)
    if ($LASTEXITCODE -ne 0) { throw 'Could not get the uncommitted changes.' }

    Complete-Step (Start-Step 'build' 'build', 'Lp.slnx', '-c', 'Release', '--no-incremental', '-warnaserror')
    if ($failed) { exit 1 } # The other steps would use an old build.

    $console = dotnet msbuild LpConsole/LpConsole.csproj -getProperty:TargetPath -p:Configuration=Release
    if ($LASTEXITCODE -ne 0) { throw 'Could not get the path of LpConsole.' }
    $data = Join-Path $outputDirectory 'data'
    $consoleArguments = $console, '-DataDirectory', $data, '-VaultPass', 'test', '-Lifespan', $lifespan

    $test = Start-Step 'test' 'test', '--project', 'xUnitTest/xUnitTest.csproj', '-c', 'Release', '--no-build', '--fail-skips', ($IsWindows ? 'on' : 'off') # Some tests concern only Windows.
    Complete-Step (Start-Step 'console-new-data' $consoleArguments -CleanEnvironment) { Get-LogFailure $data 1 }
    Complete-Step (Start-Step 'console-saved-data' $consoleArguments -CleanEnvironment) { Get-LogFailure $data 2 }
    Complete-Step $test
}
finally {
    foreach ($x in $processes) {
        if (-not $x.HasExited) { $x.Kill($true) }
    }

    Pop-Location
}

if ($failed) { exit 1 }
if ($changes) {
    Write-Host "All steps passed, but $commit is not verified: $($changes.Count) uncommitted change(s). Commit them, and run this again before landing." -ForegroundColor Yellow
    exit 2
}

Write-Host ('Passed in {0:f0} s: {1}' -f $watch.Elapsed.TotalSeconds, $commit) -ForegroundColor Green
exit 0
