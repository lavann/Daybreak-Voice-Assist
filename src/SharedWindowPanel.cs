using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;

namespace Daybreak.Voice;

public partial class MainWindow
{
    private readonly Interaction _interaction=new(()=>Environment.TickCount64);
    private WindowActions _windows=null!;
    private Window? _sharing;
    private ComboBox? _windowPicker;
    private TextBlock? _currentWindow;
    private TextBox? _targetList;
    private CancellationTokenSource? _operation;
    private bool _scanning;

    private void SetupInteraction()
    {
        _control.Features.Add(_interaction);
        _windows=new(_interaction,WindowsTargets.Move,WindowsTargets.Same);
        _control.Features.Add(_windows);
        _windows.Selected+=w=>LoadTargets(w);
        _interaction.Changed+=UpdateReview;
        _interaction.ConfirmLocal+=()=>ApplyReview(true);
        _interaction.RefreshRequested+=()=>LoadTargets(_interaction.Window);
    }

    private void UpdateReview()
    {
        var draft=_interaction.Pending;
        var window=_interaction.Window;
        if(window==null) _operation?.Cancel();
        Share.Content=window==null?"Share a window":"Window shared";
        Share.Foreground=(Brush)FindResource(window==null?"Ink":"Mint");
        if(_currentWindow!=null)_currentWindow.Text=window==null?"No window selected":window+
            Environment.NewLine+string.Join("  ·  ",_windows.Shared.Select((item,i)=>$"{i+1} {item.App}"));
        if(_targetList!=null)_targetList.Text=string.Join(Environment.NewLine,
            _interaction.Targets.Select((t,i)=>$"{i+1}   {t.Description}"));
        ReviewPanel.Visibility=draft==null?Visibility.Collapsed:Visibility.Visible;
        RequestBy.Text=draft==null?"":$"{(draft.Remote?"Codex":"Local")} · {draft.Window.App} · review within 30 s";
        ProposalText.Text=draft==null?"":draft.Window.Caption+Environment.NewLine+draft.Summary;
        if(draft!=null && _sharing?.IsActive==true) Activate();
    }

    private async void ShareClick(object sender,RoutedEventArgs e)
    {
        if(_sharing!=null){_sharing.Activate();return;}
        var w=_sharing=new Window
        {
            Title="Share a window · Daybreak",Owner=this,ShowInTaskbar=false,Background=Background,Foreground=Foreground,
            FontFamily=FontFamily,FontSize=14,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(540,SystemParameters.WorkArea.Width),Height=Math.Min(600,SystemParameters.WorkArea.Height),
            MinWidth=380,MinHeight=360
        };
        var root=new DockPanel{Margin=new Thickness(20)};
        var top=new StackPanel();
        top.Children.Add(new TextBlock{Text="Share windows",FontWeight=FontWeights.SemiBold,FontSize=21});
        top.Children.Add(new TextBlock{Text="Each shared window allows layout changes and shares visible button and field names with enabled Codex clients. Up to eight windows. Clicks and typing need approval. Avoid sensitive windows.",
            Style=(Style)FindResource("Note"),Margin=new Thickness(0,7,0,12)});
        _windowPicker=new ComboBox{MinHeight=34,MaxDropDownHeight=230,Padding=new Thickness(7)};
        AutomationProperties.SetAutomationId(_windowPicker,"WindowPicker");
        AutomationProperties.SetName(_windowPicker,"Choose a window");
        top.Children.Add(_windowPicker);
        var actions=new WrapPanel{Margin=new Thickness(0,9,0,12)};
        Button Action(string title,RoutedEventHandler handler)
        {
            var b=new Button{Content=title,Margin=new Thickness(0,0,8,5),Style=(Style)FindResource(typeof(Button))};
            b.Click+=handler;actions.Children.Add(b);return b;
        }
        var share=Action("Share",(_,_)=>LoadTargets(_windowPicker.SelectedItem as SharedWindow));
        AutomationProperties.SetAutomationId(share,"ShareSelection");
        share.Style=(Style)FindResource("Primary");
        Action("Refresh",async(_,_)=>{await Populate(w);LoadTargets(_interaction.Window);});
        Action("Stop sharing all",(_,_)=>{StopMic();_windows.Clear();});
        top.Children.Add(actions);
        _currentWindow=new TextBlock{Foreground=(Brush)FindResource("Mint"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
        top.Children.Add(_currentWindow);
        DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var hints=new TextBlock{Style=(Style)FindResource("Note"),Margin=new Thickness(0,12,0,0),
            Text="Try “click two” or “type Hello into three”. Review the exact request in the main window. Only empty fields can be filled. Close this panel to keep sharing."};
        DockPanel.SetDock(hints,Dock.Bottom);root.Children.Add(hints);
        _targetList=new TextBox{IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            TextWrapping=TextWrapping.Wrap,Background=(Brush)FindResource("Panel"),Foreground=Foreground,BorderThickness=new Thickness(0),Padding=new Thickness(12)};
        root.Children.Add(_targetList);
        w.Content=root;
        w.Closed+=(_,_)=>{_sharing=null;_windowPicker=null;_currentWindow=null;_targetList=null;};
        UpdateReview();
        w.Show();
        await Populate(w);
    }

    private async Task Populate(Window w)
    {
        var available=await Task.Run(WindowsTargets.Windows);
        if (_sharing!=w || _windowPicker==null)return;
        _windowPicker.ItemsSource=available;
        _windowPicker.SelectedItem=_interaction.Window;
        if (_windowPicker.SelectedIndex<0 && available.Length>0)_windowPicker.SelectedIndex=0;
    }

    private async void LoadTargets(SharedWindow? window)
    {
        if(_scanning || window==null || _operation!=null)return;
        _scanning=true;
        try
        {
            if (_interaction.Window==null) StopMic();
            _interaction.Clear();
            var revision=_interaction.Revision;
            if (_currentWindow!=null)_currentWindow.Text="Checking the window…";
            var controls=await Task.Run(()=>WindowsTargets.Scan(window));
            if (_closed.IsCancellationRequested || _interaction.Revision!=revision) return;
            if (!WindowsTargets.Same(window))
            { UpdateReview(); Inform("WINDOW","The window changed. Choose it again.");return; }
            _windows.Remember(window);
            _interaction.Set(window,controls);
            Inform("WINDOW",$"Shared {window.App}. Found {controls.Length} supported controls.");
        }
        finally {_scanning=false;}
    }

    private void RejectClick(object sender,RoutedEventArgs e)
    {
        _interaction.Reject();
        Inform("CANCELLED","No control was changed.");
    }
    private void ApproveClick(object sender,RoutedEventArgs e)=>ApplyReview(false);
    private async void ApplyReview(bool spoken)
    {
        if(_operation!=null || _interaction.Take(spoken,_control.Active) is not {} proposal)return;
        using var cancel=_operation=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Approve.IsEnabled=false;
        try
        {
            var result=await Task.Run(()=>WindowsTargets.Apply(proposal,cancel.Token));
            _interaction.Finish(proposal,result);
            if (!cancel.IsCancellationRequested && !_closed.IsCancellationRequested)
                Inform(result.Ok?"REVIEWED":"CHECK THE WINDOW",result.Message);
        }
        finally { _operation=null;Approve.IsEnabled=true; }
    }
}
