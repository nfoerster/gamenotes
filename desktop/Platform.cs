using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace GameNotes;

// Match the JSON contract of the .NET Framework client in the shared recorder.
sealed class JavaScriptSerializer {
    public int MaxJsonLength {get;set;} = 2097152;
    public string Serialize(object value) => JsonSerializer.Serialize(value);
    public T Deserialize<T>(string text) => text.Length <= MaxJsonLength ?
        JsonSerializer.Deserialize<T>(text) : throw new IOException("Unexpectedly large response.");
}

static class Platform {
    const string Lib = "gnplatform";
    public static bool Mac => OperatingSystem.IsMacOS();
    public static bool Wayland => OperatingSystem.IsLinux() &&
        (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
         Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland");
    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"GameNotes");
    public static string Sessions => Path.Combine(Home,"Sessions");

    [DllImport(Lib)] static extern int gn_devices();
    [DllImport(Lib)] static extern IntPtr gn_name(int id);
    [DllImport(Lib)] public static extern int gn_start(int id,int chime);
    [DllImport(Lib)] public static extern void gn_stop();
    [DllImport(Lib)] public static extern int gn_read([Out] byte[] pcm);
    [DllImport(Lib)] public static extern void gn_chime(int direction);
    [DllImport(Lib)] public static extern int gn_bind();
    [DllImport(Lib)] public static extern void gn_release();
    [DllImport(Lib)] public static extern int gn_pressed();
    [DllImport(Lib)] public static extern int gn_allow_screen();
    [DllImport(Lib)] static extern int gn_allow_mic();
    [DllImport(Lib)] static extern int gn_window([Out] byte[] title,int size);
    [DllImport(Lib)] static extern int gn_capture(string file,int full,[Out] byte[] title,int size);

    public static string[] Inputs() {
        var list = new List<string>{"Default microphone"};
        int n = gn_devices();
        for (int i=0;i<n;i++) list.Add(Marshal.PtrToStringUTF8(gn_name(i)) ?? $"Input {i+1}");
        return list.ToArray();
    }
    static void Run(string file,params string[] args) {
        var info = new ProcessStartInfo(file){UseShellExecute=false};
        foreach (string arg in args) info.ArgumentList.Add(arg);
        using var p = Process.Start(info);
        if (!p.WaitForExit(6000)) {p.Kill(); throw new IOException("Screen capture timed out.");}
        if (p.ExitCode!=0) throw new IOException("Screen capture failed. Check screen recording permissions.");
    }
    public static string Capture(string path,bool full) {
        byte[] title = new byte[512];
        if (Mac) {
            if (full) Run("/usr/sbin/screencapture","-x","-m",path);
            else {
                int id = gn_window(title,title.Length);
                if (id<=0) throw new IOException("No visible window.");
                Run("/usr/sbin/screencapture","-x","-o","-l"+id,path);
            }
        } else if (Wayland) {
            if (!full) throw new IOException("Window capture unavailable on Wayland.");
            if (File.Exists("/usr/bin/spectacle")) Run("/usr/bin/spectacle","-b","-n","-f","-o",path);
            else if (File.Exists("/usr/bin/grim")) Run("/usr/bin/grim",path);
            else if (File.Exists("/usr/bin/gnome-screenshot")) Run("/usr/bin/gnome-screenshot","-f",path);
            else throw new IOException("Install a compatible Wayland capture tool or use X11.");
        } else if (gn_capture(path,full?1:0,title,title.Length)==0) {
            throw new IOException("No visible X11 window or display.");
        }
        using var png = SkiaSharp.SKCodec.Create(path) ?? throw new IOException("No image returned.");
        string name = Encoding.UTF8.GetString(title).TrimEnd('\0');
        if (name.Length==0) name = full ? (Mac?"Main display":"Desktop") : "Active window";
        return $"{name} · {png.Info.Width} × {png.Info.Height}";
    }

    public static void Listen(SessionLog log, string language, string start, string stop, bool full,
        int input, bool chimes, CancellationToken token, Func<bool> toggle, Action ready,
        Action<int,int> meter, Action<bool,string> state, Action<string> saved) {
        if (Mac && gn_allow_mic()==0)
            throw new IOException("Allow GameNotes to use the microphone in System Settings → Privacy & Security.");
        using var speech = new Speech(language,start,stop);
        if (token.IsCancellationRequested) return;
        using var queue = new Transcripts(saved);
        if (gn_start(input,chimes?1:0)==0)
            throw new IOException("Could not open the microphone. Check access and choose an input.");
        var recorder = new Recorder(speech,log,start,stop,p=>Capture(p,full),(active,message)=>{
            if(chimes) gn_chime(active?1:-1);
            state(active,message);
        },queue);
        try {
            ready();
            var timer = Stopwatch.StartNew();
            while (!token.IsCancellationRequested) {
                if(toggle()) recorder.Toggle();
                byte[] chunk = new byte[3200];
                int result;
                while ((result=gn_read(chunk))==0 && !token.IsCancellationRequested) {
                    if(timer.Elapsed.TotalSeconds>5) throw new IOException("No audio signal. Check your microphone.");
                    Thread.Sleep(10);
                }
                if(result<0) throw new IOException("Audio buffer full. Please restart the session.");
                if(result==0) break;
                timer.Restart();
                int peak = 0;
                for(int i=0;i<chunk.Length;i+=2)
                    peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(chunk,i)));
                recorder.Feed(chunk);
                meter((int)(100*Math.Sqrt(peak/32768.0)),(int)recorder.Seconds);
            }
        } finally {
            gn_stop();
            recorder.Close(token.IsCancellationRequested?"Session ended":"Interrupted");
        }
    }
}
