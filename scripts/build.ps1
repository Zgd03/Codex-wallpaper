[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipTests,
    [switch]$Installer
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$toolInfo = & (Join-Path $PSScriptRoot 'bootstrap-tools.ps1') -IncludeNsis:$Installer
$dotnetExecutable = $toolInfo.DotNet
$artifactsDirectory = Join-Path $projectRoot 'artifacts'
$publishDirectory = Join-Path $artifactsDirectory 'publish'
$solution = Join-Path $projectRoot 'CodexWallpaper.sln'
$project = Join-Path $projectRoot 'src\CodexWallpaper\CodexWallpaper.csproj'

$env:DOTNET_CLI_HOME = Join-Path $projectRoot '.tools'
$env:NUGET_PACKAGES = Join-Path $env:DOTNET_CLI_HOME 'nuget'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

New-Item -ItemType Directory -Force -Path $artifactsDirectory | Out-Null
if (Test-Path -LiteralPath $publishDirectory) {
    $resolvedArtifacts = (Resolve-Path -LiteralPath $artifactsDirectory).Path
    $resolvedPublish = (Resolve-Path -LiteralPath $publishDirectory).Path
    if (-not $resolvedPublish.StartsWith($resolvedArtifacts + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "拒绝清理 artifacts 目录之外的路径：$resolvedPublish"
    }
    Remove-Item -LiteralPath $resolvedPublish -Recurse -Force
}

& $dotnetExecutable restore $solution --nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet restore 失败。' }

if (-not $SkipTests) {
    & $dotnetExecutable test $solution -c $Configuration --no-restore --nologo
    if ($LASTEXITCODE -ne 0) { throw '测试失败。' }
}

& $dotnetExecutable publish $project `
    -c $Configuration `
    -r win-x64 `
    --self-contained false `
    --no-restore `
    -p:PublishSingleFile=true `
    -p:PublishTrimmed=false `
    -p:PublishReadyToRun=false `
    -o $publishDirectory `
    --nologo
if ($LASTEXITCODE -ne 0) { throw '发布失败。' }

Copy-Item -LiteralPath (Join-Path $publishDirectory 'CodexWallpaper.exe') -Destination (Join-Path $artifactsDirectory 'CodexWallpaper.exe') -Force

if ($Installer) {
    $installerScript = Join-Path $projectRoot 'installer\CodexWallpaper.nsi'
    & $toolInfo.Nsis '/INPUTCHARSET' 'UTF8' "/DPROJECT_ROOT=$projectRoot" "/DPUBLISH_DIR=$publishDirectory" "/DOUTPUT_DIR=$artifactsDirectory" $installerScript
    if ($LASTEXITCODE -ne 0) { throw 'NSIS 打包失败。' }
}

Get-ChildItem -LiteralPath $artifactsDirectory -File | Select-Object Name, Length, LastWriteTime
