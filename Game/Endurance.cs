using Godot;
using SecondLife;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

public partial class Town
{
    private const int SoakWidth=1920, SoakHeight=1080;
    private static readonly Vector2I SoakSize=new(SoakWidth,SoakHeight);
    // Godot sizes macOS screens and windows in pixels at the largest screen scale, so a 1x panel
    // reports its points times that scale and a 1920x1080 window is half that size in points.
    private float soakMaxScale=1;
    private int soakScreen=-1, soakWindowScreen;
    private bool soakFullscreen;
    private int endurance;
    private readonly Stopwatch soakClock=new();
    private DateTimeOffset soakStart;
    private readonly List<double> frameTimes=[];
    private double lastFrame;
    private long reportedMinute,reportedDraws,peakBytes;
    private int worstQueue;
    private int startDraws;
    // The clock starts only after the window has held its target mode and size for two seconds.
    private int soakFrames;
    private ulong soakDisplayStart,soakDisplaySince,soakModeAt;
    private bool soakDisplayReady;
    private sealed record DisplayState(Window.ModeEnum Mode,Vector2I Size,int Screen,float Stretch);
    private DisplayState? soakShown;

    private DisplayState ProbeDisplay()
    {
        var window=GetWindow();
        return new(window.Mode,window.Size,window.CurrentScreen,GetViewport().GetStretchTransform().Scale.X);
    }

    private Vector2I Points(Vector2I pixels) => new((int)Math.Round(pixels.X/soakMaxScale),(int)Math.Round(pixels.Y/soakMaxScale));

    private bool SoakDisplayHeld(DisplayState state) =>
        state.Size==SoakSize && state.Mode==(soakFullscreen ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed);

    // The root viewport texture cannot be queried; its real size is read once from a rendered frame.
    private string ViewportImage()
    {
        try
        {
            using var image=GetViewport().GetTexture().GetImage();
            return image==null || image.IsEmpty() ? "unreadable" : $"({image.GetWidth()}, {image.GetHeight()})";
        }
        catch(Exception e) { return e.GetType().Name; }
    }

    // Window mode, usable screen area, window in pixels and points, canvas and content scaling,
    // so a size fallback can be attributed.
    private string DescribeDisplay(string phase)
    {
        var window=GetWindow();
        int screen=window.CurrentScreen;
        var state=ProbeDisplay();
        var size=DisplayServer.ScreenGetSize(screen);
        var usable=DisplayServer.ScreenGetUsableRect(screen);
        var points=Points(state.Size);
        var visible=GetViewport().GetVisibleRect().Size;
        return FormattableString.Invariant($"SOAK_DISPLAY phase={phase} mode={state.Mode} screen={screen}/{DisplayServer.GetScreenCount()} screen=({size.X}, {size.Y}) panel=({(int)(size.X/soakMaxScale*DisplayServer.ScreenGetScale(screen))}, {(int)(size.Y/soakMaxScale*DisplayServer.ScreenGetScale(screen))}) scale={DisplayServer.ScreenGetScale(screen)} usable={usable.Size.X}x{usable.Size.Y}+{usable.Position.X}+{usable.Position.Y} display=({state.Size.X}, {state.Size.Y}) points=({points.X}, {points.Y}) visible=({(int)visible.X}, {(int)visible.Y}) stretch={state.Stretch:F3} content={window.ContentScaleFactor}/{window.ContentScaleMode}/{window.ContentScaleAspect}/{window.ContentScaleSize.X}x{window.ContentScaleSize.Y} frames={Engine.GetFramesDrawn()}");
    }

