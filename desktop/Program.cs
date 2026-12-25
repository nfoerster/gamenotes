using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameNotes;

sealed class DesktopApp : Application {
    static bool smoke;
    [STAThread]
    public static int Main(string[] args) {
        string resources=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../Resources"));
        Directory.SetCurrentDirectory(Platform.Mac && Directory.Exists(resources)?resources:AppContext.BaseDirectory);
        if (args.Length==2 && args[0]=="--test") return Checks.Run(Path.GetFullPath(args[1]));
        smoke=args.Contains("--test-ui");
        return AppBuilder.Configure<DesktopApp>().UsePlatformDetect().WithInterFont()
            .StartWithClassicDesktopLifetime(args);
    }

    public override void Initialize() {
        RequestedThemeVariant=ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }
    public override void OnFrameworkInitializationCompleted() {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
            var window=new Dashboard();
            desktop.MainWindow=window;
            if (smoke) window.Opened+=delegate {
                DispatcherTimer.RunOnce(()=>{
                    Console.WriteLine("GameNotes UI opened");
                    window.Close();
                },TimeSpan.FromSeconds(1));
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}

sealed record Preferences(string Start,string Stop,string Input,string Language,bool Full,bool Chimes,int Model);

sealed class Dashboard : Window {
    static readonly IBrush Mint=Brush.Parse("#66E5C0"), Dim=Brush.Parse("#ABC0CD"),
        Coral=Brush.Parse("#FF947D"), Base=Brush.Parse("#0F1722"), Card=Brush.Parse("#192635");
    static readonly string Settings=Path.Combine(Platform.Home,"Settings.json");
    readonly TextBox begin=new(){Text="Feedback",MaxLength=32}, end=new(){Text="Stop",MaxLength=32};
    readonly ComboBox input=Pick(Platform.Inputs()), language=Pick("English","German"),
        capture=Pick("Active window",Platform.Mac?"Main display":"Full desktop"),
        model=Pick("Ollama · Qwen 3.5 9B","Ollama · Qwen 4","Unsloth · Qwen 4");
    readonly ComboBox sessions=new(){HorizontalAlignment=HorizontalAlignment.Stretch};
    readonly CheckBox chimes=new(){Content="Chimes",IsChecked=true};
    readonly Button power=Action("Start session"), manual=Action("Start recording"),
        notes=Action("Notes"), folder=Action("Folder"), drafts=Action("Create drafts");
    readonly TextBlock status=Label("Microphone off",23,Brushes.White),
        clock=Label("00:00",22,Dim), hint=Label("Start a session, then switch to your game.",14,Dim),
        shortcut=Label("Ctrl + Shift + F9   ·   Start or stop recording in game",13,Dim),
        logTitle=Label("SESSION LOG"), last=Label("",14,Dim);
    readonly ProgressBar meter=new(){Height=5,Maximum=100,Foreground=Mint};
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(75)};
    CancellationTokenSource session, analysis;
    SessionLog selected;
    int toggle, total;
    bool bound, closing, recording;
    Control options;

    static TextBlock Label(string text,double size=12,IBrush color=null) => new(){
        Text=text,FontSize=size,Foreground=color??Mint,TextWrapping=TextWrapping.Wrap,
        FontWeight=size==14?FontWeight.Normal:FontWeight.SemiBold,
        VerticalAlignment=VerticalAlignment.Center};
    static Button Action(string text) => new(){Content=text,Height=41,FontWeight=FontWeight.SemiBold,
        HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center,
        CornerRadius=new CornerRadius(7),Background=Brush.Parse("#293D51")};
    static ComboBox Pick(params string[] values) => new(){
        ItemsSource=values,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
    static StackPanel Field(string title,Control control) =>
        new(){Spacing=7,Children={Label(title,12,Dim),control}};
    static Grid Row(string widths,params Control[] controls) {
        var grid=new Grid {ColumnDefinitions=new ColumnDefinitions(widths),ColumnSpacing=12};
        for(int i=0;i<controls.Length;i++) {Grid.SetColumn(controls[i],i);grid.Children.Add(controls[i]);}
        return grid;
    }
    static Border Rule() => new(){Background=Brush.Parse("#304051"),Height=1};
    static void Post(Action work)=>Dispatcher.UIThread.Post(work);
    void Message(string text,IBrush color=null) {hint.Text=text;hint.Foreground=color??Dim;}
    void Error(Exception e) => Message(e.Message,Coral);

    public Dashboard() {
        Title="GameNotes"; Width=610; Height=716; MinWidth=525; MinHeight=470;
        Background=Base; WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Directory.CreateDirectory(Platform.Sessions);
        using var icon=typeof(Dashboard).Assembly.GetManifestResourceStream("GameNotes.ico");
        if(icon!=null) Icon=new WindowIcon(icon);
        hint.MinHeight=42;
        last.TextTrimming=TextTrimming.CharacterEllipsis;
        last.TextWrapping=TextWrapping.NoWrap;
        options=new StackPanel{Spacing=15,Children={
            Row("*,*,1.2*",Field("START WORD",begin),Field("STOP WORD",end),Field("SCREENSHOT",capture)),
            Row("*,145,92",Field("MICROPHONE",input),Field("SPEECH LANGUAGE",language),
                new Border{Child=chimes,VerticalAlignment=VerticalAlignment.Bottom})
        }};
        var head=new Border{Background=Card,CornerRadius=new CornerRadius(12),Padding=new Thickness(19,15),
            Child=new StackPanel{Spacing=10,Children={Row("*,Auto",status,clock),hint,meter}}};
        Content=new ScrollViewer{Content=new StackPanel{Margin=new Thickness(26,21),Spacing=16,Children={
            Row("*,Auto",Label("GameNotes",27,Brushes.White),Label("WHISPER   /   LOCAL")),
            head,Row("*,*",power,manual),options,shortcut,Rule(),
            new StackPanel{Spacing=7,Children={logTitle,
                Row("*,88,88",new Grid{Children={sessions,last}},notes,folder)}},
            Rule(),new StackPanel{Spacing=8,Children={Label("ISSUE DRAFTS   /   AFTER YOUR SESSION"),
                Row("*,*",model,drafts)}}
        }}};
        LoadPrefs();
        if(Platform.Wayland) {
            capture.SelectedIndex=1;capture.IsEnabled=false;
            shortcut.Text="Wayland · Desktop capture depends on your compositor. Use voice commands.";
        }
        sessions.SelectionChanged+=delegate {
            if (sessions.SelectedItem is SessionLog value) {selected=value; UpdateButtons();}
        };
        power.Click+=delegate {if(session==null) Start(); else End();};
        manual.Click+=delegate {Interlocked.Exchange(ref toggle,1);};
        notes.Click+=delegate {Open(selected?.FileName);};
        folder.Click+=delegate {Open(selected?.Folder??Platform.Sessions);};
        drafts.Click+=delegate {if(analysis==null) Analyze();else analysis.Cancel();};
        Closing+=(_,e)=>{
            if (session==null && analysis==null) return;
            e.Cancel=true;closing=true;
            if(session!=null) End();
            analysis?.Cancel();
        };
        timer.Tick+=delegate {
            if(bound && Platform.gn_pressed()!=0 && manual.IsEnabled) Interlocked.Exchange(ref toggle,1);
        };
        Idle();
    }

    void LoadPrefs() {
        try {
            if(!File.Exists(Settings)) return;
            var p=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Settings));
            if(p==null) return;
            begin.Text=p.Start;end.Text=p.Stop;
            input.SelectedIndex=Math.Max(0,input.Items.IndexOf(p.Input));
            language.SelectedIndex=p.Language=="de"?1:0;
            capture.SelectedIndex=p.Full?1:0;
            chimes.IsChecked=p.Chimes;
            model.SelectedIndex=Math.Clamp(p.Model,0,2);
        } catch(Exception e) {Error(e);}
    }
    void Open(string path) {
        if(string.IsNullOrEmpty(path)) return;
        try {
            var launch=new ProcessStartInfo(Platform.Mac?"/usr/bin/open":"xdg-open"){UseShellExecute=false};
            launch.ArgumentList.Add(path);
            Process.Start(launch)?.Dispose();
        } catch(Exception e) {Error(e);}
    }
    void UpdateButtons() {
        int n=0;
        try {n=selected?.Count()??0;} catch(Exception e) {Error(e);}
        logTitle.Text="SESSION LOG   /   "+n+(n==1?" NOTE":" NOTES");
        notes.IsEnabled=selected!=null;
        drafts.IsEnabled=session==null && (analysis!=null || n>0);
    }
    void Idle() {
        timer.Stop();
        if(bound) {Platform.gn_release();bound=false;}
        recording=false; meter.Value=0;clock.Text="00:00";
        manual.IsEnabled=false; manual.Content="Start recording";manual.Background=Brush.Parse("#293D51");
        power.Content="Start session";power.Background=Mint;power.Foreground=Base;
        power.IsEnabled=options.IsEnabled=model.IsEnabled=sessions.IsEnabled=true;
        status.Text="Microphone off";status.Foreground=Brushes.White;
        drafts.Content="Create drafts";sessions.IsVisible=true;last.IsVisible=false;
        try {
            var logs=SessionLog.List(Platform.Sessions,Path.Combine(Platform.Home,"Protokoll"));
            string path=selected?.Folder;
            selected=logs.FirstOrDefault(x=>x.Folder==path)??logs.FirstOrDefault();
            sessions.ItemsSource=logs;sessions.SelectedItem=selected;
            sessions.PlaceholderText="No sessions yet";
            UpdateButtons();
        } catch(Exception e){Error(e);}
        if(closing) Close();
    }
    void End() {
        manual.IsEnabled=power.IsEnabled=false;
        status.Text="Ending session…";
        Message("Saving pending transcripts.");
        session.Cancel();
    }
    void Ready() {
        if (session==null || session.IsCancellationRequested) return;
        status.Text="Listening";status.Foreground=Mint;
        manual.IsEnabled=true;manual.Content="Start recording";manual.Background=Brush.Parse("#293D51");
        Message($"Say “{begin.Text}”, then describe the issue. Say “{end.Text}” and pause to save.");
    }
    void Changed(bool active,string note) {
        recording=active;
        if(active) {
            status.Text="Recording";status.Foreground=Coral;
            manual.Content="Save recording";manual.Background=Brush.Parse("#943D31");
            Message($"Say “{end.Text}” and pause briefly to save.");
        } else {
            total++;
            logTitle.Text="THIS SESSION   /   "+total+(total==1?" NOTE":" NOTES");
            last.Text=note;Ready();
        }
    }

