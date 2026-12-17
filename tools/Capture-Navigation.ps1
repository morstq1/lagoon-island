# Run on Windows in a clean test account or VM. Close Lagoon first.
param([string]$Output = "$PSScriptRoot\..\navigation-screenshots", [string]$BeforeSource = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
$Output = [IO.Path]::GetFullPath($Output)
if (Test-Path $Output) { throw "Choose a new, empty output path: $Output" }
if (Get-Process Lagoon -ErrorAction SilentlyContinue) { throw 'Close Lagoon before running the screenshot test.' }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw '.NET 10 SDK is required on the build/test machine, not on the eventual end-user PC.' }
function Run-Demo([string]$exe, [string]$arguments) {
    $process = Start-Process $exe -ArgumentList $arguments -PassThru
    if (-not $process.WaitForExit(900000)) {
        $process.Kill()
        throw 'Screenshot test exceeded 15 minutes.'
    }
    if ($process.ExitCode -ne 0) { throw "Screenshot run failed: $($process.ExitCode)" }
}
function Build-Debug([string]$source, [string]$target) {
    & dotnet publish (Join-Path $source 'Lagoon.csproj') -c Debug -r win-x64 --self-contained true -o $target
    if ($LASTEXITCODE -ne 0) { throw "Debug publish failed: $source" }
}
if ($BeforeSource) {
    $before = Join-Path $Output 'before'
    New-Item -ItemType Directory -Force $before | Out-Null
    $beforeBin = Join-Path $Output 'before-bin'
    Build-Debug (Resolve-Path $BeforeSource).Path $beforeBin
    # Original snapshot tool covers compact and its original subset of pages.
    Run-Demo (Join-Path $beforeBin 'Lagoon.exe') "--snapshot `"$before`""
}
$after = Join-Path $Output 'after'
New-Item -ItemType Directory -Force $after | Out-Null
$afterBin = Join-Path $Output 'after-bin'
Build-Debug $root $afterBin
Run-Demo (Join-Path $afterBin 'Lagoon.exe') "--cover --run navcheck `"$after`""
if (-not (Test-Path "$after\navigation-results.txt")) { throw 'No navigation test report was generated.' }
if ((Get-ChildItem $after -Filter '*.png').Count -ne 128) { throw 'Expected 128 navigation screenshots.' }
Write-Host "Review the actual screenshots in $Output"
