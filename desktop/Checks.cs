using SkiaSharp;

namespace GameNotes;

static class Checks {
    static void Check(bool success,string what) {
        if(!success) throw new InvalidOperationException(what);
        Console.WriteLine("OK "+what);
    }
    public static int Run(string sample) {
        var temp=Directory.CreateTempSubdirectory("gamenotes-");
        try {return RunIn(temp.FullName,sample);} finally {temp.Delete(true);}
    }
    static int RunIn(string dir,string sample) {
        Check(Platform.Inputs().Length>0,"audio backend loaded");
        var first=SessionLog.Create(dir,DateTime.Now);
        var second=SessionLog.Create(dir,DateTime.Now);
        using(var model=new Speech("de","feedback","stop")) {
            model.Feed(new byte[3200]); model.Flush();
        }
        Check(first.Folder!=second.Folder && SessionLog.List(dir).Length==2,"two sessions and German Vosk");
        using var speech=new Speech("en","feedback","stop");
        var wav=File.ReadAllBytes(sample);
        int start=System.Text.Encoding.ASCII.GetString(wav).IndexOf("data",StringComparison.Ordinal)+8;
        Check(start>7 && BitConverter.ToInt32(wav,24)==16000,"16 kHz fixture");
        using(var queue=new Transcripts(Console.WriteLine)) {
            var recorder=new Recorder(speech,first,"feedback","stop",path=>{
                using var bitmap=new SKBitmap(320,180);
                bitmap.Erase(SKColors.Teal);
                using var png=bitmap.Encode(SKEncodedImageFormat.Png,100);
                File.WriteAllBytes(path,png.ToArray());
                return "Test window";
            },delegate {},queue);
            recorder.Toggle();
            for(int i=start;i<wav.Length;i+=3200)
                recorder.Feed(wav[i..Math.Min(wav.Length,i+3200)]);
            recorder.Close("Session ended");
        }
        string text=File.ReadAllText(first.FileName);
        Check(first.Count()==1 && second.Count()==0 && text.Contains("Whisper Small") &&
            text.Contains("country",StringComparison.OrdinalIgnoreCase),"English Whisper and queue drain");
        var id=Path.GetFileNameWithoutExtension(Directory.GetFiles(Path.Combine(first.Folder,"Audio")).Single());
        Check(Qwen.MediaLink(first.Folder,text,id,true)!=null && Qwen.MediaLink(first.Folder,text,id,false)!=null,
            "screenshot and WAV links");
        if(OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("GN_TEST_X11")=="1") {
            Check(Platform.gn_bind()==1,"X11 shortcut");
            Platform.gn_release();
            Platform.Capture(Path.Combine(dir,"display.png"),true);
            Check(File.Exists(Path.Combine(dir,"display.png")),"X11 capture on virtual display");
        }
        return 0;
    }
}
