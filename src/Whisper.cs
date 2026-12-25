using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace GameNotes {
    // The microphone never waits for a transcript. Closing a session drains the queue.
    sealed class Transcripts : IDisposable {
        readonly BlockingCollection<Action> tasks=new BlockingCollection<Action>();
        readonly Thread writer;
        readonly Action<string> done;
        Exception error;
        public Transcripts(Action<string> onDone) {
            done=onDone;
            writer=new Thread(Work){IsBackground=true};
            writer.Start();
        }
        void Work() {
            foreach(var job in tasks.GetConsumingEnumerable()) {
                try {job();}
                catch(Exception e) {error=e;done("Save failed · "+e.Message);}
            }
        }
        public void Add(Func<string> job) {tasks.Add(delegate {done(job());});}
        public void Dispose() {
            tasks.CompleteAdding();
            writer.Join();
            tasks.Dispose();
            if(error!=null) throw new IOException(error.Message,error);
        }
    }

    static class Whisper {
        public static string Recognize(string wave,string language,string begin,string end) {
            string dir=Path.GetFullPath("Whisper");
            string exe=Path.Combine(dir,Path.DirectorySeparatorChar=='/'?"whisper-cli":"whisper-cli.exe");
#if NET
            if(OperatingSystem.IsMacOS()) exe=Path.Combine(AppContext.BaseDirectory,"whisper-cli");
#endif
            if(!File.Exists(exe) || !File.Exists(Path.Combine(dir,"ggml-small-q5_1.bin"))) return "";
            var info=new ProcessStartInfo(exe,"-m ggml-small-q5_1.bin -l "+language+" -t 4 -bs 1 -bo 1 -nt -ng -np -f \""+Path.GetFullPath(wave)+"\""){
                WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,RedirectStandardError=true
            };
            using(var p=Process.Start(info)) {
                var output=p.StandardOutput.ReadToEndAsync();
                var errors=p.StandardError.ReadToEndAsync();
                try {p.PriorityClass=ProcessPriorityClass.BelowNormal;} catch(Exception) {}
                if(!p.WaitForExit(300000)) {p.Kill();return "";}
                errors.Wait();
                if(p.ExitCode!=0) return "";
                string text=Regex.Replace(output.Result,@"\s+"," ").Trim();
                if(begin!=null) text=Regex.Replace(text,@"^"+Regex.Escape(begin)+@"\b[\s.,!?…:–-]*","",RegexOptions.IgnoreCase);
                if(end!=null) {
                    string pattern=end=="stopp" || end=="stop" ? "stopp?" : Regex.Escape(end);
                    text=Regex.Replace(text,@"(?i)\b"+pattern+@"[\s.,!?…]*$","").TrimEnd(' ',',','-');
                }
                return text.Trim();
            }
        }
    }
}
