[CmdletBinding()]
param([switch]$SkipHarnessInstall)

$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'src'
$assets = Join-Path $PSScriptRoot 'assets'
$dist = Join-Path $PSScriptRoot 'dist'
$harness = Join-Path $dist 'pet-harness'
$local = Join-Path $dist 'local-model'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'The 64-bit .NET Framework 4.x compiler is required.' }
New-Item -Path $dist,$harness,$local -ItemType Directory -Force | Out-Null

$flags = @('/nologo','/target:winexe','/main:PetApp','/platform:x64','/optimize+','/unsafe',
    '/warnaserror+','/langversion:5','/utf8output','/codepage:65001',
    "/win32manifest:$source\Frame.manifest","/win32icon:$assets\Elyms.ico",
    "/resource:$assets\Elyms.ico,Journal.ico","/out:$dist\Elyms-Frame.exe",
    "/resource:$PSScriptRoot\NOTICE.md,NOTICE.md",
    '/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Security.dll',
    '/reference:System.Net.Http.dll','/reference:System.Web.Extensions.dll')
$metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
$framework = Split-Path $csc
$flags += '/define:ELYMS_WINDOWS_OCR',"/reference:$framework\System.Runtime.dll","/reference:$framework\System.Runtime.WindowsRuntime.dll"
foreach ($component in 'Foundation','Graphics','Media','Storage','Globalization') {
    $flags += "/reference:$metadata\Windows.$component.winmd"
}
$names = [ordered]@{
    'pet-atlas.png' = 'PetAtlas.png'
    'input-desk.png' = 'InputDesk.png'
    'input-arms.png' = 'InputArms.png'
    'input-key-motion.bin' = 'InputKeyMotion.bin'
    'fons.png' = 'Fons.png'
    'shortcut-icons.png' = 'ShortcutIcons.png'
    'shortcut-pixels.png' = 'ShortcutPixels.png'
    'pet-lift.png' = 'PetLift.png'
    'pet-actions.png' = 'PetActions.png'
    'beats\beat-flow.gz' = 'beat-flow.gz'
    'beats\lifted.png' = 'lifted.png'
}
foreach ($name in @('game-actions.png','game-actions-flow.gz','play-parts.png','desktop-edges.png',
    'playground-flow.gz','fourth-wall.png','fourth-wall-flow.gz','data-sea.png','data-sea-flow.gz',
    'action-flow.gz','pose-heights.csv')) { $names[$name] = $name }
foreach ($index in 0..29) { $names["beats\$index.png"] = "beat-$index.png" }
foreach ($gesture in 'Star','Bell','Cake','Letter','Lantern','Mooncake','Zongzi','Sprig') {
    $names["calendar\$gesture.cel"] = "calendar-$gesture.cel"
}
foreach ($name in $names.Keys) { $flags += "/resource:$(Join-Path $assets $name),$($names[$name])" }
$files = @(Get-ChildItem -LiteralPath $source -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
& $csc @flags @files
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed ($LASTEXITCODE)." }
foreach ($file in 'turn.mjs','weixin-qr.cjs','package.json','package-lock.json') {
    Copy-Item -LiteralPath (Join-Path "$PSScriptRoot\harness" $file) -Destination $harness
}
Copy-Item -LiteralPath "$PSScriptRoot\local\server.py" -Destination $local
if (-not $SkipHarnessInstall) {
    $node = Get-Command node.exe -ErrorAction Stop
    if ([version]((& $node.Source --version).TrimStart('v').Split('-')[0]) -lt [version]'24.9.0') {
        throw 'Node.js 24.9 or newer is required for chat.'
    }
    Push-Location $harness
    try {
        & npm.cmd ci --ignore-scripts --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) { throw "Chat dependency installation failed ($LASTEXITCODE)." }
    } finally { Pop-Location }
}
Write-Host "Built $dist\Elyms-Frame.exe"
