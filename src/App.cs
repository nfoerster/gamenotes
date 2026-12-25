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
                if(!owner) { MessageBox.Show("Spielnotiz läuft bereits. Öffne das Symbol neben der Uhr. Für ein Update dort „Beenden“ wählen und danach die App neu starten.","Spielnotiz"); return; }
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
        const string Settings="Einstellungen.txt";
        readonly NotifyIcon tray=new NotifyIcon();
        readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=100};
        readonly Icon readyIcon=MakeIcon(Mint),recIcon=MakeIcon(Coral),offIcon=MakeIcon(Dim);
        readonly Label status,hint,stamp,last,keys,count;
        readonly Button power,manual,open,drafts;
        readonly ComboBox model,sessions;
        SessionLog selected;
        CancellationTokenSource analysis;
        readonly TextBox begin,end;
        readonly ComboBox input,area;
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
            Folder=logFolder??Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Protokoll");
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
            Caption("WHISPER   /   LOKAL",350,21,195,32,13,Mint,true).TextAlign=ContentAlignment.MiddleRight;
            status=Caption("Mikrofon aus",43,83,345,40,24,Ink,true,Card);
            stamp=Caption("00:00",400,85,128,36,22,Dim,true,Card);
            stamp.TextAlign=ContentAlignment.MiddleRight;
            hint=Caption("Starte die Sitzung und wechsle dann ins Spiel.",44,121,480,49,15,Dim,false,Card);
            meter=Place(new Meter{Accent=Mint,BackColor=Card},48,179,476,10);
            power=ActionButton("Sitzung starten",26,224,253,48,Power);
            manual=ActionButton("Aufnahme starten",291,224,255,48,RequestToggle);
            Caption("STARTWORT",24,293,155,26,12,Dim,true);
            Caption("STOPPWORT",195,293,155,26,12,Dim,true);
            Caption("SCREENSHOT",368,293,180,26,12,Dim,true);
            begin=Keyword("Feedback",26);
            end=Keyword("Stop",198);
            area=Pick(new[]{"Aktives Fenster","Ganzer Monitor"},370,328,176);
            Caption("MIKROFON",24,370,270,24,12,Dim,true);
            input=Pick(Microphone.Names(),26,399,328);
            sound=Place(new CheckBox{Text=" Signaltöne",Font=Face(15),Checked=true,ForeColor=Ink,FlatStyle=FlatStyle.Flat},371,395,174,32);
            keys=Caption("Strg + Umschalt + F9   ·   Aufnahme im Spiel umschalten",24,433,520,31,14,Dim);
            Place(new Panel{BackColor=Field},26,475,520,1);
            count=Caption("PROTOKOLL",24,487,290,25,12,Mint,true);
            last=Caption("Noch kein Eintrag",24,511,306,30,14,Dim);
            sessions=Pick(new[]{"Keine Sitzung"},26,513,292);
            sessions.SelectedIndexChanged+=delegate { SelectLog(sessions.SelectedItem as SessionLog); };
            open=ActionButton("Text",337,495,87,42,OpenText);
            ActionButton("Ordner",435,495,111,42,delegate {Open(selected==null?Folder:selected.Folder);});
            Place(new Panel{BackColor=Field},26,556,520,1);
            Caption("ISSUE-ENTWÜRFE   /   NACH DER SITZUNG",24,564,515,26,12,Mint,true);
            model=Pick(new[]{"Unsloth · Qwen 4","Ollama · Qwen 4","Ollama · Qwen 3.5 9B"},26,603,225);
            drafts=ActionButton("Entwürfe erstellen",265,594,281,42,Analyze);
            LoadPrefs();
            var menu=new ContextMenuStrip();
            menu.Items.Add("Spielnotiz öffnen",null,delegate {Restore();});
            trayPower=(ToolStripMenuItem)menu.Items.Add("Sitzung starten",null,delegate { Power(); });
            menu.Items.Add("Protokollordner",null,delegate {Open(Folder);});
            menu.Items.Add("Beenden",null,delegate {Close();});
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
                if(!File.Exists(Settings)) return;
                var p=File.ReadAllLines(Settings);
                if(p.Length!=5) return;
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
            count.Text="PROTOKOLL";
            if(!open.Enabled) return;
            try {
                int n=log.Count();
                count.Text="PROTOKOLL   /   "+n+(n==1?" NOTIZ":" NOTIZEN");
                drafts.Enabled=n>0;
            } catch(IOException) {count.Text="PROTOKOLL GESPERRT";}
            catch(UnauthorizedAccessException) {count.Text="KEIN LESEZUGRIFF";}
        }
        void RefreshLogs() {
            string preferred=selected==null?null:selected.Folder;
            var logs=SessionLog.List(Folder);
            sessions.Items.Clear();
            if(logs.Length==0) sessions.Items.Add("Keine Sitzung");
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
            drafts.Text="Abbrechen";
            Display("Lokale Auswertung",Mint,offIcon,"Lade Qwen …");
            string result=null,error=null;
            try {
                result=await System.Threading.Tasks.Task.Run(()=>client.Run(folder,
                    message=>BeginInvoke(new Action(delegate {hint.Text=message;last.Text=message;}))));
            } catch(OperationCanceledException) {last.Text="Auswertung abgebrochen.";}
            catch(Exception e) {error=e.Message;last.Text="Auswertung fehlgeschlagen.";}
            finally {
                analysis.Dispose();analysis=null;
                model.Enabled=true;
                drafts.Text="Entwürfe erstellen";
                Idle(null);
            }
            if(closing) return;
            if(error!=null) MessageBox.Show(this,error+(name!=Qwen.Compact?
                "\r\n\r\nBei Speicherproblemen das Spiel schließen oder Ollama · Qwen 3.5 9B wählen. Gespeicherte Notizen bleiben erhalten.":""),
                "Lokale Auswertung",MessageBoxButtons.OK,MessageBoxIcon.Warning);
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
            foreach(Control c in new Control[]{begin,end,area,input,sound}) {
                c.Enabled=enabled;
                c.BackColor=enabled?(c==sound?Base:Field):Dim;
            }
            Invalidate();
        }
        void Idle(string error) {
            if(registered) UnregisterHotKey(Handle,1);
            registered=false;recording=false;worker=null;level=0;
            Options(true);
            manual.Enabled=false;manual.Text="Aufnahme starten";
            power.Enabled=trayPower.Enabled=true;
            last.Visible=false;
            sessions.Visible=true;
            try {RefreshLogs();}
            catch(IOException e) {error=error??e.Message;}
            catch(UnauthorizedAccessException e) {error=error??e.Message;}
            power.BackColor=Mint;power.ForeColor=Base;
            power.Text=trayPower.Text="Sitzung starten";
            keys.Text="Strg + Umschalt + F9   ·   Aufnahme im Spiel umschalten";
            Display(error==null?"Mikrofon aus":"Sitzung inaktiv",error==null?Ink:Coral,offIcon,
                error??"Starte die Sitzung und wechsle dann ins Spiel.");
            if(error!=null && !Visible && !closing) tray.ShowBalloonTip(7000,"Spielnotiz",error,ToolTipIcon.Error);
            if(closing) Close();
        }
        void Ready() {
            if(cancel) return;
            manual.Enabled=true;manual.Text="Aufnahme starten";
            manual.BackColor=Field;manual.ForeColor=Ink;
            Display("Hört zu",Mint,readyIcon,"Sag „"+begin.Text+"“, warte kurz und beschreibe den Fund. Sag zum Speichern „"+end.Text+"“ und mach eine Pause.");
        }
        void Changed(bool active,string note) {
            recording=active;
            if(active) {
                manual.Text="Aufnahme speichern";manual.BackColor=Coral;manual.ForeColor=Base;
                Display("Nimmt auf",Coral,recIcon,"Sag „"+end.Text+"“ und mach eine kurze Pause, um die Notiz zu speichern.");
            } else {
                count.Text="DIESE SITZUNG   /   "+(++total)+(total==1?" NOTIZ":" NOTIZEN");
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
                status.Text="Beendet Sitzung …";
                hint.Text="Noch ausstehende Transkripte werden gespeichert.";
                return;
            }
            string a=Normal(begin.Text),b=Normal(end.Text);
            if(!Regex.IsMatch(a,"^[a-zäöüß]+$") || !Regex.IsMatch(b,"^[a-zäöüß]+$") || a==b ||
                ((a=="stop" || a=="stopp") && (b=="stop" || b=="stopp"))) {
                Idle("Bitte zwei unterschiedliche Einzelwörter eingeben.");return;
            }
            int mic=input.SelectedIndex-1;
            bool monitor=area.SelectedIndex==1,tones=sound.Checked;
            try {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(Settings,new[]{begin.Text.Trim(),end.Text.Trim(),area.SelectedIndex.ToString(),input.Text,tones?"1":"0"});
            } catch(Exception e) {Idle(e.Message);return;}
            Options(false);
            drafts.Enabled=open.Enabled=sessions.Visible=false;
            last.Visible=true;
            last.Text="Sitzung wird vorbereitet …";
            total=toggle=elapsed=0; cancel=false;
            count.Text="PROTOKOLL";
            power.Text=trayPower.Text="Sitzung beenden";
            power.BackColor=Field;power.ForeColor=Ink;
            Display("Lädt Sprachmodell …",Dim,offIcon,"Das Mikrofon wird vorbereitet.");
            registered=RegisterHotKey(Handle,1,0x4006,(uint)Keys.F9);
            if(!registered) keys.Text="Hotkey belegt · Sprachsteuerung bleibt verfügbar";
            worker=new Thread(new ThreadStart(delegate { Listen(a,b,mic,monitor,tones); }));
            worker.IsBackground=true;worker.Start();
        }
        void Listen(string a,string b,int mic,bool monitor,bool tones) {
            string error=null;
            try {
                using(var transcripts=new Transcripts(note=>BeginInvoke(new Action(delegate {
                    last.Text=note;
                    open.Enabled=selected!=null && File.Exists(selected.FileName);
                }))))
                using(var speech=new Speech(a,b))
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
                    } finally {recorder.Close(cancel?"Sitzungsende":"Unterbrechung");}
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
