using System.Speech.Recognition;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Daybreak.Voice;

public partial class MainWindow : Window
{
    private readonly Controls _control=new(new WindowsDesktop(),()=>Environment.TickCount64);
    private readonly CancellationTokenSource _closed=new();
    private readonly DispatcherTimer _timer=new(){ Interval=TimeSpan.FromSeconds(1) };
    private SpeechRecognitionEngine? _listener;
    private System.Speech.Synthesis.SpeechSynthesizer? _speech;
    private long _listenUntil;
    private bool _ready, _bridgeUp, _hotkey;
    private const int Panic=0x4456;
    private HwndSource? _source;

    public MainWindow()
    {
        InitializeComponent();
        SetupInteraction();
        SetupAgents();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        HostLabel.Text=Environment.MachineName+"   ·   Windows host";
        Enable.IsEnabled=Mic.IsEnabled=Add.IsEnabled=false;
        SizeChanged+=(_,_)=>Adapt();
        Loaded+=Begin;
        Closed+=End;
        _timer.Tick+=(_,_)=>Tick();
    }

    private void Adapt()
    {
        bool narrow=ActualWidth<800;
        DockPanel.SetDock(HeaderActions,narrow?Dock.Bottom:Dock.Right);
        HeaderActions.Margin=narrow?new Thickness(0,10,0,0):new Thickness(0);
        DockPanel.SetDock(ReviewActions,narrow?Dock.Bottom:Dock.Right);
        Grid.SetColumnSpan(LocalPanel,narrow?2:1);
        LocalPanel.Margin=new Thickness(0,0,narrow?0:14,0);
        Grid.SetColumn(CodexPanel,narrow?0:1);
        Grid.SetColumnSpan(CodexPanel,narrow?2:1);
        Grid.SetRow(CodexPanel,narrow?1:0);
    }

    private async void Begin(object sender,RoutedEventArgs args)
    {
        _source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _source.AddHook(Keys);
        _hotkey=RegisterHotKey(_source.Handle,Panic,0x4003,0x7B); // Ctrl+Alt+F12
        Foot.Text=(_hotkey?"Ctrl+Alt+F12 to pause. ":"")+"Exit to stop Voice Assist. Manage remote access and Computer Use separately in Codex.";
        SystemEvents.SessionSwitch+=SessionChanged;
        SystemEvents.PowerModeChanged+=PowerChanged;
        _timer.Start();
        _=Serve();
        var apps=await WindowsDesktop.Apps();
        if (_closed.IsCancellationRequested) return;
        Choices.ItemsSource=apps;
        if(apps.Length>0) Choices.SelectedIndex=0;
        _control.Defaults(apps);
        _ready=true;
        ShowApps();
        Tick();
    }

