param([switch]$Test,[switch]$Package)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$flags=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/r:System.Web.Extensions.dll')
New-Item -ItemType Directory -Force -Path .build,app/Protokoll | Out-Null
if (($Test -or $Package) -and !(Test-Path app/libvosk.dll)) {throw 'Run .\restore.ps1 before -Test or -Package.'}
& $compiler @flags /target:winexe /win32icon:src\Spielnotiz.ico /out:.build\Spielnotiz.exe src\*.cs
if($LASTEXITCODE) {throw 'Build failed'}
if($Test) {
    & $compiler @flags /target:exe /main:Suite /out:.build\Suite.exe src\*.cs tests\Suite.cs
    if($LASTEXITCODE) {throw 'Test build failed'}
    if (!(Test-Path .build/speech8.wav)) {
        powershell.exe -NoProfile -File tests/Speak.ps1
        if($LASTEXITCODE) {throw 'Speech synthesis failed'}
    }
    & .\.build\Suite.exe
    if($LASTEXITCODE) {throw 'Audio test failed'}
    & .\.build\Suite.exe ui
    if($LASTEXITCODE) {throw 'UI test failed'}
}
$target=Join-Path $PSScriptRoot 'app\Spielnotiz.exe'
$compiled=Join-Path $PSScriptRoot '.build\Spielnotiz.exe'
if (Test-Path -LiteralPath $target) {
    $previous=Join-Path $PSScriptRoot ('.build\previous-'+[guid]::NewGuid().ToString('N')+'.exe')
    [IO.File]::Replace($compiled,$target,$previous)
} else { Copy-Item -LiteralPath $compiled -Destination $target }
if($Package) {
    # Never distribute user settings, logs, screenshots or audio.
    $files=@('Spielnotiz.exe','Anleitung.txt','Apache-2.0.txt','Drittanbieter.txt',
        'Qwen-4-Chat.cmd','Studio.py','Unsloth-Studio.cmd','Ollama-Chat.cmd',
        'Lizenzen/GCC-exception.txt','Lizenzen/GPL-3.0.txt','Lizenzen/winpthreads.txt',
        'Whisper/openai-license.txt','Whisper/whisper-license.txt')
    foreach($line in Get-Content runtime.sha256) {
        $hash,$name=$line -split '  ',2
        if ((Get-FileHash -LiteralPath "app/$name").Hash -ne $hash) {throw "Unexpected file: $name. Run restore.ps1."}
        $files+=$name
    }
    tar.exe -a -cf Spielnotiz-Windows-x64.zip -C app @files
    if($LASTEXITCODE) {throw 'Packaging failed'}
    $zip='Spielnotiz-Windows-x64.zip'
    ((Get-FileHash $zip).Hash.ToLowerInvariant()+'  '+$zip) | Set-Content "$zip.sha256" -Encoding ASCII
}
