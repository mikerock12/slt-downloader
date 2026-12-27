$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$release = Join-Path $root "dist\release-1.1.0"
New-Item -ItemType Directory -Force -Path $release | Out-Null

dotnet test (Join-Path $root "windows\SLTDownloader.Tests\SLTDownloader.Tests.csproj") -c Release
dotnet publish (Join-Path $root "windows\SLTDownloader\SLTDownloader.csproj") -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o (Join-Path $root "dist\windows")
Copy-Item (Join-Path $root "dist\windows\SLTDownloader.exe") (Join-Path $release "SLT-Downloader-Windows-1.1.0.exe") -Force

$env:ANDROID_HOME = Join-Path $env:LOCALAPPDATA "Android\Sdk"
$env:ANDROID_SDK_ROOT = $env:ANDROID_HOME
Push-Location (Join-Path $root "android")
try {
  .\gradlew.bat testReleaseUnitTest assembleRelease
} finally {
  Pop-Location
}
Copy-Item (Join-Path $root "android\app\build\outputs\apk\release\app-release.apk") (Join-Path $release "SLT-Downloader-Android-1.1.0.apk") -Force

$lines = foreach ($name in @("SLT-Downloader-Windows-1.1.0.exe", "SLT-Downloader-Android-1.1.0.apk")) {
  $path = Join-Path $release $name
  $hash = (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant()
  "$hash  $name"
}
$lines | Set-Content (Join-Path $release "SHA256SUMS.txt") -Encoding ascii
Write-Output "Release pronta em $release"
