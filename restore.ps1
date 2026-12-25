# Download public dependencies only. Existing verified downloads can be reused offline.
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
New-Item -ItemType Directory -Force -Path .build,app/Whisper | Out-Null
function Get-VerifiedDependency($name,$url,$sha256) {
    $file=Join-Path $PSScriptRoot ".build/$name"
    if (!(Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file).Hash -ne $sha256) {
        Write-Host "Downloading $name"
        curl.exe --fail --location --retry 3 --proto '=https' --output $file $url
        if ($LASTEXITCODE) {throw "Download failed: $name"}
        if ((Get-FileHash -LiteralPath $file).Hash -ne $sha256) {throw "Checksum mismatch: $name"}
    }
}
Get-VerifiedDependency 'vosk.zip' 'https://files.pythonhosted.org/packages/c0/4c/deb0861f7da9696f8a255f1731bb73e9412cca29c4b3888a3fcb2a930a59/vosk-0.3.45-py3-none-win_amd64.whl' '6994ddc68556c7e5730c3b6f6bad13320e3519b13ce3ed2aa25a86724e7c10ac'
Get-VerifiedDependency 'en.zip' 'https://alphacephei.com/vosk/models/vosk-model-small-en-us-0.15.zip' '30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498'
Get-VerifiedDependency 'de.zip' 'https://alphacephei.com/vosk/models/vosk-model-small-de-0.15.zip' 'b7e53c90b1f0a38456f4cd62b366ecd58803cd97cd42b06438e2c131713d5e43'
Get-VerifiedDependency 'whisper.zip' 'https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip' 'ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b'
Get-VerifiedDependency 'ggml-small-q5_1.bin' 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin' 'ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb'

tar.exe -xf .build/vosk.zip -C app --strip-components 1 'vosk/*.dll'
if ($LASTEXITCODE) {throw 'Vosk extraction failed'}
tar.exe -xf .build/en.zip -C app
if ($LASTEXITCODE) {throw 'English model extraction failed'}
tar.exe -xf .build/de.zip -C app
if ($LASTEXITCODE) {throw 'German model extraction failed'}
tar.exe -xf .build/whisper.zip -C app/Whisper --strip-components 1 'Release/ggml*.dll' 'Release/whisper.dll' 'Release/whisper-cli.exe'
if ($LASTEXITCODE) {throw 'Whisper extraction failed'}
Copy-Item -LiteralPath .build/ggml-small-q5_1.bin -Destination app/Whisper
foreach($line in Get-Content runtime.sha256) {
    $hash,$name=$line -split '  ',2
    if ((Get-FileHash -LiteralPath "app/$name").Hash -ne $hash) {throw "Checksum mismatch: $name"}
}
Write-Host 'Runtime verified.'
