# Lagoon — сборка установщика в один клик (запускать на ПК с Windows).
# Правый клик по файлу -> "Запуск с помощью PowerShell" или "Run with PowerShell".
# Что делает: ставит .NET 10 SDK и Inno Setup 6 (если их нет),
# публикует Lagoon и собирает dist\Lagoon-<версия из Lagoon.csproj>-setup.exe
# (сейчас это 2.21.2).
# Сборка прекращается при ошибке тестов или публикации.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Test-Command($name) { $null -ne (Get-Command $name -ErrorAction SilentlyContinue) }

Write-Host '== Lagoon: сборка установщика ==' -ForegroundColor Cyan

if (-not (Test-Command winget)) {
    Write-Host 'Нет winget. Установи "App Installer" из Microsoft Store и запусти скрипт ещё раз.' -ForegroundColor Red
    Read-Host 'Enter — закрыть'
    exit 1
}

# .NET 10 SDK
$dotnetOk = $false
if (Test-Command dotnet) {
    $v = (dotnet --version) 2>$null
    if ($v -and $v.StartsWith('10.')) { $dotnetOk = $true; Write-Host "Найден .NET SDK $v" }
}
if (-not $dotnetOk) {
    Write-Host 'Ставлю .NET 10 SDK (это займёт пару минут)...'
    winget install Microsoft.DotNet.SDK.10 --accept-source-agreements --accept-package-agreements
    $env:Path = [System.Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [System.Environment]::GetEnvironmentVariable('Path','User')
    dotnet --version
}

# Inno Setup 6 — ищем ISCC.exe, иначе ставим
$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if (-not (Test-Path $iscc)) {
    $found = Get-ChildItem "${env:ProgramFiles*}\Inno Setup 6\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) { $iscc = $found.FullName }
}
if (-not (Test-Path $iscc)) {
    Write-Host 'Ставлю Inno Setup 6...'
    winget install JRSoftware.InnoSetup --accept-source-agreements --accept-package-agreements
    $iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
}
if (-not (Test-Path $iscc)) {
    Write-Host 'Inno Setup не найден. Поставь вручную: https://jrsoftware.org/isdl.php — и запусти скрипт ещё раз.' -ForegroundColor Red
    Read-Host 'Enter — закрыть'
    exit 1
}
Write-Host "Inno Setup: $iscc"

# Публикация (self-contained, win-x64)
Write-Host 'Проверяю тесты...'
dotnet test tests/Lagoon.Tests -c Release
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
Write-Host 'Публикую Lagoon...'
dotnet publish Lagoon.csproj -c Release -r win-x64 --self-contained true -o publish\Lagoon
if ($LASTEXITCODE -ne 0) { throw 'Lagoon publish failed.' }
if (-not (Test-Path 'publish\Lagoon\Lagoon.exe')) { throw 'Lagoon.exe не собрался — смотри ошибки выше.' }

dotnet publish launcher/LagoonLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish/launcher
if ($LASTEXITCODE -ne 0) { throw 'Launcher publish failed.' }
Copy-Item publish/launcher/LagoonLauncher.exe publish/Lagoon/LagoonLauncher.exe -Force

# Установщик, версия берётся из Lagoon.csproj (как в build.yml)
[xml]$proj = Get-Content 'Lagoon.csproj'
$ver = ($proj.Project.PropertyGroup | Where-Object Version | Select-Object -First 1).Version
if (-not $ver) { $ver = '2.21.2' }
Write-Host "Версия: $ver"
Write-Host 'Собираю установщик...'
& $iscc /Q "/DAppVer=$ver" installer\Lagoon.iss
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }

$setup = Get-ChildItem "dist\Lagoon-$ver-setup.exe" -ErrorAction SilentlyContinue
if (-not $setup) { throw 'Установщик не появился в dist\ — смотри ошибки выше.' }
Write-Host ''
Write-Host ("ГОТОВО: {0} ({1:N1} МБ)" -f $setup.FullName, ($setup.Length / 1MB)) -ForegroundColor Green
Write-Host 'Установщик локальной сборки не подписан. Не отключайте защиту Windows.'
Read-Host 'Enter — закрыть'
