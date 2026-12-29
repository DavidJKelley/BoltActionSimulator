<#
    Builds Installer\Output\BoltActionSimulator-Setup-<version>.exe, which installs the game on any PC with a 64-bit Windows 10 or 11.
    The .NET 10 runtime is taken from this PC and goes into the installer, so nothing is downloaded, here or there.
    Raise <Version> in BoltAction.App\BoltAction.App.csproj before you build an update.
#>
param([string]$Work = (Join-Path $env:TEMP 'BoltActionInstaller'), [string]$Output = (Join-Path $PSScriptRoot 'Output'))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'BoltAction.App\BoltAction.App.csproj'
$version = ([xml](Get-Content $app -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1

function Invoke-Dotnet { & dotnet @args | Where-Object { $_ -match '(error|warning) [A-Z]+[0-9]+' } | Write-Host; if ($LASTEXITCODE) { throw "dotnet $($args[0]) failed" } }

# The newest .NET 10 that has both parts
$dotnet = Split-Path (Get-Command dotnet).Source
$runtime = Get-ChildItem (Join-Path $dotnet 'shared\Microsoft.WindowsDesktop.App') -Directory | Where-Object { $_.Name -match '^10\.0\.\d+$' } |
    Where-Object { (Test-Path (Join-Path $dotnet "shared\Microsoft.NETCore.App\$($_.Name)")) -and (Test-Path (Join-Path $dotnet "host\fxr\$($_.Name)")) } |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1 -ExpandProperty Name
if (-not $runtime) { throw 'The .NET 10 desktop runtime (x64) is not installed on this PC. Visual Studio installs it with the .NET desktop development workload.' }

if (Test-Path $Work) { Remove-Item $Work -Recurse -Force }
$game = Join-Path $Work 'game'
Write-Host "Version $version with .NET $runtime"

Write-Host '1. The game'
Invoke-Dotnet publish $app -c Release -o $game --artifacts-path (Join-Path $Work 'build') -v q "-p:DebugType=none" "-p:AppHostDotNetSearch=AppRelative" "-p:AppHostRelativeDotNet=runtime"
Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'RULES.md') $game

Write-Host '2. The runtime'
foreach ($part in "host\fxr\$runtime", "shared\Microsoft.NETCore.App\$runtime", "shared\Microsoft.WindowsDesktop.App\$runtime") {
    $to = Join-Path "$game\runtime" (Split-Path $part)
    New-Item $to -ItemType Directory -Force | Out-Null
    Copy-Item (Join-Path $dotnet $part) $to -Recurse
}
Copy-Item (Join-Path $dotnet 'LICENSE.txt'), (Join-Path $dotnet 'ThirdPartyNotices.txt') "$game\runtime"

Write-Host '3. The installer'
$setup = Join-Path $PSScriptRoot 'Setup.csproj'
Invoke-Dotnet build $setup -c Release -o "$Work\u" --artifacts-path "$Work\ub" -v q "-p:Version=$version" '-p:AssemblyName=Uninstall'
Copy-Item "$Work\u\Uninstall.exe" $game
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::Open("$Work\payload.zip", 'Create')
foreach ($f in Get-ChildItem $game -Recurse -File) {
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $f.FullName.Substring($game.Length + 1).Replace('\', '/'), 'Optimal')
}
$zip.Dispose()
$name = "BoltActionSimulator-Setup-$version"
Invoke-Dotnet build $setup -c Release -o "$Work\s" --artifacts-path "$Work\sb" -v q "-p:Version=$version" "-p:AssemblyName=$name" "-p:Payload=$Work\payload.zip"
New-Item $Output -ItemType Directory -Force | Out-Null
Copy-Item "$Work\s\$name.exe" $Output -Force
Remove-Item $Work -Recurse -Force
Get-Item (Join-Path $Output "$name.exe") | ForEach-Object { Write-Host ("Done: {0} ({1:0} MB)" -f $_.FullName, ($_.Length / 1MB)) }