    private bool BeginEndurance(Uri endpoint,int? seed)
    {
        if(!OS.GetCmdlineUserArgs().Contains("--endurance")) return true;
        if(fixture || !endpoint.IsLoopback || seed!=null || budget!=null ||
           DisplayServer.GetName()=="headless" || !OS.GetCmdlineUserArgs().Contains("--memory"))
            return RefuseEndurance("setup","endurance requires graphical, isolated, local inference");
        endurance=OS.GetCmdlineUserArgs().Contains("--minute")?60:7200;
        AudioServer.SetBusMute(0,true);
        // macOS clamps a window to the area left by the menu bar and Dock, so a window as large as
        // the panel needs native fullscreen; the render target is the same either way.
        for(int i=0;i<DisplayServer.GetScreenCount();i++) soakMaxScale=Math.Max(soakMaxScale,DisplayServer.ScreenGetScale(i));
        for(int i=0;i<DisplayServer.GetScreenCount();i++)
        {
            var size=DisplayServer.ScreenGetSize(i);
            var usable=DisplayServer.ScreenGetUsableRect(i);
            var points=Points(size);
            GD.Print(FormattableString.Invariant($"SOAK_SCREEN index={i} size=({size.X}, {size.Y}) points=({points.X}, {points.Y}) scale={DisplayServer.ScreenGetScale(i)} usable={usable.Size.X}x{usable.Size.Y}+{usable.Position.X}+{usable.Position.Y}"));
            if(points==SoakSize && DisplayServer.ScreenGetScale(i)==1 && soakScreen<0) soakScreen=i;
        }
        if(soakScreen<0) return RefuseEndurance("setup","endurance requires a 1920x1080 display at 1x");
        // A floating window keeps the display usable and stays drawn when another app takes focus.
        // It goes to a screen that is neither the primary display nor the reference panel when one exists;
        // macOS lists the primary display first.
        soakFullscreen=soakMaxScale==1;
        soakWindowScreen=soakScreen;
        for(int i=1;i<DisplayServer.GetScreenCount();i++) if(i!=soakScreen) { soakWindowScreen=i; break; }
        GetWindow().SizeChanged+=()=>GD.Print(DescribeDisplay("resize"));
        _=FirstDraw();
        GD.Print(FormattableString.Invariant($"SOAK_START seconds={endurance} audio={AudioServer.GetDriverName()} target=({SoakWidth}, {SoakHeight}) mode={(soakFullscreen ? "fullscreen" : "windowed")} screen={soakScreen} window_screen={soakWindowScreen} max_scale={soakMaxScale} billing={(budget==null?"off":"on")} slots={capacity}"));
        GD.Print(DescribeDisplay("init"));
        return true;
    }

    // A precondition the run cannot meet ends the process at once instead of leaving an idle window.
    private bool RefuseEndurance(string reason,string error)
    {
        GD.Print($"SOAK_FAIL reason={reason} error={error}");
        GetTree().Quit(1);
        return false;
    }

    private async Task FirstDraw()
    {
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        if(IsInsideTree()) GD.Print(DescribeDisplay("first-draw"));
    }

    // The clock and the world stay at zero until the window has held its target size for two seconds.
    private bool AwaitDisplay()
    {
        if(soakDisplayReady) return true;
        ulong now=Time.GetTicksMsec();
        var window=GetWindow();
        var state=ProbeDisplay();
        if(soakDisplayStart==0) { soakDisplayStart=soakModeAt=now; window.CurrentScreen=soakWindowScreen; }
        else if(soakFrames==1)
        {
            soakModeAt=now;
            if(soakFullscreen) window.Mode=Window.ModeEnum.Fullscreen;
            else
            {
                // The window takes the top corner of its screen that is farthest from the reference panel.
                var usable=DisplayServer.ScreenGetUsableRect(soakWindowScreen);
                bool left=DisplayServer.ScreenGetPosition(soakWindowScreen).X<DisplayServer.ScreenGetPosition(soakScreen).X;
                window.SetFlag(Window.Flags.AlwaysOnTop,true);
                window.Position=usable.Position+(left ? Vector2I.Zero : new Vector2I(usable.Size.X-SoakWidth,0));
                window.Size=SoakSize;
            }
        }
        else if(soakFullscreen && now-soakModeAt>=3000 && state.Mode!=Window.ModeEnum.Fullscreen)
        { soakModeAt=now; window.Mode=Window.ModeEnum.Fullscreen; }
        soakFrames++;
        if(state!=soakShown)
        {
            soakShown=state;
            soakDisplaySince=now;
            GD.Print(DescribeDisplay("change"));
        }
        if(SoakDisplayHeld(state) && now-soakDisplaySince>=2000)
        {
            soakDisplayReady=true;
            GD.Print(DescribeDisplay("ready")+$" viewport={ViewportImage()}");
            return true;
        }
        if(now-soakDisplayStart>=20000) FailEndurance("display",0,0);
        return false;
    }

