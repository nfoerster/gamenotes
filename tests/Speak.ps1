$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Speech
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$s.GetInstalledVoices() | ForEach-Object {$_.VoiceInfo.Name}
$s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Female,[System.Speech.Synthesis.VoiceAge]::Adult,0,[cultureinfo]'de-DE')
$s.Voice.Name
$f=New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,[System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,[System.Speech.AudioFormat.AudioChannel]::Mono)
@("Feedback","Wenn ich hier auf das Lager klicke bleibt das Fenster leer","Stopp","Hier ist ein Baum und ich gehe nach links","Feedback. Der Bildschirm ist schwarz. Stopp.","Das ist ein Fehler beim Transport von Wasser","Notiz","Ende","Stop") | ForEach-Object -Begin {$i=0} -Process {
$s.SetOutputToWaveFile((Join-Path $PWD (".build\speech"+$i+".wav")),$f)
$s.Speak($_)
$s.SetOutputToNull()
$i++ }
$s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Female,[System.Speech.Synthesis.VoiceAge]::Adult,0,[cultureinfo]'en-US')
@("Feedback","When I click the button the screen turns black","Stop") | ForEach-Object -Begin {$i=9} -Process {
    $s.SetOutputToWaveFile((Join-Path $PWD (".build\speech"+$i+".wav")),$f)
    $s.Speak($_)
    $s.SetOutputToNull()
    $i++
}
$s.Dispose()
