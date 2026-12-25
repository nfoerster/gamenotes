using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
#if !NET
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
#endif

namespace GameNotes {
#if !NET
    static class ScreenGrab {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int left,top,right,bottom; }
        [DllImport("user32")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] static extern bool GetClientRect(IntPtr h,out Rect r);
        [DllImport("user32")] static extern bool ClientToScreen(IntPtr h,ref Point p);
        [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder title,int length);
        public static string Capture(string path,bool monitor) {
            var h=GetForegroundWindow();
            if(h==IntPtr.Zero) throw new IOException("No active window");
            var title=new StringBuilder(240);
            GetWindowText(h,title,title.Capacity);
            Rectangle area=monitor ? Screen.FromHandle(h).Bounds : ClientArea(h);
            if(area.Width<1 || area.Height<1 || GetForegroundWindow()!=h)
                throw new IOException("Window hidden or focus changed");
            using(var bmp=ReadArea(area)) {
                bmp.Save(path,ImageFormat.Png);
                bool dark=true;
                for(int y=0;y<area.Height && dark;y+=Math.Max(1,area.Height/30))
                    for(int x=0;x<area.Width;x+=Math.Max(1,area.Width/40)) {
                        var c=bmp.GetPixel(x,y);
                        if(Math.Max(c.R,Math.Max(c.G,c.B))>10) {dark=false;break;}
                    }
                return (title.Length==0?"Untitled window":title.ToString())+" · "+area.Width+" × "+area.Height+
                    (dark?" · Image is very dark. Try borderless windowed mode":"");
            }
        }
        internal static Rectangle ClientArea(IntPtr h) {
            Rect r;
            var origin=Point.Empty;
            if(!GetClientRect(h,out r) || !ClientToScreen(h,ref origin))
                throw new IOException("Window area unavailable");
            return Rectangle.Intersect(SystemInformation.VirtualScreen,new Rectangle(origin,new Size(r.right,r.bottom)));
        }
        internal static Bitmap ReadArea(Rectangle area) {
            var bmp=new Bitmap(area.Width,area.Height,PixelFormat.Format24bppRgb);
            try {
                using(var g=Graphics.FromImage(bmp)) g.CopyFromScreen(area.Location,Point.Empty,area.Size);
                return bmp;
            } catch {bmp.Dispose();throw;}
        }
    }