    private bool RecordEndurance()
    {
        if(!soakClock.IsRunning)
        {
            soakStart=DateTimeOffset.UtcNow;
            soakClock.Start();
            startDraws=Engine.GetFramesDrawn();
            return false;
        }
        double elapsed=soakClock.Elapsed.TotalSeconds;
        double wall=(DateTimeOffset.UtcNow-soakStart).TotalSeconds;
        double frame=(elapsed-lastFrame)*1000;
        if(lastFrame>0) frameTimes.Add(frame);
        if(frame>100) GD.Print(FormattableString.Invariant($"SOAK_SLOW second={world.Seconds} ms={frame:F0} pending={world.Queue.Count}"));
        lastFrame=elapsed;
        worstQueue=Math.Max(worstQueue,world.Queue.Count);
        var state=ProbeDisplay();
        if(state!=soakShown) { soakShown=state; GD.Print(DescribeDisplay("change")); }
        string? reason=!SoakDisplayHeld(state) ? "display" : world.Failure!=null ? "model" : world.Deceased ? "deceased" :
            Math.Abs(wall-elapsed)>5 ? "clock" : Math.Abs(world.Seconds-elapsed)>10 ? "drift" : elapsed>endurance+10 ? "overtime" : null;
        if(reason!=null) { FailEndurance(reason,elapsed,wall); return true; }
        if(world.Seconds/60>reportedMinute)
        {
            reportedMinute=world.Seconds/60;
            frameTimes.Sort();
            peakBytes=Math.Max(peakBytes,System.Environment.WorkingSet);
            long drawn=Engine.GetFramesDrawn()-startDraws;
            GD.Print(FormattableString.Invariant($"SOAK minute={reportedMinute} utc={wall:F2} active={elapsed:F2} second={world.Seconds} count={world.Completed} pending={world.Queue.Count} running={world.Active} overdue={world.OverdueCompleted} frames={frameTimes.Count} draws={drawn} p95={frameTimes[(int)Math.Ceiling(frameTimes.Count*.95)-1]:F2} max={frameTimes[^1]:F2} mib={System.Environment.WorkingSet/1048576}"));
            // Godot skips rendering while the window is covered or on another desktop.
            if(drawn-reportedDraws<frameTimes.Count*.9) { FailEndurance("drawing",elapsed,wall); return true; }
            reportedDraws=drawn;
            frameTimes.Clear();
            if(world.Seconds%World.Day==0)
            {
                store.Save(world);
                var snapshot=store.Load()!;
                if(snapshot.Seconds!=world.Seconds || snapshot.Completed!=world.Completed || snapshot.People.Length!=500)
                { FailEndurance("snapshot",elapsed,wall); return true; }
                GD.Print($"SOAK_SAVE second={world.Seconds} residents={snapshot.People.Length}");
            }
        }
        if(world.Seconds<endurance || world.Queue.Count>0 || wall<endurance) return false;
        bool ok=world.Completed==endurance*500/1800 && world.OverdueCompleted==0 && Engine.GetFramesDrawn()>startDraws+endurance;
        GD.Print(FormattableString.Invariant($"SOAK_DONE ok={ok} utc={wall:F2} active={elapsed:F2} count={world.Completed} peakQueue={worstQueue} wait={world.MaxWait} peakMiB={peakBytes/1048576}"));
        _=StopAndQuit(ok);
        return true;
    }

    // A failure names its reason, the newest and first queued task and the model error before audio stops.
    private void FailEndurance(string reason,double elapsed,double wall)
    {
        static string Task(Request? job) => job==null?"none":$"{job.Kind}#{job.Id}@{job.Actor}";
        GD.Print(FormattableString.Invariant($"SOAK_FAIL reason={reason} second={world.Seconds} utc={wall:F2} active={elapsed:F2} count={world.Completed} pending={world.Queue.Count} running={world.Active} last={Task(world.Queue.LastOrDefault())} head={Task(world.Queue.FirstOrDefault())} error={world.Failure ?? "none"}"));
        GD.Print(DescribeDisplay("fail"));
        _=StopAndQuit(false);
    }
}
