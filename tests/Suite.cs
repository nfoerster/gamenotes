using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using GameNotes;

class Suite {
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("winmm")] static extern int waveInOpen(IntPtr h,uint id,byte[] format,IntPtr cb,IntPtr instance,uint flags);
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr mode);
    static string root,tmp;
    static int starts,saves;
    static void Check(bool success,string what) {
        if(!success) throw new Exception("FAIL "+what);
        Console.WriteLine("OK "+what);
    }
    static void Say(Recorder recorder,params int[] indices) {
        foreach(int i in indices) {
            var data=File.ReadAllBytes(Path.Combine(tmp,"speech"+i+".wav"));
            int offset=System.Text.Encoding.ASCII.GetString(data).IndexOf("data")+8;
            Check(offset>7 && BitConverter.ToInt32(data,24)==16000,"16 kHz sample "+i);
            for(int j=offset;j<data.Length+51200;j+=3200) {
                var chunk=new byte[3200];
                if(j<data.Length) Array.Copy(data,j,chunk,0,Math.Min(data.Length-j,chunk.Length));
                recorder.Feed(chunk);
            }
        }
    }
    static string Capture(string path) {
        using(var b=new Bitmap(320,180)) {
            using(var g=Graphics.FromImage(b)) g.Clear(Color.SeaGreen);
            b.Save(path,System.Drawing.Imaging.ImageFormat.Png);
        }
        return "Test window";
    }
    static void Changed(bool active,string note) {
        if(active) starts++;
        else {saves++;Console.WriteLine("=> "+note);}
    }
    [STAThread] static int Main(string[] args) {
        try {
            tmp=Path.GetFullPath(".build");
            root=Path.Combine(tmp,"test-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
            Directory.SetCurrentDirectory("app");
            Console.WriteLine("Device count: "+(Microphone.Names().Length-1));
            if(args.Contains("qwen")) {
                string folder=Path.Combine(tmp,args.Contains("server")?"studio-server-sample":"qwen-sample");
                string model=args.Contains("studio")?Qwen.Unsloth:args.Contains("compact")?Qwen.Compact:Qwen.Large;
                var test=new Qwen(model,System.Threading.CancellationToken.None);
                var drafts=test.Run(folder,Console.WriteLine);
                string file=Directory.GetFiles(drafts,"*.md").Single();
                var result=File.ReadAllText(file);
                Console.WriteLine(result);
                Check(result.Contains(model) && result.Contains("[Screenshot]") && result.Length>240,"draft with media");
                var before=File.GetLastWriteTimeUtc(file);
                test.Run(folder,Console.WriteLine);
                Check(before==File.GetLastWriteTimeUtc(file),"no duplicate or overwrite");
                return 0;
            }
            if(args.Contains("capture")) {
                SetProcessDpiAwarenessContext(new IntPtr(-4));
                // WAVE_FORMAT_QUERY does not open the microphone.
                Check(waveInOpen(IntPtr.Zero,uint.MaxValue,new byte[]{1,0,1,0,128,62,0,0,0,125,0,0,2,0,16,0,0,0},
                    IntPtr.Zero,IntPtr.Zero,1)==0,"default input supports 16 kHz");
                using(var window=new Form{Text="GameNotes Test",ClientSize=new Size(320,180),BackColor=Color.SeaGreen,
                    StartPosition=FormStartPosition.Manual,Location=new Point(75,85),TopMost=true}) {
                    window.Paint+=delegate(object sender,PaintEventArgs e) {
                        e.Graphics.FillRectangle(Brushes.Red,0,0,100,180);
                        e.Graphics.FillRectangle(Brushes.Lime,100,0,120,180);
                        e.Graphics.FillRectangle(Brushes.Blue,220,0,100,180);
                    };
                    window.Show();window.Refresh();
                    for(int i=0;i<32;i++) { Application.DoEvents();System.Threading.Thread.Sleep(35); }
                    Console.WriteLine("Test window focused: "+(GetForegroundWindow()==window.Handle));
                    Console.WriteLine("Bounds: "+ScreenGrab.ClientArea(window.Handle));
                    using(var image=ScreenGrab.ReadArea(ScreenGrab.ClientArea(window.Handle))) {
                        Check(image.Size==window.ClientSize,"client bounds");
                        int matches=0;
                        foreach(int x in new[]{40,160,280}) foreach(int y in new[]{32,90,148}) {
                            Color c=image.GetPixel(x,y);
                            int[] channels={c.R,c.G,c.B};
                            int dominant=x==40 ? 0 : x==160 ? 1 : 2;
                            if(channels[dominant]>channels[(dominant+1)%3]+20 &&
                               channels[dominant]>channels[(dominant+2)%3]+20) matches++;
                        }
                        Console.WriteLine("Pattern hits: "+matches);
                        Check(matches>=7,"expected test color");
                    }
                }
                return 0;
            }
            if(args.Contains("ui")) {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var previous=SessionLog.Create(root,new DateTime(2026,12,24,10,0,0));
                File.AppendAllText(previous.FileName,"## Test · 20261224-100001-000\r\n");
                var latest=SessionLog.Create(root,new DateTime(2026,12,24,11,0,0));
                using(var window=new Dashboard(true,root)) {
                    window.StartPosition=FormStartPosition.Manual;
                    window.Location=new Point(-16000,-16000);
                    window.Show();
                    Application.DoEvents();
                    Check(window.Text=="GameNotes" && window.Controls.OfType<Label>().Any(c=>c.Text=="GameNotes"),"GameNotes title and header");
                    var picker=window.Controls.OfType<ComboBox>().Single(c=>c.SelectedItem is SessionLog);
                    Check(window.Controls.OfType<ComboBox>().Any(c=>c.Text=="English"),"English by default");
                    var drafts=window.Controls.OfType<Button>().Single(c=>c.Text=="Create drafts");
                    Check(((SessionLog)picker.SelectedItem).Folder==latest.Folder && !drafts.Enabled,"newest session selected, no drafts for empty log");
                    picker.SelectedIndex=1;
                    Check(((SessionLog)picker.SelectedItem).Folder==previous.Folder && drafts.Enabled,"select previous session for drafts");
                    using(var s=File.Create(Path.Combine(tmp,"icon.ico"))) window.Icon.Save(s);
                    foreach(var name in new[]{"idle","ready","active"}) {
                        if(name=="ready") {
                            picker.Visible=false;
                            typeof(Dashboard).GetMethod("Options",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(window,new object[]{false});
                            typeof(Dashboard).GetMethod("Ready",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(window,null);
                        }
                        if(name=="active") typeof(Dashboard).GetMethod("Changed",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(window,new object[]{true,null});
                        using(var b=new Bitmap(window.Width,window.Height)) {
                            window.DrawToBitmap(b,new Rectangle(Point.Empty,window.Size));
                            b.Save(Path.Combine(tmp,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
                Console.WriteLine("UI OK");
                return 0;
            }
            using(var english=new Speech("en","feedback","stop")) {
                var log=SessionLog.Create(Path.Combine(root,"English"),DateTime.Now);
                var recorder=new Recorder(english,log,"feedback","stop",Capture,delegate {});
                Say(recorder,9);
                Check(recorder.Recording,"English start command");
                Say(recorder,10,11);
                Check(!recorder.Recording && log.Count()==1,"English stop command");
                string note=File.ReadAllText(log.FileName);
                Check(note.Contains("Whisper Small") && note.Contains("**Observation**") &&
                    note.ToLowerInvariant().Contains("screen") && !Regex.IsMatch(note,@"(?i)\b(feedback|stop)\b"),"English transcription and command removal");
            }
            using(var speech=new Speech("de","feedback","stop","notiz","ende")) {
                string parent=root;
                var start=new DateTime(2026,12,24,15,30,0);
                var session=SessionLog.Create(parent,start);
                root=session.Folder;
                Check(session.Count()==0 && Directory.Exists(Path.Combine(root,"Screenshots")) && Directory.Exists(Path.Combine(root,"Audio")),"new session layout");
                int written=0;
                using(var queue=new Transcripts(note=>{Console.WriteLine("Saved "+note);written++;})) {
                var recorder=new Recorder(speech,session,"feedback","stop",Capture,Changed,queue);
                Say(recorder,3,5);
                Check(starts==0 && Directory.GetFiles(root,"*",SearchOption.AllDirectories).Length==1,"only markdown before trigger");
                Say(recorder,0);
                Check(starts==1 && recorder.Recording,"feedback");
                Say(recorder,1,5);
                Check(starts==1 && recorder.Recording,"two phrases");
                Say(recorder,2);
                Check(!recorder.Recording && saves==1,"stopp");
                Say(recorder,4);
                Check(!recorder.Recording && saves==2,"one utterance");
                recorder.Toggle();
                Say(recorder,1);
                recorder.Toggle();
                Check(saves==3 && !recorder.Recording,"manual toggle");
                recorder=new Recorder(speech,session,"notiz","ende",Capture,Changed,queue);
                Say(recorder,6,5,7);
                Check(saves==4 && !recorder.Recording,"custom words");
                recorder=new Recorder(speech,session,"notiz","ende",path=>{throw new IOException("Synthetic failure");},Changed,queue);
                recorder.Toggle();
                Say(recorder,5);
                recorder.Close("Session ended");
                Check(saves==5 && !recorder.Recording,"close while recording");
                }
                Check(written==5,"drain background queue");
                string log=File.ReadAllText(Path.Combine(root,"Findings.md"));
                Check(session.Count()==5,"five notes grouped in one session");
                var next=SessionLog.Create(parent,start);
                Check(next.Folder!=root && next.Count()==0,"unique folder even for identical start time");
                var second=new Recorder(speech,next,"feedback","stop",Capture,Changed);
                second.Toggle();
                Say(second,1,8);
                Check(!second.Recording && saves==6,"spoken Stop with new default");
                Check(next.Count()==1 && File.ReadAllText(session.FileName)==log,"second session isolated");
                string body=File.ReadAllText(next.FileName);
                string id=Path.GetFileNameWithoutExtension(Directory.GetFiles(Path.Combine(next.Folder,"Screenshots"),"*.png").Single());
                Check(Qwen.MediaLink(next.Folder,body,id,true)=="Screenshots/"+id+".png" &&
                    Qwen.MediaLink(next.Folder,body,id,false)=="Audio/"+id+".wav","draft media in second session");
                string legacy=body.Replace("Screenshots/","Medien/").Replace("Audio/","Medien/");
                File.WriteAllText(Path.Combine(parent,"Findings.md"),legacy);
                Directory.CreateDirectory(Path.Combine(parent,"Medien"));
                File.Copy(Path.Combine(next.Folder,"Screenshots",id+".png"),Path.Combine(parent,"Medien",id+".png"));
                Check(Qwen.MediaLink(parent,legacy,id,true)=="Medien/"+id+".png" &&
                    Qwen.MediaLink(parent,legacy,id,false)==null,"legacy screenshot and missing audio");
                Check(SessionLog.List(parent).Select(s=>s.Folder).SequenceEqual(new[]{next.Folder,root,parent}),"reopen newest first with legacy last");
                var legacyRoot=Path.Combine(parent,"Protokoll");
                var oldSession=Path.Combine(legacyRoot,"Sitzung_2026-12-23_09-30-00");
                Directory.CreateDirectory(oldSession);
                File.WriteAllText(Path.Combine(oldSession,"Findings.md"),legacy);
                File.WriteAllText(Path.Combine(legacyRoot,"Findings.md"),legacy);
                var combined=SessionLog.List(parent,legacyRoot);
                Check(combined.Length==5 && combined[0].Folder==next.Folder &&
                    combined[2].Folder==oldSession && combined[2].ToString().StartsWith("Session ") &&
                    combined[4].Folder==legacyRoot,"English session picker includes previous app layouts");
                Check(Regex.Matches(log,"Whisper Small").Count==5,"Whisper transcripts");
                log=log.ToLowerInvariant();
                Check(log.Contains("synthetic failure") && log.Contains("lager") && log.Contains("bildschirm") && log.Contains("wasser"),"text and screenshot failure");
                Check(!Regex.IsMatch(log.ToLowerInvariant(),@"\b(feedback|stopp?|shop)\b"),"commands stripped");
                var links=Regex.Matches(log,@"\(((?:screenshots|audio)/[^)]+)\)");
                Check(links.Count==9,"five wav and four png");
                foreach(Match m in links) {
                    var path=Path.Combine(root,m.Groups[1].Value);
                    if(path.EndsWith(".wav")) {
                        byte[] bytes=File.ReadAllBytes(path);
                        Check(bytes.Length>32000 && BitConverter.ToInt32(bytes,40)==bytes.Length-44,"WAV "+path);
                    } else using(var b=new Bitmap(path)) Check(b.Width==320 && b.Height==180,"PNG link");
                }
            }
            return 0;
        } catch(Exception e) {Console.WriteLine(e);return 1;}
    }
}
