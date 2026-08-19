[CmdletBinding()]
param(
    [switch]$IncludeNsis
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$toolsDirectory = Join-Path $projectRoot '.tools'
$dotnetDirectory = Join-Path $toolsDirectory 'dotnet'
$dotnetExecutable = Join-Path $dotnetDirectory 'dotnet.exe'
$dotnetArchive = Join-Path $toolsDirectory 'dotnet-sdk-8.0.418-win-x64.zip'
$dotnetUrl = 'https://builds.dotnet.microsoft.com/dotnet/Sdk/8.0.418/dotnet-sdk-8.0.418-win-x64.zip'
$dotnetSha512 = '5D085023B021BE416B606E6745BEDAF2AE51CA581D4A8E4ECB8D70AF3701F651C844E7B541E55AEC008143986AE5EB3D0AF2D03CAF4759238E5093F9DEA9F11B'

$nsisDirectory = Join-Path $toolsDirectory 'nsis'
$nsisExecutable = Join-Path $nsisDirectory 'nsis-3.11\Bin\makensis.exe'
$nsisArchive = Join-Path $toolsDirectory 'nsis-3.11.zip'
$nsisUrl = 'https://prdownloads.sourceforge.net/nsis/nsis-3.11.zip?download'
$nsisSha512 = '676D6ADD13968473AE537DBB268780F07DED67E21BAAF4D3DFC1325C2F8D813B2E9A5C6EAD4AD7E900DD9B65FAACA95ED304945CB30D946B3BFF6FBC323DA1D6'

New-Item -ItemType Directory -Force -Path $toolsDirectory | Out-Null

function Get-VerifiedArchive {
    param(
        [Parameter(Mandatory)] [string]$Uri,
        [Parameter(Mandatory)] [string]$Destination,
        [Parameter(Mandatory)] [string]$ExpectedSha512
    )

    $valid = $false
    if (Test-Path -LiteralPath $Destination) {
        $actual = (Get-FileHash -LiteralPath $Destination -Algorithm SHA512).Hash
        $valid = $actual -eq $ExpectedSha512
    }

    if (-not $valid) {
        & curl.exe -L --fail --retry 3 --output $Destination $Uri
        if ($LASTEXITCODE -ne 0) {
            throw "下载失败：$Uri"
        }
    }

    $actual = (Get-FileHash -LiteralPath $Destination -Algorithm SHA512).Hash
    if ($actual -ne $ExpectedSha512) {
        throw "工具包校验失败：$Destination"
    }
}

if (-not (Test-Path -LiteralPath $dotnetExecutable)) {
    Get-VerifiedArchive -Uri $dotnetUrl -Destination $dotnetArchive -ExpectedSha512 $dotnetSha512
    New-Item -ItemType Directory -Force -Path $dotnetDirectory | Out-Null
    Expand-Archive -LiteralPath $dotnetArchive -DestinationPath $dotnetDirectory -Force
}

if ($IncludeNsis -and -not (Test-Path -LiteralPath $nsisExecutable)) {
    Get-VerifiedArchive -Uri $nsisUrl -Destination $nsisArchive -ExpectedSha512 $nsisSha512
    New-Item -ItemType Directory -Force -Path $nsisDirectory | Out-Null
    Expand-Archive -LiteralPath $nsisArchive -DestinationPath $nsisDirectory -Force
}

[pscustomobject]@{
    DotNet = $dotnetExecutable
    Nsis = if ($IncludeNsis) { $nsisExecutable } else { $null }
}

