using System.Text.Json;

namespace Daybreak.Voice;

internal readonly record struct Pixel(int X,int Y);
internal sealed record ClientArea(int Left,int Top,int Width,int Height,uint Dpi,nint Focus);
internal sealed record Surface(ClientArea Area,int Width,int Height,string Pixels,string? FocusId)
{
    // Coordinates refer to the centres of pixels in the delivered JPEG.
    internal Pixel Map(Pixel p)
    {
        if(p.X<0 || p.X>=Width || p.Y<0 || p.Y>=Height)throw new ArgumentException("Choose a point inside the snapshot.");
        return new(Area.Left+(int)((2L*p.X+1)*Area.Width/(2L*Width)),
            Area.Top+(int)((2L*p.Y+1)*Area.Height/(2L*Height)));
    }
}
internal sealed record Gesture(string Action,Pixel? From=null,Pixel? To=null,string? Text=null);

internal sealed partial class Commands
{
    internal static readonly string[] PointerActions=["click","double_click","right_click","move","scroll_up","scroll_down"];
    internal static readonly string[] Keys=["Tab","Shift+Tab","Enter","Escape","Space","Backspace","Left","Right","Up","Down",
        "Home","End","PageUp","PageDown","Ctrl+F","Ctrl+A","Ctrl+Plus","Ctrl+Minus","Ctrl+0"];
    internal static bool IsGesture(string name)=>name is "daybreak_pointer" or "daybreak_drag" or "daybreak_key" or "daybreak_write";
    private sealed record Snapshot(string Id,SharedWindow Target,Surface Image,byte[] Jpeg,long Until);
    private Snapshot? _shot;
    internal long InputUntil=>_shot?.Until??long.MaxValue;
    internal void ExpireInput(){if(now()>=InputUntil)_shot=null;}

    private Reply BindImage(Reply reply,SharedWindow target)
    {
        if(reply is not {Ok:true,Surface:{} image,Jpeg:{} jpeg})return reply;
        var shot=new Snapshot(Key(),target,image,jpeg,Math.Min(_expires,now()+60_000));
        _shot=shot;
        var details=new{summary=reply.Message,snapshot=shot.Id,width=image.Width,height=image.Height,
            expires=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+Math.Max(0,shot.Until-now()),
            keyboard=image.FocusId!=null,coordinates="Zero-based JPEG pixels from top left. One reviewed action only."};
        return reply with {Message=JsonSerializer.Serialize(details),Surface=null};
    }

    private Plan PrepareGesture(string name,JsonElement args)
    {
        ExpireInput();
        var shot=_shot;
        if(shot==null || Field(args,"snapshot")!=shot.Id)throw new ArgumentException("Use the latest approved image in this chat. Request a new snapshot if stale.");
        var target=shot.Target;
        var image=shot.Image;
        Require(Valid(target) && desktop.Foreground()==target,"The selected window must still be in front.");
        string action=Field(args,"action");
        Gesture gesture;
        string description;
        if(name is "daybreak_pointer" or "daybreak_drag")
        {
            Pixel Point(string x,string y)
            {
                var p=new Pixel(args.GetProperty(x).GetInt32(),args.GetProperty(y).GetInt32());
                _=image.Map(p);
                return p;
            }
            var start=Point("x","y");
            if(name=="daybreak_drag")
            {
                var end=Point("toX","toY");
                Require(start!=end,"Select two different points.");
                gesture=new("drag",start,end);
                description=$"Drag from ({start.X}, {start.Y}) to ({end.X}, {end.Y})";
            }
            else
            {
                Require(PointerActions.Contains(action),"Unknown mouse action.");
                gesture=new(action,start);
                string verb=action switch{"click"=>"Click","double_click"=>"Double-click","right_click"=>"Right-click",
                    "scroll_down"=>"Scroll down one notch","scroll_up"=>"Scroll up one notch",_=>"Move pointer"};
                description=$"{verb} at ({start.X}, {start.Y})";
            }
            description+=$" in the {image.Width} × {image.Height} snapshot";
        }
        else
        {
            Require(image.FocusId!=null,"Keyboard focus could not be verified. Try an accessible control.");
            if(name=="daybreak_write")
            {
                string text=Field(args,"text");
                Require(Plain(text) && !Sensitive.IsMatch(text),"Enter short, non-sensitive text.");
                gesture=new("write",Text:text);
                description=$"Fill the focused empty field with {Quote(text)} without submitting";
            }
            else
            {
                Require(Keys.Contains(action),"Unsupported key.");
                gesture=new(action);
                description=$"Press {action} once"+(action is "Enter" or "Space"?" (can activate a control or submit)":"");
            }
        }
        _shot=null; // One proposal consumes the target even if cancelled or declined.
        object preview=new{image=shot.Jpeg,width=image.Width,height=image.Height,
            x=gesture.From?.X,y=gesture.From?.Y,toX=gesture.To?.X,toY=gesture.To?.Y,action=gesture.Action};
        // Retain only the binding while awaiting the decision, never the full frame.
        long until=shot.Until;
        return new($"{description} in {Describe(target)}?\nReview the exact target. This action may change the app.",deadline=>
        {
            if(!Available || !Valid(target) || desktop.Foreground()!=target || now()>=Math.Min(deadline,until))
                return Reply.Fail("Focus changed or the snapshot expired. No input sent.");
            return desktop.Input(target,image,gesture,Math.Min(deadline,until));
        },until,preview);
    }
}
