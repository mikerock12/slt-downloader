#requires -Version 7.3
param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$tag = "v$Version"
$repo = 'mikerock12/slt-downloader'
$expectedSigner = '564236c606c8c45992de6c10e2e593ea3d0134b92ae173a15c05c9535f8640f0'
$exe = "SLT-Downloader-Windows-$Version.exe"
$apk = "SLT-Downloader-Android-$Version.apk"
if ((git status --porcelain) -or (git rev-parse HEAD) -ne (git rev-list -1 $tag)) {
    throw 'Confira a tag e deixe a árvore de trabalho limpa.'
}
if (!(Test-Path -LiteralPath 'android/slt-downloader.jks')) { throw 'Chave de lançamento ausente.' }
if (!(Select-String -Path 'android/app/build.gradle.kts' -SimpleMatch ('versionName = "' + $Version + '"') -Quiet)) {
    throw 'A versão do Android difere da tag.'
}
$draft = gh release view $tag -R $repo --json isDraft,assets | ConvertFrom-Json
if (!$draft.isDraft -or $draft.assets.Count -ne 1 -or $draft.assets[0].name -ne $exe) {
    throw 'Esperado o rascunho do CI somente com o executável Windows.'
}
$dir = New-Item -ItemType Directory -Force "dist/signed-$Version"
$env:ANDROID_HOME ??= Join-Path $env:LOCALAPPDATA 'Android\Sdk'
$signer = Join-Path $env:ANDROID_HOME 'build-tools\36.0.0\apksigner.bat'
Push-Location android
try { .\gradlew.bat testReleaseUnitTest assembleRelease } finally { Pop-Location }
Copy-Item -LiteralPath 'android/app/build/outputs/apk/release/app-release.apk' -Destination "$dir/$apk"
$cert = & $signer verify --print-certs "$dir/$apk"
if (!($cert -match "certificate SHA-256 digest: $expectedSigner$")) { throw 'Certificado inesperado.' }
gh release download $tag -R $repo --pattern $exe --dir $dir.FullName --clobber
$hashes = @{}
$lines = foreach ($name in @($exe, $apk)) {
    $hashes[$name] = (Get-FileHash -LiteralPath "$dir/$name" -Algorithm SHA256).Hash.ToLowerInvariant()
    "$($hashes[$name])  $name"
}
if ($draft.assets[0].digest -ne "sha256:$($hashes[$exe])") { throw 'O EXE difere do CI.' }
$lines | Set-Content "$dir/SHA256SUMS.txt" -Encoding ascii
$hashes['SHA256SUMS.txt'] = (Get-FileHash "$dir/SHA256SUMS.txt").Hash.ToLowerInvariant()
gh release upload $tag -R $repo "$dir/$apk" "$dir/SHA256SUMS.txt"
$ready = gh release view $tag -R $repo --json isDraft,assets | ConvertFrom-Json
if (!$ready.isDraft -or $ready.assets.Count -ne 3) { throw 'Rascunho incompleto.' }
foreach ($asset in $ready.assets) {
    if (!$hashes.ContainsKey($asset.name) -or $asset.digest -ne "sha256:$($hashes[$asset.name])") {
        throw "SHA-256 divergente para $($asset.name)"
    }
}
gh release edit $tag -R $repo --draft=false --latest
