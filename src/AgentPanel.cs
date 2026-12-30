using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Daybreak.Voice;

public partial class MainWindow
{
    private readonly Agents _agents=new(AgentReader.Local(),()=>Environment.TickCount64,OpenAgent);
    private Window? _agentView;
    private Action? _paintAgents;
    private static bool OpenAgent(Guid id)
    {
        if(id==Guid.Empty)return false;
        try
        {
            using var request=Process.Start(new ProcessStartInfo($"codex://threads/{id:D}"){UseShellExecute=true});
            return true;
        }
        catch(Exception e) when(e is not OutOfMemoryException){return false;}
    }

    private void SetupAgents()
    {
        _control.Features.Add(_agents);
        _agents.Changed+=()=>{
            AgentPicker.Content=_agents.Draft!=null?"Review draft":"Agents";
            if (!_agents.Names.Any() && !_closed.IsCancellationRequested)
            {
                StopMic();
                Input.Clear();
                Inform("AGENTS","Agent sharing is off.");
            }
            _paintAgents?.Invoke();
        };
    }

    private void ChooseAgents(object sender,RoutedEventArgs e)
    {
        if(_agentView!=null){_agentView.Activate();return;}
        var w=_agentView=new Window
        {
            Title="Agents · Daybreak Voice Assist",Owner=this,Background=Background,Foreground=Foreground,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=14,
            Width=Math.Min(570,SystemParameters.WorkArea.Width),Height=Math.Min(620,SystemParameters.WorkArea.Height),
            MinWidth=390,MinHeight=400,ShowInTaskbar=false
        };
        var root=new StackPanel{Margin=new Thickness(22)};
        TextBlock Note(string text)
        {
            var note=new TextBlock{Text=text,Style=(Style)FindResource("Note"),Margin=new Thickness(0,8,0,8)};
            root.Children.Add(note);return note;
        }
        Button Add(Panel panel,string text,RoutedEventHandler handler,bool primary=false)
        {
            var b=new Button{Content=text,Margin=new Thickness(0,5,7,5),HorizontalAlignment=HorizontalAlignment.Left,
                Style=(Style)FindResource(primary?"Primary":typeof(Button))};
            b.Click+=handler;panel.Children.Add(b);return b;
        }
        root.Children.Add(new TextBlock{Text="Agents on this PC",FontSize=22,FontWeight=FontWeights.SemiBold});
        Note("Choose exact local Codex conversations. Only aliases and turn status are shared by default. Grant access only to conversations you trust.");
        var list=new ComboBox{MinHeight=36,Padding=new Thickness(8),MaxDropDownHeight=210,IsEnabled=false};
        root.Children.Add(list);
        Note("Spoken name, for example Hart 21 or Studio");
        var alias=new TextBox{MaxLength=36,Padding=new Thickness(8),FontSize=16};
        root.Children.Add(alias);
        var excerpt=new CheckBox{Content="Also share the latest visible reply (up to 240 characters)",
            Foreground=Foreground,Margin=new Thickness(0,12,0,4)};
        root.Children.Add(excerpt);
        list.SelectionChanged+=(_,_)=>{
            alias.Text=list.SelectedItem is AgentChoice item?Agents.Suggest(item.Title):"";
            excerpt.IsChecked=false;
        };
        var buttons=new WrapPanel();root.Children.Add(buttons);
        var feedback=Note("Load local names to choose a conversation. No messages are sent.");
        var names=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=(Brush)FindResource("Mint")};
        root.Children.Add(names);
        var draft=Note("");
        var actions=new WrapPanel();
        root.Children.Add(actions);
        long generation=0;
        Add(buttons,"Load names",async(_,_)=>{
            long version=++generation;
            feedback.Text="Checking local conversations…";
            try
            {
                var items=await Task.Run(_agents.Discover);
                if(w!=_agentView || version!=generation)return;
                if(_agents.Private){_agents.Clear();return;}
                list.ItemsSource=items;
                list.IsEnabled=items.Length>0;
                feedback.Text=items.Length>0?"Choose one conversation and give it a unique spoken name.":"No indexed conversations found.";
            }
            catch(Exception ex) when(ex is not OutOfMemoryException){feedback.Text="Check CODEX_HOME, the local session index and Private display.";}
        });
        Add(buttons,"Share",(_,_)=>{
            if(list.SelectedItem is not AgentChoice choice)return;
            if(excerpt.IsChecked==true && MessageBox.Show(w,
                "Excerpts may contain private data. Allow this PC and enabled Codex clients to read this conversation’s latest visible update?",
                "Share excerpts?", MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            StopMic();
            feedback.Text=_agents.Add(alias.Text,choice,excerpt.IsChecked==true)?
                "Shared until pause or exit. Try “read "+alias.Text+"”.":
                "Check for a duplicate, private or unavailable conversation. Use a unique name with letters and numbers.";
        },true);
        Add(buttons,"Clear all",(_,_)=>{StopMic();_agents.Clear();});
        Add(actions,"Open chat and copy draft",(_,_)=>{
            if(!_agents.Review(out string message)){feedback.Text="Draft expired or the conversation is unavailable.";return;}
            try{Clipboard.SetText(message);feedback.Text="Draft copied. Check the recipient, paste and send in Codex yourself.";}
            catch(System.Runtime.InteropServices.COMException){feedback.Text="Clipboard unavailable. No message was sent.";}
        },true);
        Add(actions,"Discard",(_,_)=>_agents.Discard());
        _paintAgents=()=>{
            names.Text="Shared · "+(_agents.Names.Any()?string.Join(", ",_agents.Names):"None");
            draft.Text=_agents.Draft is {} d?$"Draft for {d.Alias} · nothing sent\n{d.Message}":"Say “ask” followed by a shared name and your message. Review drafts here before opening the conversation.";
            actions.Visibility=_agents.Draft==null?Visibility.Collapsed:Visibility.Visible;
            if(!_agents.Names.Any())
            {
                generation++;
                list.ItemsSource=null;list.IsEnabled=false;alias.Clear();excerpt.IsChecked=false;
                feedback.Text="Nothing shared. Private display must be off to load names.";
            }
        };
        _paintAgents();
        w.Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        w.Closed+=(_,_)=>{generation++;_agentView=null;_paintAgents=null;};
        w.Show();
    }
}
