using Godot;
using SecondLife;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

public partial class Town
{
    private int endurance;
    private readonly Stopwatch soakClock=new();
    private DateTimeOffset soakStart;
    private readonly List<double> frameTimes=[];
    private double lastFrame;
    private long reportedMinute,peakBytes;
    private int worstQueue;
    private int startDraws;
    private void BeginEndurance(Uri endpoint,int? seed)
    {
        if(!OS.GetCmdlineUserArgs().Contains("--endurance")) return;
        if(fixture || !endpoint.IsLoopback || seed!=null || budget!=null ||
           DisplayServer.GetName()=="headless" || !OS.GetCmdlineUserArgs().Contains("--memory"))
            throw new InvalidOperationException("endurance requires graphical, isolated, local inference");
        endurance=OS.GetCmdlineUserArgs().Contains("--minute")?60:7200;
        AudioServer.SetBusMute(0,true);
        GD.Print($"SOAK_START seconds={endurance} audio={AudioServer.GetDriverName()} display={GetWindow().Size} slots={capacity}");
    }

    private bool RecordEndurance()
    {
        if(!soakClock.IsRunning)
        {
            soakStart=DateTimeOffset.UtcNow;
            soakClock.Start();
            startDraws=Engine.GetFramesDrawn();
        }
        double elapsed=soakClock.Elapsed.TotalSeconds;
        double wall=(DateTimeOffset.UtcNow-soakStart).TotalSeconds;
        if(lastFrame>0) frameTimes.Add((elapsed-lastFrame)*1000);
        lastFrame=elapsed;
        worstQueue=Math.Max(worstQueue,world.Queue.Count);
        if(world.Failure!=null || world.Deceased || Math.Abs(wall-elapsed)>5 ||
            Math.Abs(world.Seconds-elapsed)>10 || elapsed>endurance+10)
        {
            GD.Print($"SOAK_FAIL second={world.Seconds} utc={wall:F2} active={elapsed:F2} count={world.Completed} reason={world.Failure}");
            GetTree().Quit(1);
            return true;
        }
        if(world.Seconds/60>reportedMinute)
        {
            reportedMinute=world.Seconds/60;
            frameTimes.Sort();
            peakBytes=Math.Max(peakBytes,System.Environment.WorkingSet);
            GD.Print(FormattableString.Invariant($"SOAK minute={reportedMinute} utc={wall:F2} active={elapsed:F2} count={world.Completed} pending={world.Queue.Count} overdue={world.OverdueCompleted} frames={frameTimes.Count} draws={Engine.GetFramesDrawn()-startDraws} p95={frameTimes[(int)Math.Ceiling(frameTimes.Count*.95)-1]:F2} max={frameTimes[^1]:F2} mib={System.Environment.WorkingSet/1048576}"));
            frameTimes.Clear();
            if(world.Seconds%World.Day==0)
            {
                store.Save(world);
                var snapshot=store.Load()!;
                if(snapshot.Seconds!=world.Seconds || snapshot.Completed!=world.Completed || snapshot.People.Length!=500)
                    throw new InvalidOperationException("endurance snapshot");
                GD.Print($"SOAK_SAVE second={world.Seconds} residents={snapshot.People.Length}");
            }
        }
        if(world.Seconds<endurance || world.Queue.Count>0 || wall<endurance) return false;
        bool ok=world.Completed==endurance*500/1800 && world.OverdueCompleted==0 && Engine.GetFramesDrawn()>startDraws+endurance;
        GD.Print(FormattableString.Invariant($"SOAK_DONE ok={ok} utc={wall:F2} active={elapsed:F2} count={world.Completed} peakQueue={worstQueue} wait={world.MaxWait} peakMiB={peakBytes/1048576}"));
        sound.Silence();
        GetTree().Quit(ok?0:1);
        return true;
    }
}