    private async Task Serve()
    {
        _bridgeUp=true;
        Connection.Text="Local bridge ready · no device requests yet";
        try
        {
            await Task.Run(()=>Bridge.Host((call,token)=>Dispatcher.InvokeAsync(()=>
            {
                if(!_ready || token.IsCancellationRequested || _closed.IsCancellationRequested)
                    return Reply.Fail("Voice Assist is not ready.");
                Connection.Text=$"Last local MCP request · {DateTime.Now:t}";
                return Run(call,true);
            },DispatcherPriority.Normal,token).Task,_closed.Token));
        }
        catch(OperationCanceledException) when(_closed.IsCancellationRequested) { }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            _bridgeUp=false;
            _control.Pause();
            Connection.Text="Local bridge unavailable. Close other copies and restart.";
            Tick();
        }
    }

    private void ShowApps()
    {
        Allowed.Children.Clear();
        foreach(var name in _control.Names)
        {
            var remove=new Button{Content=name+"  ×",Style=(Style)FindResource("Sample"),ToolTip="Remove "+name};
            remove.Click+=(_,_)=>{
                StopMic();
                _control.Remove(name);
                ShowApps();
                Inform("LOCAL","Removed "+name+" from allowed apps.");
            };
            Allowed.Children.Add(remove);
        }
        Add.IsEnabled=Choices.Items.Count>0 && Allowed.Children.Count<12;
    }

    private void AddClick(object sender,RoutedEventArgs e)
    {
        if(Choices.SelectedItem is not AppChoice app) return;
        if(MessageBox.Show(this,"Allow voice commands and enabled Codex sessions to open "+app.Name+" until you exit?",
            "Allow this app?",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        StopMic();
        _control.Share(app);
        ShowApps();
        Inform("LOCAL","Allowed "+app.Name+".");
    }

    private void Tick()
    {
        if (_closed.IsCancellationRequested) return;
        _control.Prune();
        if (_listener!=null && Environment.TickCount64>=_listenUntil) StopMic();
        if ((_listener!=null || _speech!=null || _control.Active || _windows.Shared.Count!=0 || _agents.Names.Any()) && !new WindowsDesktop().Unlocked)
        { Pause();return; }
        State.Text=_control.Active?$"On · {_control.Minutes} min":"Paused";
        Duration.IsEnabled=!_control.Active;
        Enable.Content=_control.Active?"Pause":"Enable";
        Enable.IsEnabled=_bridgeUp && _ready;
        Mic.IsEnabled=_ready;
    }

    private void EnableClick(object sender,RoutedEventArgs e)
    {
        if (_control.Active) Pause();
        else if (_bridgeUp && Duration.SelectedItem is ComboBoxItem { Tag:string value } && int.TryParse(value,out int minutes))
            _control.Enable(minutes);
        Tick();
        Inform("CODEX",_control.Active?"Daybreak tools enabled for this Windows session.":"Daybreak tools are paused.");
    }

    private void MicClick(object sender,RoutedEventArgs e)
    {
        if (_listener!=null || _speech!=null) { StopMic();return; }
        bool wake=HandsFree.IsChecked==true;
        Listen(wake,Environment.TickCount64+(wake?900000:15000),true);
    }

    private void Listen(bool wake,long until,bool initial)
    {
        if(_closed.IsCancellationRequested || until<=Environment.TickCount64 || !new WindowsDesktop().Unlocked)return;
        try
        {
            var engine=VoiceInput.Create(_control.Names,wake,_control.LocalContext,_interaction.Window!=null,_agents.Names);
            _listener=engine;
            engine.SpeechRecognized+=(_,eventArgs)=>
            {
                string text=eventArgs.Result.Text;
                float confidence=eventArgs.Result.Confidence;
                Dispatcher.InvokeAsync(()=>
                {
                    if(_listener!=engine)return;
                    if(!wake)StopMic();
                    Input.Text=text;
                    var call=Daybreak.Voice.Language.Parse(text,wake);
                    if(call==null || !Daybreak.Voice.Language.Confident(call,confidence,wake))
                    { Inform("CHECK WHAT I HEARD","Please repeat, or edit the command and select Run.");return; }
                    Run(call,false);
                });
            };
            engine.RecognizeCompleted+=(_,a)=>Dispatcher.InvokeAsync(()=>
            {
                if (_listener!=engine) return;
                StopMic();
                if (a.Error!=null || a.Result==null) Inform("MIC OFF","No clear command. Try again or type a command.");
            });
            engine.SetInputToDefaultAudioDevice();
            _listenUntil=until;
            engine.RecognizeAsync(wake?RecognizeMode.Multiple:RecognizeMode.Single);
            HandsFree.IsEnabled=false;
            MicStatus.Text=wake?"Listening · 15 min limit":"Listening once";
            ListenTitle.Text="Click to stop";
            Mic.Background=(System.Windows.Media.Brush)FindResource("Gold");
            if (initial) Inform("LISTENING",wake?"Say “Daybreak, open browser”. Say “Daybreak, stop listening” to pause all.":"Try “Open browser” or “Search for Minecraft”.");
        }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            StopMic();
            Inform("MIC OFF","Check your microphone, Windows microphone permissions and installed English speech pack. You can also type or use Codex voice.");
        }
    }

    private void StopMic()
    {
        var speaking=_speech;
        _speech=null;
        try { speaking?.SpeakAsyncCancelAll(); }
        catch (Exception e) when(e is not OutOfMemoryException) { }
        var engine=_listener;
        _listener=null;
        if(engine!=null)
        {
            try { engine.RecognizeAsyncCancel(); }
            catch(Exception ex) when(ex is not OutOfMemoryException) { }
            try { engine.Dispose(); }
            catch(Exception ex) when(ex is not OutOfMemoryException) { }
        }
        HandsFree.IsEnabled=true;
        MicStatus.Text="Mic off";
        ListenTitle.Text="Click to speak";
        Mic.Background=(System.Windows.Media.Brush)FindResource("Soft");
    }

    private void TextChanged(object sender,TextChangedEventArgs e) => Hint.Visibility=Input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
    private void Example(object sender,RoutedEventArgs e)
    {
        Input.Text=(string)((Button)sender).Content;
        Input.Focus();Input.SelectAll();
    }
    private void OnInputKey(object sender,KeyEventArgs e)
    {
        if(e.Key!=Key.Enter)return;
        e.Handled=true;
        if(!e.IsRepeat)RunClick(sender,e);
    }
    private void RunClick(object sender,RoutedEventArgs e)
    {
        if(Daybreak.Voice.Language.Parse(Input.Text) is not { } call)
        { Inform("TRY AGAIN","Try “Open Calculator”. For visual tasks, ask Codex to use Computer Use.");return; }
        Run(call,false);
    }
    private Reply Run(Call call,bool remote)
    {
        var reply=_control.Run(call,remote);
        if(reply.Ok && (call.Action=="pause" || call.Action=="say" &&
            Daybreak.Voice.Language.Parse(call.Value)?.Action=="pause")) Pause();
        if(!remote || call.Action!="status") Inform((remote?"CODEX":"LOCAL")+(reply.Ok?"":" · DECLINED"),reply.Message);
        if (!remote && SpeakBack.IsChecked==true && call.Action!="pause") Speak(reply.Message);
        return reply;
    }

    // No recogniser exists during playback. A manual stop invalidates the
    // pending resume, and repeating commands cannot extend a listening lease.
    private async void Speak(string text)
    {
        bool resume=_listener!=null && HandsFree.IsChecked==true;
        long deadline=_listenUntil;
        StopMic();
        try
        {
            using var voice=new System.Speech.Synthesis.SpeechSynthesizer();
            _speech=voice;
            var completed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            voice.SpeakCompleted+=(_,_)=>completed.TrySetResult();
            MicStatus.Text="Speaking · mic off";
            HandsFree.IsEnabled=false;
            ListenTitle.Text="Click to stop";
            voice.SpeakAsync(text[..Math.Min(text.Length,480)]);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(45));
            await Task.Delay(450);
            if(!ReferenceEquals(_speech,voice))return;
            _speech=null;
            StopMic();
            if (resume) Listen(true,deadline,false);
        }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            StopMic();
            SpeakBack.IsChecked=false;
        }
    }
    private void Inform(string label,string message){ResultLabel.Text=label;Result.Text=message;}
    private void PauseClick(object sender,RoutedEventArgs e)=>Pause();
    private void Pause()
    {
        Input.Clear();
        _control.Pause(); StopMic();Tick();
        Inform("PAUSED","Local microphone and Daybreak’s Codex controls are off.");
    }
    private void SessionChanged(object sender,SessionSwitchEventArgs e) => Dispatcher.InvokeAsync(Pause);
    private void PowerChanged(object sender,PowerModeChangedEventArgs e)
    {
        if(e.Mode is PowerModes.Suspend or PowerModes.Resume)Dispatcher.InvokeAsync(Pause);
    }

    private nint Keys(nint hwnd,int msg,nint w,nint l,ref bool handled)
    {
        if(msg==0x312 && w==Panic){Pause();handled=true;}
        return 0;
    }

    private void End(object? sender,EventArgs e)
    {
        _control.Pause();
        _timer.Stop();
        _closed.Cancel();
        StopMic();
        if (_source!=null)
        {
            if(_hotkey)UnregisterHotKey(_source.Handle,Panic);
            _source.RemoveHook(Keys);
        }
        SystemEvents.SessionSwitch-=SessionChanged;
        SystemEvents.PowerModeChanged-=PowerChanged;
    }
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint h,int id);
}