    async void Start() {
        if(analysis!=null || session!=null) return;
        string a=begin.Text?.Trim().ToLowerInvariant()??"", b=end.Text?.Trim().ToLowerInvariant()??"";
        if(!Regex.IsMatch(a,"^[a-zäöüß]+$") || !Regex.IsMatch(b,"^[a-zäöüß]+$") ||
            a==b || ((a=="stop"||a=="stopp") && (b=="stop"||b=="stopp"))) {
            Message("Choose two different single words.",Coral);return;
        }
        int mic=input.SelectedIndex-1;
        var prefs=new Preferences(begin.Text.Trim(),end.Text.Trim(),input.SelectedItem as string,
            language.SelectedIndex==1?"de":"en",capture.SelectedIndex==1,chimes.IsChecked==true,model.SelectedIndex);
        session=new CancellationTokenSource();
        var token=session.Token;
        try {
            File.WriteAllText(Settings,JsonSerializer.Serialize(prefs));
            options.IsEnabled=model.IsEnabled=drafts.IsEnabled=sessions.IsVisible=false;
            last.IsVisible=true;last.Text="Preparing session…";
            power.Content="End session";power.Foreground=Brushes.White;power.Background=Brush.Parse("#293D51");
            status.Text="Loading speech model…";Message("Preparing the microphone.");
            if(Platform.Mac && Platform.gn_allow_screen()==0)
                Message("Screen recording permission is missing. Audio will still work.",Coral);
            total=toggle=0;
            var log=SessionLog.Create(Platform.Sessions,DateTime.Now);
            selected=log;last.Text=log.ToString();UpdateButtons();
            await Task.Run(()=>Platform.Listen(log,prefs.Language,a,b,prefs.Full,mic,prefs.Chimes,token,
                ()=>Interlocked.Exchange(ref toggle,0)!=0,
                ()=>Post(()=>{
                    if(token.IsCancellationRequested) return;
                    if(!Platform.Wayland) {
                        bound=Platform.gn_bind()!=0;
                        shortcut.Text=bound?"Ctrl + Shift + F9   ·   Start or stop recording in game":
                            "Shortcut unavailable · Voice commands are still available";
                        timer.Start();
                    }
                    Ready();
                }),
                (peak,time)=>Post(()=>{meter.Value=peak;clock.Text=recording?TimeSpan.FromSeconds(time).ToString(@"mm\:ss"):"00:00";}),
                (active,text)=>Post(()=>Changed(active,text)),text=>Post(()=>last.Text=text)));
            Message($"Session saved. {total} "+(total==1?"note.":"notes."));
        } catch(Exception e) {Error(e);}
        finally {session.Dispose();session=null;Idle();}
    }

    async void Analyze() {
        if(session!=null || selected==null) return;
        string dir=selected.Folder;
        string name=new[]{Qwen.Compact,Qwen.Large,Qwen.Unsloth}[model.SelectedIndex];
        analysis=new CancellationTokenSource();
        power.IsEnabled=options.IsEnabled=model.IsEnabled=sessions.IsEnabled=false;
        drafts.Content="Cancel";status.Text="Local analysis";Message("Loading Qwen…");
        try {
            var client=new Qwen(name,analysis.Token);
            var result=await Task.Run(()=>client.Run(dir,s=>Post(()=>Message(s))));
            if(!closing) Open(result);
        } catch(OperationCanceledException){Message("Analysis canceled.");}
        catch(Exception e){Error(e);}
        finally {analysis.Dispose();analysis=null;Idle();}
    }
}
