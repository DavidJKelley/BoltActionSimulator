# Makes Mobile\Output\BoltAction-<version>.apk, the file that installs the game on an Android phone.
# Needs what Visual Studio's Android workload brings: the .NET 9 SDK with "android", the Android SDK and a JDK. Nothing is downloaded.
param([string]$Sdk = "${env:ProgramFiles(x86)}\Android\android-sdk", [string]$Jdk)
$ErrorActionPreference = 'Stop'
if (-not $Jdk) { $Jdk = (Get-ChildItem "$env:ProgramFiles\Android\openjdk" -Directory | Sort-Object Name | Select-Object -Last 1).FullName }
$work = Join-Path $env:TEMP 'BoltActionPhoneBuild'   # not in the project: OneDrive would copy it all
Push-Location $PSScriptRoot                          # global.json here chooses the .NET SDK
try {
    if (-not (Test-Path Android\phone.keystore)) {
        Write-Warning 'There is no Android\phone.keystore, so a new key is made. A phone that has the game must remove it before it takes this one.'
        & "$Jdk\bin\keytool.exe" -genkeypair -keystore Android\phone.keystore -alias phone -keyalg RSA -keysize 2048 -validity 12000 -storepass android -keypass android -dname 'CN=Bolt Action phone game'
        if ($LASTEXITCODE -ne 0) { throw 'The key could not be made.' }
    }
    dotnet build Android\Android.csproj -c Release --artifacts-path $work "-p:AndroidSdkDirectory=$Sdk" "-p:JavaSdkDirectory=$Jdk"
    if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
    $version = ([xml](Get-Content Android\Android.csproj)).SelectSingleNode('//ApplicationDisplayVersion').InnerText
    New-Item -ItemType Directory -Force Output | Out-Null
    Copy-Item "$work\bin\Android\release\game.boltaction.phone-Signed.apk" "Output\BoltAction-$version.apk" -Force
    Write-Host "Made $PSScriptRoot\Output\BoltAction-$version.apk"
}
finally { Pop-Location }