#endif
    sealed class Finding {
        public readonly DateTimeOffset Time=DateTimeOffset.Now;
        public readonly List<string> Sentences=new List<string>();
        public readonly string Id;
        readonly string root,context,wav,png,trigger,language;
        readonly FileStream audio;
        readonly bool image;
        public double Seconds {get {return (audio.Length-44)/32000.0;}}
        public Finding(string folder,string lang,string source,Func<string,string> grab) {
            root=folder; language=lang; trigger=source;
            Id=Time.ToString("yyyyMMdd-HHmmss-fff");
            wav="Audio/"+Id+".wav";
            png="Screenshots/"+Id+".png";
            audio=new FileStream(Path.Combine(root,wav),FileMode.CreateNew,FileAccess.Write,FileShare.Read);
            try { Wave.Header(audio); }
            catch { audio.Dispose();throw; }
            try { context=grab(Path.Combine(root,png));image=true; }
            catch(Exception e) { context="Screenshot failed · "+e.Message; }
        }
        public void Add(byte[] chunk) {
            long previous=audio.Length;
            audio.Write(chunk,0,chunk.Length);
            if(previous/32000!=audio.Length/32000) Wave.Header(audio);
        }
        static string Escape(string value) {
            return value.Replace("\r"," ").Replace("\n"," ").Replace("&","&amp;").Replace("<","&lt;")
                .Replace(">","&gt;").Replace("\\","\\\\").Replace("[","\\[").Replace("]","\\]").Replace("\u0060","\\\u0060").Replace("*","\\*");
        }
        public string Save(string reason,string begin,string end,Transcripts queue) {
            double length=Seconds;
            using(audio) Wave.Header(audio);
            Func<string> job=()=>Write(length,reason,trigger=="Voice command"?begin:null,reason=="Voice command"?end:null);
            if(queue==null) return job();
            queue.Add(job);
            return "Saved · Whisper is transcribing…";
        }
        string Write(double length,string reason,string begin,string end) {
            string note="";
            try {note=Whisper.Recognize(Path.Combine(root,wav),language,begin,end);}
            catch(Exception) { /* Fall back to the streaming transcript. */ }
            bool fallback=string.IsNullOrWhiteSpace(note);
            if(fallback) note=Sentences.Count==0?"No speech detected. Check the audio recording.":string.Join(" ",Sentences);
            string log=Path.Combine(root,"Findings.md");
            var md=new StringBuilder();
            if(!File.Exists(log) || new FileInfo(log).Length==0)
                md.AppendLine("# Playtest notes").AppendLine().AppendLine("Automatically transcribed. Check the audio recording if anything is unclear.").AppendLine();
            md.AppendLine("## "+Time.ToString("yyyy-MM-dd · HH:mm:ss zzz")+" · "+Id)
                .AppendLine().AppendLine("- Window · "+Escape(context))
                .AppendLine("- Recording · "+length.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" s · "+trigger+" → "+reason)
                .AppendLine("- Transcript · "+(fallback?"Vosk (fallback)":"Whisper Small"))
                .AppendLine("- "+(image?"[Screenshot]("+png+") · ":"")+"[Audio]("+wav+")")
                .AppendLine().AppendLine("**Observation**").AppendLine().AppendLine(note).AppendLine();
            try { File.AppendAllText(log,md.ToString(),new UTF8Encoding(false)); }
            catch(IOException) {
                File.WriteAllText(Path.Combine(root,Id+".md"),md.ToString(),new UTF8Encoding(false));
                throw new IOException("Findings.md is locked. Saved the note separately as "+Id+".md");
            }
            return (!image || context.Contains("Image is very dark")?context+" · ":"")+(fallback?"Vosk · ":"")+note;
        }
    }

    // One instance per listening session. All changes happen on the audio thread.
    sealed class Recorder {
        readonly string start,stop,root;
        readonly Speech speech;
        readonly Transcripts queue;
        readonly Func<string,string> grab;
        readonly Action<bool,string> state;
        readonly Queue<byte[]> tail=new Queue<byte[]>();
        Finding current;
        bool first;
        public bool Recording {get {return current!=null;}}
        public double Seconds {get {return Recording ? current.Seconds : 0;}}
        public Recorder(Speech engine,SessionLog session,string begin,string end,Func<string,string> capture,Action<bool,string> onChange,Transcripts transcripts=null) {
            queue=transcripts;
            speech=engine; root=session.Folder; start=begin; stop=end; grab=capture; state=onChange;
        }
        static string[] Words(string line) {return (line??"").Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);}
        bool IsStop(string word) {return word==stop || ((stop=="stop" || stop=="stopp") && (word=="stopp" || word=="stop"));}
        void Begin(bool spoken) {
            current=new Finding(root,speech.Language,spoken?"Voice command":"Button or shortcut",grab);
            first=spoken;
            if(spoken) foreach(var chunk in tail) current.Add(chunk);
            tail.Clear();
            state(true,null);
        }
        void End(string reason) {
            var finding=current;
            current=null;
            first=false;
            tail.Clear();
            state(false,finding.Save(reason,start,stop,queue));
        }
        public void Feed(byte[] chunk) {
            if(Recording) current.Add(chunk);
            else {
                tail.Enqueue(chunk);
                if(tail.Count>5) tail.Dequeue();
            }
            Speech.Result result=speech.Feed(chunk);
            if(result.partial!=null) {
                if(!Recording && Words(result.partial).Contains(start)) Begin(true);
            } else FinishPhrase(result,true);
            if(Recording && Seconds>=600) Close("Time limit");
        }
        void FinishPhrase(Speech.Result result,bool commands) {
            var list=result.alternatives;
            if(list==null || list.Length==0) {first=false;return;}
            var words=Words(list[0].text);
            if(commands && !Recording && words.Contains(start)) Begin(true);
            if(!Recording) return;
            int from=first ? Array.IndexOf(words,start)+1 : 0;
            first=false;
            bool ending=commands && words.Length>from && IsStop(words.Last());
            // "Stopp" and "Shop" can score almost identically in German.
            if(commands && !ending && words.Length>from && (stop=="stop" || stop=="stopp")
                && new[]{"shop","top","stock","job","stab"}.Contains(words.Last())) {
                ending=list.Skip(1).Any(alt=>list[0].confidence-alt.confidence<3.0 && IsStop(Words(alt.text).LastOrDefault()));
            }
            string text=string.Join(" ",words.Skip(from).Take(words.Length-from-(ending?1:0)));
            if(text.Length>0) current.Sentences.Add(char.ToUpper(text[0])+text.Substring(1)+".");
            if(ending) End("Voice command");
        }
        public void Toggle() {
            if(Recording) Close("Button or shortcut");
            else { speech.Flush();Begin(false); }
        }
        public void Close(string reason) {
            if(!Recording) return;
            try { FinishPhrase(speech.Flush(),false); }
            finally { End(reason); }
        }
    }
}
