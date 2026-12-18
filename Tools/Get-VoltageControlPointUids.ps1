[CmdletBinding()]
param(
    [string]$SettingsPath = (
        Join-Path $PSScriptRoot 'appsettings.json'
    ),
    [string]$OutputPath = (
        Join-Path $PSScriptRoot 'VoltageControlPoints.csv'
    )
)

$ErrorActionPreference = 'Stop'

# Windows PowerShell 5.1: allow TLS 1.2 without bypassing certificate checks.
[Net.ServicePointManager]::SecurityProtocol = (
    [Net.ServicePointManager]::SecurityProtocol -bor
    [Net.SecurityProtocolType]::Tls12
)

$settings = [IO.File]::ReadAllText(
    (Resolve-Path -LiteralPath $SettingsPath).Path
) | ConvertFrom-Json
$api = $settings.PublicApi
if ($null -eq $api) {
    throw 'The settings file has no PublicApi section.'
}

$tokenUri = [Uri]$api.TokenUrl
$modelsUri = [Uri]$api.ModelsUrl
if (-not $tokenUri.IsAbsoluteUri -or $tokenUri.Scheme -ne 'https' -or
    -not $modelsUri.IsAbsoluteUri -or $modelsUri.Scheme -ne 'https' -or
    $tokenUri.UserInfo -or $modelsUri.UserInfo) {
    throw 'Public API requires absolute HTTPS URLs without user info.'
}

# Use the domain credentials of the current Windows user.
$authentication = Invoke-RestMethod -Method Post -Uri $tokenUri `
    -UseDefaultCredentials -TimeoutSec $api.TimeoutSeconds
$accessToken = [string]$authentication.access_token
if ([string]::IsNullOrWhiteSpace($accessToken)) {
    throw 'The authentication endpoint returned no access_token.'
}

# Read-only query: returns names and UIDs, no model changes.
$lua = @'
local vcps = snapshot.GetObjects('VoltageControlPoint')
for i = 1, #vcps do
    out.AddRecord({ name = vcps[i].name, uid = vcps[i].uid })
end
'@

$address = $api.ModelsUrl.TrimEnd('/') + '/' +
    [Uri]::EscapeDataString($api.ModelUid) + '/versions/' +
    [Uri]::EscapeDataString($api.ModelVersion) + '/execute-script'
$body = @{
    luaScript = $lua
    collectStdout = $true
} | ConvertTo-Json -Compress

$headers = @{ Authorization = 'Bearer ' + $accessToken }
$response = Invoke-RestMethod -Method Post -Uri $address `
    -Headers $headers -ContentType 'application/json; charset=utf-8' `
    -Body ([Text.Encoding]::UTF8.GetBytes($body)) `
    -TimeoutSec $api.TimeoutSeconds

$rows = @(
    $response.value | Where-Object { $_.uid -and $_.name } |
        ForEach-Object {
            [PSCustomObject]@{
                Name = [string]$_.name
                UID = [string]$_.uid
                ModelVersion = [string]$response.modelVersion
            }
        } | Sort-Object Name, UID
)
if ($rows.Count -eq 0) {
    throw 'The API returned no VoltageControlPoint names and UIDs.'
}

# This file is written only when this utility is explicitly run.
$csvLines = @($rows | ConvertTo-Csv -Delimiter ';' -NoTypeInformation)
[IO.File]::WriteAllLines(
    [IO.Path]::GetFullPath($OutputPath),
    [string[]]$csvLines,
    [Text.UTF8Encoding]::new($true)
)
Write-Host ('Exported {0} control points to {1}' -f
    $rows.Count, [IO.Path]::GetFullPath($OutputPath))
