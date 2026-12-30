using Daybreak.Voice;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

internal static class DesktopFixture
{
    internal static bool Run(string[] args)
    {
        if(args.Length==0 || args[0] is not ("--test-ui" or "--sample" or "--vision-sample"))return false;
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")
            throw new InvalidOperationException("Disposable hosted Windows runner required.");
        if(args[0]=="--vision-sample")
        {
            using var frame=new System.Windows.Forms.Form{
                Text="Daybreak colour fixture",ClientSize=new System.Drawing.Size(480,240),
                BackColor=System.Drawing.Color.DarkBlue
            };
            var pad=new System.Windows.Forms.Panel{Dock=System.Windows.Forms.DockStyle.Left,
                Width=240,BackColor=System.Drawing.Color.OrangeRed};
            var entry=new System.Windows.Forms.TextBox{Left=280,Top=175,Width=140,AccessibleName="Input fixture"};
            frame.Controls.Add(pad);
            frame.Controls.Add(entry);
            bool pressed=false;
            pad.MouseDown+=(_,e)=>pressed=e.Button==System.Windows.Forms.MouseButtons.Left && Math.Abs(e.X-120)<8 && Math.Abs(e.Y-120)<8;
            pad.MouseUp+=(_,e)=>{
                if(pressed && Math.Abs(e.Y-120)<8)
                    frame.Text=Math.Abs(e.X-120)<8?"Daybreak clicked":Math.Abs(e.X-360)<8?"Daybreak dragged":"Wrong coordinates";
                pressed=false;
            };
            entry.KeyDown+=(_,e)=>{if(e.KeyCode==System.Windows.Forms.Keys.Right)frame.Text="Daybreak key received";};
            entry.TextChanged+=(_,_)=>{if(entry.Text=="Apricot")frame.Text="Daybreak text received";};
            frame.Shown+=(_,_)=>{frame.Activate();entry.Focus();};
            System.Windows.Forms.Application.Run(frame);
            return true;
        }
        if(args[0]=="--sample")
        {
            var app=new Application();
            var button=new Button{Content="Press sample",Height=50};
            var box=new TextBox{Height=35};
            var secret=new PasswordBox{Height=35};
            AutomationProperties.SetName(secret,"Hidden example");
            AutomationProperties.SetName(box,"Sample field");
            button.Click+=(_,_)=>button.Content=box.Text=="Hello studio"?"Completed":"Incorrect";
            var window=new Window{Title="Daybreak test target",Width=440,Height=300,
                Content=new StackPanel{Children={box,secret,button}}};
            app.Run(window);
            return true;
        }
        using var child=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--sample")
            {UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden})!;
        try
        {
            SharedWindow? w=null;
            Target[] list=[];
            for(int i=0;i<60;i++)
            {
                Thread.Sleep(150);
                w=WindowsTargets.Windows().SingleOrDefault(x=>x.Process==child.Id && x.Caption=="Daybreak test target");
                if(w==null)continue;
                list=WindowsTargets.Scan(w);
                if(list.Any(t=>t.Label=="Press sample"))break;
            }
            if(w==null || list.Any(t=>t.Label=="Hidden example"))throw new Exception("Window isolation or password check failed");
            var field=list.Single(t=>t.Label=="Sample field" && t.Entry);
            var buttonTarget=list.Single(t=>t.Label=="Press sample" && !t.Entry);
            Proposal Review(Target t,string text="")=>new(w,t,text,Environment.TickCount64+10000);
            bool Apply(Proposal p)=>WindowsTargets.Apply(p,CancellationToken.None).Ok;
            if(Apply(Review(buttonTarget with {Id="expired"})) || Apply(Review(field,"test") with {Until=0}))
                throw new Exception("Stale review accepted");
            if(!Apply(Review(field,"Hello studio")) || Apply(Review(field,"Overwrite")))
                throw new Exception("Empty field protection failed");
            if(!Apply(Review(buttonTarget)))throw new Exception("Button failed");
            Thread.Sleep(300);
            if(!WindowsTargets.Scan(w).Any(t=>t.Label=="Completed") || Apply(Review(buttonTarget)))
                throw new Exception("Changed target reused");
            Console.WriteLine("PASS real UI Automation button, empty field, password exclusion, stale target and expiry");
            foreach(var action in new[]{"left","right","maximise","minimise","restore"})
            {
                if(!WindowsTargets.Move(w,action).Ok)throw new Exception("Window action unavailable "+action);
                Thread.Sleep(300);
                var element=AutomationElement.FromHandle(w.Handle);
                var pattern=(WindowPattern)element.GetCurrentPattern(WindowPattern.Pattern);
                var state=pattern.Current.WindowVisualState;
                if(action=="maximise" && state!=WindowVisualState.Maximized ||
                    action=="minimise" && state!=WindowVisualState.Minimized ||
                    action=="restore" && state==WindowVisualState.Minimized)throw new Exception("Unexpected state "+state);
                if(action is "left" or "right")
                {
                    var bounds=element.Current.BoundingRectangle;
                    if((bounds.Left+bounds.Width/2<SystemParameters.PrimaryScreenWidth/2)!=(action=="left"))
                        throw new Exception("Wrong half");
                }
            }
            Console.WriteLine("PASS shared window placement and state changes");
            return true;
        }
        finally
        {
            if(!child.HasExited){child.CloseMainWindow();if(!child.WaitForExit(4000))throw new Exception("Fixture still running");}
        }
    }
}
