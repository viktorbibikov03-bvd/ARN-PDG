param(
    [ValidateSet('win-x86', 'win-x64')]
    [string]$Runtime = 'win-x86',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Выполняется на компьютере разработчика
$projectRoot = Split-Path -Parent $PSScriptRoot
$projectFile = Join-Path $PSScriptRoot 'IntegrationTests.csproj'
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $projectRoot "artifacts\integration\$Runtime"
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
$null = Get-Command dotnet -ErrorAction Stop

# Отдельный каталог: не публиковать поверх установленного приложения.
foreach ($application in @('View.exe', 'VrdoPdg.exe')) {
    if (Test-Path (Join-Path $OutputDirectory $application)) {
        throw "Выберите отдельный каталог раннера: $OutputDirectory"
    }
}

& dotnet publish $projectFile -c Release -r $Runtime `
    --self-contained true -p:PublishSingleFile=false `
    -p:PublishTrimmed=false -o $OutputDirectory --nologo
if ($LASTEXITCODE -ne 0) {
    throw "Публикация раннера не выполнена, код $LASTEXITCODE."
}

foreach ($file in @('VrdoPdg.IntegrationTests.exe', 'coreclr.dll',
    'hostfxr.dll', 'ASTRALib.dll', 'e_sqlite3.dll')) {
    if (-not (Test-Path (Join-Path $OutputDirectory $file))) {
        throw "Публикация неполна: отсутствует $file."
    }
}
Copy-Item (Join-Path $PSScriptRoot 'README.md') `
    (Join-Path $OutputDirectory 'INTEGRATION-README.md') -Force
Write-Host "Готово: $OutputDirectory"
Write-Host 'Перенесите на сервер всю папку, включая DLL и JSON.'
Write-Host 'SDK, Visual Studio и отдельная установка .NET на сервере не нужны.'
