using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Spielnotiz {
    static class Program {
        [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr mode);
        [STAThread] static void Main() {
            Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch(EntryPointNotFoundException) {}
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool owner;
            using(var mutex=new Mutex(true,@"Local\SpielnotizDesktop_V1",out owner)) {
                if(!owner) { MessageBox.Show("Spielnotiz is already running. Click the tray icon to open it. To update, select Exit in the tray menu and restart the app.","Spielnotiz"); return; }
                Application.Run(new Dashboard());
            }
        }
    }

    sealed class Meter : Control {
        public int Level;
        public Color Accent;
        public Meter() { DoubleBuffered=true; }
        protected override void OnPaint(PaintEventArgs e) {
            for(int i=0;i<48;i++) {
                using(var b=new SolidBrush(i*100<Level*48 ? Accent : Color.FromArgb(52,69,85))) {
                    float step=Width/48f;
                    e.Graphics.FillRectangle(b,i*step,0,step*.68f,Height);
                }
            }
        }
    }

    sealed class Dashboard : Form {
        [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
        [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int value,int length);
        static Color C(string value) {return ColorTranslator.FromHtml("#"+value);}
        static readonly Color Ink=C("F1F6FA"),Dim=C("ABC0CD"),Mint=C("66E5C0"),Coral=C("FF947D"),
            Base=C("0F1722"),Card=C("192635"),Field=C("263748");
        readonly string Folder;
        const string Settings="Settings.txt";
        readonly NotifyIcon tray=new NotifyIcon();
        readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=100};
        readonly Icon readyIcon=MakeIcon(Mint),recIcon=MakeIcon(Coral),offIcon=MakeIcon(Dim);
        readonly Label status,hint,stamp,last,keys,count;
        readonly Button power,manual,open,drafts;
        readonly ComboBox model,sessions;
        SessionLog selected;
        CancellationTokenSource analysis;
        readonly TextBox begin,end;
        readonly ComboBox input,area,language;
        readonly CheckBox sound;
        readonly Meter meter;
        readonly ToolStripMenuItem trayPower;
        readonly SoundPlayer up=Wave.Chime(660,990),down=Wave.Chime(990,660),fault=Wave.Chime(330,247,196);
        Thread worker;
        volatile bool cancel;
        volatile int level,elapsed;
        int toggle,total;
        bool recording,closing,registered;
        static Icon MakeIcon(Color color) {
            using(var bmp=new Bitmap(64,64))
            using(var g=Graphics.FromImage(bmp))
            using(var brush=new SolidBrush(color))
            using(var pen=new Pen(Base,5)) {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.FillEllipse(brush,1,1,62,62);
                pen.StartCap=pen.EndCap=LineCap.Round;
                int[] heights={6,13,20,10,5};
                for(int i=0;i<5;i++) g.DrawLine(pen,14+i*9,32-heights[i],14+i*9,32+heights[i]);
                IntPtr handle=bmp.GetHicon();
                try {using(var icon=Icon.FromHandle(handle)) return (Icon)icon.Clone();}
                finally { DestroyIcon(handle); }
            }
        }
        static Font Face(float px,bool bold=false) {return new Font(bold?"Segoe UI Semibold":"Segoe UI",px,FontStyle.Regular,GraphicsUnit.Pixel);}
        T Place<T>(T c,int x,int y,int w,int h) where T:Control {
            c.SetBounds(x,y,w,h);
            Controls.Add(c);
            c.BringToFront();
            return c;
        }
        Label Caption(string text,int x,int y,int w,int h,float size,Color color,bool bold=false,Color? bg=null) {
            return Place(new Label{Text=text,Font=Face(size,bold),BackColor=bg??Base,ForeColor=color,
                TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true},x,y,w,h);
        }
        Button ActionButton(string text,int x,int y,int w,int h,Action click) {
            var b=Place(new Button{Text=text,Font=Face(15,true),FlatStyle=FlatStyle.Flat,
                BackColor=Field,ForeColor=Ink,Cursor=Cursors.Hand},x,y,w,h);
            b.FlatAppearance.BorderSize=0;
            b.EnabledChanged+=delegate { b.BackColor=b.Enabled?Field:Dim; };
            b.Click+=delegate {click();};
            return b;
        }
        ComboBox Pick(string[] items,int x,int y,int w) {
            var c=Place(new ComboBox{Font=Face(15),DropDownStyle=ComboBoxStyle.DropDownList,
                FlatStyle=FlatStyle.Flat,BackColor=Field,ForeColor=Ink,DropDownWidth=Math.Max(300,w)},x,y,w,32);
            c.Items.AddRange(items);c.SelectedIndex=0;
            return c;
        }
        TextBox Keyword(string word,int x) {
            return Place(new TextBox{Font=Face(16),Text=word,BorderStyle=BorderStyle.None,BackColor=Field,ForeColor=Ink,MaxLength=32},x+10,330,136,24);
        }
        protected override void OnPaintBackground(PaintEventArgs e) {
            base.OnPaintBackground(e);
            float scale=ClientSize.Width/572f;
            e.Graphics.ScaleTransform(scale,scale);
            using(var card=new SolidBrush(Card)) e.Graphics.FillRectangle(card,26,74,520,135);
            using(var field=new SolidBrush(begin==null || begin.Enabled ? Field:Dim)) {
                e.Graphics.FillRectangle(field,26,324,156,34);
                e.Graphics.FillRectangle(field,198,324,156,34);
            }
            e.Graphics.ResetTransform();
        }
        public Dashboard(bool preview=false,string logFolder=null) {
            Folder=logFolder??Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Sessions");
            AutoScaleMode=AutoScaleMode.None;
            Font=Face(15);
            BackColor=Base; ForeColor=Ink; Icon=readyIcon;
            ClientSize=new Size(572,653);
            Text="Spielnotiz";
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            Place(new PictureBox{Image=readyIcon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom},25,21,35,35);
            Caption("Spielnotiz",69,16,215,42,25,Ink,true);
            Caption("WHISPER   /   LOCAL",350,21,195,32,13,Mint,true).TextAlign=ContentAlignment.MiddleRight;
            status=Caption("Microphone off",43,83,345,40,24,Ink,true,Card);
            stamp=Caption("00:00",400,85,128,36,22,Dim,true,Card);
            stamp.TextAlign=ContentAlignment.MiddleRight;
            hint=Caption("Start a session, then switch to your game.",44,121,480,49,15,Dim,false,Card);
            meter=Place(new Meter{Accent=Mint,BackColor=Card},48,179,476,10);
            power=ActionButton("Start session",26,224,253,48,Power);
            manual=ActionButton("Start recording",291,224,255,48,RequestToggle);
            Caption("START WORD",24,293,155,26,12,Dim,true);
            Caption("STOP WORD",195,293,155,26,12,Dim,true);
            Caption("SCREENSHOT",368,293,180,26,12,Dim,true);
            begin=Keyword("Feedback",26);
            end=Keyword("Stop",198);
            area=Pick(new[]{"Active window","Full monitor"},370,328,176);
            Caption("MICROPHONE",24,370,245,24,12,Dim,true);
            input=Pick(Microphone.Names(),26,399,245);
            Caption("SPEECH LANGUAGE",285,370,125,24,12,Dim,true);
            language=Pick(new[]{"English","German"},287,399,128);
            sound=Place(new CheckBox{Text=" Chimes",Font=Face(15),Checked=true,ForeColor=Ink,FlatStyle=FlatStyle.Flat},433,395,113,32);
            keys=Caption("Ctrl + Shift + F9   ·   Start or stop recording in game",24,433,520,31,14,Dim);
            Place(new Panel{BackColor=Field},26,475,520,1);
            count=Caption("SESSION LOG",24,487,290,25,12,Mint,true);
            last=Caption("No notes yet",24,511,306,30,14,Dim);
            sessions=Pick(new[]{"No sessions"},26,513,292);
            sessions.SelectedIndexChanged+=delegate { SelectLog(sessions.SelectedItem as SessionLog); };
            open=ActionButton("Notes",337,495,87,42,OpenText);
            ActionButton("Folder",435,495,111,42,delegate {Open(selected==null?Folder:selected.Folder);});
            Place(new Panel{BackColor=Field},26,556,520,1);
            Caption("ISSUE DRAFTS   /   AFTER YOUR SESSION",24,564,515,26,12,Mint,true);
            model=Pick(new[]{"Unsloth · Qwen 4","Ollama · Qwen 4","Ollama · Qwen 3.5 9B"},26,603,225);
            drafts=ActionButton("Create drafts",265,594,281,42,Analyze);
            LoadPrefs();
            var menu=new ContextMenuStrip();
            menu.Items.Add("Open Spielnotiz",null,delegate {Restore();});
            trayPower=(ToolStripMenuItem)menu.Items.Add("Start session",null,delegate { Power(); });
            menu.Items.Add("Open sessions folder",null,delegate {Open(Folder);});
            menu.Items.Add("Exit",null,delegate {Close();});
            tray.ContextMenuStrip=menu;
            tray.MouseClick+=delegate(object sender,MouseEventArgs e) {if(e.Button==MouseButtons.Left) Restore();};
            tray.Visible=!preview;
            Idle(null);
            clock.Tick+=delegate {
                meter.Level=Math.Max(level,meter.Level-9);
                meter.Invalidate();
                stamp.Text=recording?TimeSpan.FromSeconds(elapsed).ToString(@"mm\:ss"):"00:00";
            };
            clock.Start();
            int dark=1;
            DwmSetWindowAttribute(Handle,20,ref dark,4);
            using(var g=CreateGraphics()) {
                float scale=Math.Min(g.DpiX/96f,(Screen.FromHandle(Handle).WorkingArea.Height-48)/653f);
                if(Math.Abs(scale-1)>.01f) {
                    Scale(new SizeF(scale,scale));
                    foreach(Control control in Controls) {
                        Font old=control.Font;
                        control.Font=new Font(old.FontFamily,old.Size*scale,old.Style,GraphicsUnit.Pixel);
                    }
                }
            }
        }
        void LoadPrefs() {
            try {
                string path=File.Exists(Settings)?Settings:"Einstellungen.txt";
                if(!File.Exists(path)) return;
                var p=File.ReadAllLines(path);
                if(p.Length!=5 && p.Length!=6) return;
                language.SelectedIndex=p.Length==6 && p[5]=="de"?1:0;
                begin.Text=p[0];end.Text=p[1];
                area.SelectedIndex=p[2]=="1"?1:0;
                input.SelectedIndex=Math.Max(0,input.Items.IndexOf(p[3]));
                sound.Checked=p[4]=="1";
            } catch(IOException) {}
        }
        void SelectLog(SessionLog log) {
            selected=log;
            open.Enabled=log!=null && File.Exists(log.FileName);
            drafts.Enabled=false;
            count.Text="SESSION LOG";
            if(!open.Enabled) return;
            try {
                int n=log.Count();
                count.Text="SESSION LOG   /   "+n+(n==1?" NOTE":" NOTES");
                drafts.Enabled=n>0;
            } catch(IOException) {count.Text="LOG LOCKED";}
            catch(UnauthorizedAccessException) {count.Text="ACCESS DENIED";}
        }
        void RefreshLogs() {
            string preferred=selected==null?null:selected.Folder;
            var logs=SessionLog.List(Folder,Path.Combine(Path.GetDirectoryName(Folder),"Protokoll"));
            sessions.Items.Clear();
            if(logs.Length==0) sessions.Items.Add("No sessions");
            else sessions.Items.AddRange(logs);
            sessions.SelectedIndex=Math.Max(0,Array.FindIndex(logs,log=>log.Folder==preferred));
            sessions.Enabled=logs.Length>0;
        }
        void OpenText() { if(selected!=null) Open(selected.FileName); }
        void Open(string path) {
            try {
                Directory.CreateDirectory(Folder);
                if(Directory.Exists(path)) Process.Start("explorer.exe","\""+path+"\"");
                else Process.Start("notepad.exe","\""+path+"\"");
            } catch(Exception e) { MessageBox.Show(e.Message,"Spielnotiz"); }
        }
        async void Analyze() {
            if(analysis!=null) {
                analysis.Cancel();drafts.Enabled=false;
                return;
            }
            if(worker!=null || selected==null) return;
            string folder=selected.Folder;
            string name=model.SelectedIndex==0?Qwen.Unsloth:model.SelectedIndex==1?Qwen.Large:Qwen.Compact;
            analysis=new CancellationTokenSource();
            var client=new Qwen(name,analysis.Token);
            power.Enabled=trayPower.Enabled=model.Enabled=sessions.Enabled=false;
            drafts.Text="Cancel";
            Display("Local analysis",Mint,offIcon,"Loading Qwen…");
            string result=null,error=null;
            try {
                result=await System.Threading.Tasks.Task.Run(()=>client.Run(folder,
                    message=>BeginInvoke(new Action(delegate {hint.Text=message;last.Text=message;}))));
            } catch(OperationCanceledException) {last.Text="Analysis canceled.";}
            catch(Exception e) {error=e.Message;last.Text="Analysis failed.";}
            finally {
                analysis.Dispose();analysis=null;
                model.Enabled=true;
                drafts.Text="Create drafts";
                Idle(null);
            }
            if(closing) return;
            if(error!=null) MessageBox.Show(this,error+(name!=Qwen.Compact?
                "\r\n\r\nIf memory is low, close the game or select Ollama · Qwen 3.5 9B. Your notes are safe.":""),
                "Local analysis",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            else if(result!=null) Open(result);
        }
        void Restore() {WindowState=FormWindowState.Normal;Show();Activate();}
        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if(WindowState==FormWindowState.Minimized && tray.Visible) Hide();
        }
        void Display(string text,Color color,Icon icon,string message) {
            status.Text=text;status.ForeColor=color;meter.Accent=color;
            hint.Text=message;
            tray.Icon=icon;tray.Text="Spielnotiz · "+text;
        }
        void Options(bool enabled) {
            foreach(Control c in new Control[]{begin,end,area,input,language,sound}) {
                c.Enabled=enabled;
                c.BackColor=enabled?(c==sound?Base:Field):Dim;
            }
            Invalidate();
        }
        void Idle(string error) {
            if(registered) UnregisterHotKey(Handle,1);
            registered=false;recording=false;worker=null;level=0;
            Options(true);
            manual.Enabled=false;manual.Text="Start recording";
            power.Enabled=trayPower.Enabled=true;
            last.Visible=false;
            sessions.Visible=true;
            try {RefreshLogs();}
            catch(IOException e) {error=error??e.Message;}
            catch(UnauthorizedAccessException e) {error=error??e.Message;}
            power.BackColor=Mint;power.ForeColor=Base;
            power.Text=trayPower.Text="Start session";
            keys.Text="Ctrl + Shift + F9   ·   Start or stop recording in game";
            Display(error==null?"Microphone off":"Session inactive",error==null?Ink:Coral,offIcon,
                error??"Start a session, then switch to your game.");
            if(error!=null && !Visible && !closing) tray.ShowBalloonTip(7000,"Spielnotiz",error,ToolTipIcon.Error);
            if(closing) Close();
        }
        void Ready() {
            if(cancel) return;
            manual.Enabled=true;manual.Text="Start recording";
            manual.BackColor=Field;manual.ForeColor=Ink;
            Display("Listening",Mint,readyIcon,"Say “"+begin.Text+"”, wait for the chime, then describe what happened. Say “"+end.Text+"” and pause to save.");
        }
        void Changed(bool active,string note) {
            recording=active;
            if(active) {
                manual.Text="Save recording";manual.BackColor=Coral;manual.ForeColor=Base;
                Display("Recording",Coral,recIcon,"Say “"+end.Text+"” and pause briefly to save your note.");
            } else {
                count.Text="THIS SESSION   /   "+(++total)+(total==1?" NOTE":" NOTES");
                last.Text=note;
                Ready();
            }
        }
        void RequestToggle() {if(manual.Enabled) Interlocked.Exchange(ref toggle,1);}
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x312 && m.WParam.ToInt32()==1) RequestToggle();
            base.WndProc(ref m);
        }
        static string Normal(string text) {return text.Trim().ToLowerInvariant();}
        void Power() {
            if(analysis!=null) return;
            if(worker!=null) {
                cancel=true;
                power.Enabled=trayPower.Enabled=manual.Enabled=false;
                status.Text="Ending session…";
                hint.Text="Saving pending transcripts.";
                return;
            }
            string a=Normal(begin.Text),b=Normal(end.Text);
            if(!Regex.IsMatch(a,"^[a-zäöüß]+$") || !Regex.IsMatch(b,"^[a-zäöüß]+$") || a==b ||
                ((a=="stop" || a=="stopp") && (b=="stop" || b=="stopp"))) {
                Idle("Enter two different single words.");return;
            }
            int mic=input.SelectedIndex-1;
            string lang=language.SelectedIndex==1?"de":"en";
            bool monitor=area.SelectedIndex==1,tones=sound.Checked;
            try {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(Settings,new[]{begin.Text.Trim(),end.Text.Trim(),area.SelectedIndex.ToString(),input.Text,tones?"1":"0",lang});
            } catch(Exception e) {Idle(e.Message);return;}
            Options(false);
            drafts.Enabled=open.Enabled=sessions.Visible=false;
            last.Visible=true;
            last.Text="Preparing session…";
            total=toggle=elapsed=0; cancel=false;
            count.Text="SESSION LOG";
            power.Text=trayPower.Text="End session";
            power.BackColor=Field;power.ForeColor=Ink;
            Display("Loading speech model…",Dim,offIcon,"Preparing the microphone.");
            registered=RegisterHotKey(Handle,1,0x4006,(uint)Keys.F9);
            if(!registered) keys.Text="Shortcut in use · Voice commands are still available";
            worker=new Thread(new ThreadStart(delegate { Listen(a,b,mic,monitor,tones,lang); }));
            worker.IsBackground=true;worker.Start();
        }
        void Listen(string a,string b,int mic,bool monitor,bool tones,string lang) {
            string error=null;
            try {
                using(var transcripts=new Transcripts(note=>BeginInvoke(new Action(delegate {
                    last.Text=note;
                    open.Enabled=selected!=null && File.Exists(selected.FileName);
                }))))
                using(var speech=new Speech(lang,a,b))
                using(var source=new Microphone(mic)) {
                    var session=SessionLog.Create(Folder,DateTime.Now);
                    var recorder=new Recorder(speech,session,a,b,path=>ScreenGrab.Capture(path,monitor),
                        delegate(bool active,string note) {
                            BeginInvoke(new Action(delegate { Changed(active,note); }));
                            if(tones) Play(active?up:down);
                        },transcripts);
                    BeginInvoke(new Action(delegate {
                        selected=session;
                        last.Text=session.ToString();
                        open.Enabled=true;
                        Ready();
                    }));
                    try {
                        while(!cancel) {
                            if(Interlocked.Exchange(ref toggle,0)==1) recorder.Toggle();
                            byte[] data=source.Read();
                            if(data==null) { Thread.Sleep(12);continue; }
                            int peak=0;
                            for(int i=0;i+1<data.Length;i+=2)
                                peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(data,i)));
                            level=(int)(Math.Sqrt(peak/32768.0)*100);
                            recorder.Feed(data);
                            elapsed=(int)recorder.Seconds;
                        }
                    } finally {recorder.Close(cancel?"Session ended":"Interrupted");}
                }
            } catch(Exception e) {error=e.Message;if(tones) Play(fault);}
            BeginInvoke(new Action(delegate {Idle(error);}));
        }
        static void Play(SoundPlayer player) {try {player.Play();} catch(Exception) {}}
        protected override void OnFormClosing(FormClosingEventArgs e) {
            if(analysis!=null) {closing=true;analysis.Cancel();e.Cancel=true;}
            if(worker!=null) {closing=true;Power();e.Cancel=true;}
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing) {
            if(disposing) {
                clock.Dispose();tray.Dispose();
                readyIcon.Dispose();recIcon.Dispose();offIcon.Dispose();
                up.Dispose();down.Dispose();fault.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
