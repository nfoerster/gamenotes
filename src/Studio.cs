using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
#if !NET
using System.Web.Script.Serialization;
#endif

namespace GameNotes {
    // One instance per batch. Only send the note and a resized JPEG through stdin.
    sealed class Studio : IDisposable {
        readonly Process process;
        readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=32000000};
        public class Reply {public string text {get;set;} public string error {get;set;}}
        public Studio() {
#if NET
            string python=Environment.GetEnvironmentVariable("GAMENOTES_STUDIO_PYTHON") ??
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".unsloth/studio/unsloth_studio/bin/python");
#else
            string python=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                @".unsloth\studio\unsloth_studio\Scripts\python.exe");
#endif
            if(!File.Exists(python) || !File.Exists("Studio.py"))
                throw new IOException("Unsloth Studio or Studio.py is missing. See Guide.txt.");
            var info=new ProcessStartInfo(python,"-I -X utf8 -u Studio.py"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,RedirectStandardError=true
            };
            process=Process.Start(info);
            process.BeginErrorReadLine();
        }
        public string Generate(string instruction,string note,string image,CancellationToken cancel) {
            var bytes=Encoding.UTF8.GetBytes(json.Serialize(new {system=instruction,note=note,image=image})+"\n");
            var input=process.StandardInput.BaseStream;
            cancel.ThrowIfCancellationRequested();
            input.Write(bytes,0,bytes.Length);
            input.Flush();
            var timer=Stopwatch.StartNew();
            while(true) {
                var next=process.StandardOutput.ReadLineAsync();
                while(!next.Wait(200)) {
                    cancel.ThrowIfCancellationRequested();
                    if(timer.Elapsed.TotalMinutes>10) throw new TimeoutException("Unsloth Studio is not responding.");
                }
                string line=next.Result;
                if(line==null) throw new IOException("Unsloth Studio stopped. Check available memory and the model folder.");
                if(!line.StartsWith("GAMENOTES ",StringComparison.Ordinal)) continue;
                var reply=json.Deserialize<Reply>(line.Substring("GAMENOTES ".Length));
                if(!string.IsNullOrEmpty(reply.error)) throw new IOException("Unsloth · "+reply.error);
                if(string.IsNullOrWhiteSpace(reply.text)) throw new IOException("Unsloth returned no text.");
                return reply.text;
            }
        }
        public void Dispose() {
            try {
                try {process.StandardInput.Close();} catch(IOException) {}
                if(!process.WaitForExit(6000)) process.Kill();
            } catch(InvalidOperationException) {}
            finally {process.Dispose();}
        }
    }
}
