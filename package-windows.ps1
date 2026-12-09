[CmdletBinding()]
param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'release'), [string]$NodeArchive)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$nodeVersion = '24.20.0'
$nodeHash = '6cac9ffbca8f6a47091e4b5c772e0606049c3871cb67d900c0cedde630e545ba'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$stageName = 'elyms-package-' + [guid]::NewGuid().ToString('N')
$stage = Join-Path $tempRoot $stageName
$appDir = Join-Path $stage 'app'
$harness = Join-Path $appDir 'pet-harness'
$runtime = Join-Path $harness 'runtime'
$local = Join-Path $appDir 'local-model'
$output = [IO.Path]::GetFullPath($OutputDirectory)
try {
    & "$PSScriptRoot\build.ps1" -SkipHarnessInstall
    New-Item -ItemType Directory -Path $runtime,$local,$output -Force | Out-Null
    $exe = Join-Path $PSScriptRoot 'dist\Elyms-Frame.exe'
    $version = [version](Get-Item -LiteralPath $exe).VersionInfo.FileVersion
    $archiveName = 'Elyms-Desktop-Pet-' + $version.ToString(3) + '-Windows-x64.zip'
    $destination = Join-Path $output $archiveName
    if (Test-Path -LiteralPath $destination) {throw "Output already exists: $destination"}
    Copy-Item -LiteralPath $exe -Destination $appDir
    Copy-Item -LiteralPath "$PSScriptRoot\local\server.py" -Destination $local
    foreach ($file in 'LICENSE','NOTICE.md','docs\START-HERE.txt') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $appDir
    }
    foreach ($file in 'turn.mjs','weixin-qr.cjs','package.json','package-lock.json') {
        Copy-Item -LiteralPath (Join-Path "$PSScriptRoot\harness" $file) -Destination $harness
    }
    Push-Location -LiteralPath $harness
    try {
        & npm.cmd ci --omit=dev --ignore-scripts --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) {throw 'Installing locked chat dependencies failed.'}
    } finally { Pop-Location }
    if (!$NodeArchive) {
        $NodeArchive = Join-Path $stage 'node.zip'
        & curl.exe --fail --location --silent --show-error --retry 2 --output $NodeArchive "https://nodejs.org/dist/v$nodeVersion/node-v$nodeVersion-win-x64.zip"
        if ($LASTEXITCODE -ne 0) {throw 'Downloading the official Node.js distribution failed.'}
    }
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $NodeArchive).Hash -ne $nodeHash) {throw 'Node.js archive checksum mismatch.'}
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $NodeArchive).Path)
    try {
        foreach ($file in 'node.exe','LICENSE') {
            $entry = $zip.GetEntry("node-v$nodeVersion-win-x64/$file")
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $runtime $file))
        }
    } finally { $zip.Dispose() }
    $packed = Join-Path $stage $archiveName
    [IO.Compression.ZipFile]::CreateFromDirectory($appDir,$packed)
    [IO.File]::Move($packed,$destination)
    Get-FileHash -Algorithm SHA256 -LiteralPath $destination
} finally {
    if (Test-Path -LiteralPath $stage) {
        $real = (Resolve-Path -LiteralPath $stage).Path
        if ([IO.Path]::GetFullPath($real) -eq [IO.Path]::GetFullPath((Join-Path $tempRoot $stageName))) {
            Remove-Item -LiteralPath $real -Recurse -Force
        }
    }
}
