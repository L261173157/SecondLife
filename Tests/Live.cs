using SecondLife;
using System.Diagnostics;

static class Live
{
    public static async Task Run(int size,int days,int talks)
    {
        int realtime=int.Parse(Environment.GetEnvironmentVariable("SL_LIVE_SECONDS")??"0");
        if(realtime<0 || days<0 || talks<0 || realtime>0 && days>0) throw new ArgumentException("Use zero days for realtime sampling");
        bool secondary=Environment.GetEnvironmentVariable("SL_LIVE_PORT")=="18420";
        string run=secondary?".tools/llm/secondary":".tools/llm";
        int port=secondary?18420:18419;
        using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(60)};
        http.DefaultRequestHeaders.Authorization=new("Bearer",File.ReadAllText(Path.Combine(run,"local.key")).Trim());
        var model=new HttpBrain(http,new Uri($"http://127.0.0.1:{port}/v1/chat/completions"),"qwen",false,constrained:true);
        var w=World.Create(size);
        var timer=Stopwatch.StartNew();
        var latency=new List<double>();
        long peak=0;
        using var db=new Store(":memory:");
        string[] lines=["今儿渡口水势如何？","你在镇上做什么营生？","家里人最近都好吗？","眼下可有空说会儿话？","市上有新茶吗？"];
        async Task Drain(int slots)
        {
            while(w.Queue.Count>0)
            {
                w.Pump(model,slots);
                peak=Math.Max(peak,System.Environment.WorkingSet);
                if(w.Failure!=null) throw new Exception($"{w.Failure} {w.Queue[0].Kind} completed={w.Completed}");
                if(w.Deceased && w.Active==0) throw new Exception("player died with pending work");
                if(w.Active>0) await Task.Delay(5);
            }
        }
        int echo=0;
        for(int i=0;i<talks;i++)
        {
            double start=timer.Elapsed.TotalMilliseconds;
            w.Speak(i%size,lines[i%lines.Length]);
            await Drain(1);
            if(w.Diary.Count!=0) throw new Exception("spurious agreement");
            var said=w.People[i%size].Conversations.Last().Said;
            if(said==lines[i%lines.Length] || said.Length<3) echo++;
            latency.Add(timer.Elapsed.TotalMilliseconds-start);
            if(i<3 || i%20==19)Console.WriteLine($"dialogue {i+1}: {latency.Last():F0} ms {w.LastLine}");
        }
        if(talks>0) Console.WriteLine($"echoOrShort={echo} P95={latency.Order().ElementAt((int)Math.Ceiling(.95*talks)-1):F0} ms");
        if(realtime>0)
        {
            var utc=DateTimeOffset.UtcNow;
            var clock=Stopwatch.StartNew();
            int peakQueue=0;
            bool strict=Environment.GetEnvironmentVariable("SL_STRICT_CLOCK")=="1";
            for(int second=1;second<=realtime;)
            {
                if(clock.Elapsed.TotalSeconds>=second)
                {
                    double wall=(DateTimeOffset.UtcNow-utc).TotalSeconds;
                    if(strict && Math.Abs(wall-second)>5)
                        throw new Exception($"wall clock gap: UTC={wall:F2}s active={clock.Elapsed.TotalSeconds:F2}s tick={second}");
                    w.Advance(1);
                    if(w.Seconds!=second) throw new Exception($"clock stalled at {w.Seconds}");
                    if(second%60==0) Console.WriteLine($"wall={clock.Elapsed.TotalSeconds:F2} second={second} pending={w.Queue.Count} count={w.Completed}");
                    second++;
                }
                peakQueue=Math.Max(peakQueue,w.Queue.Count);
                peak=Math.Max(peak,Environment.WorkingSet);
                w.Pump(model,8);
                if(w.Failure!=null) throw new Exception(w.Failure.ToString());
                await Task.Delay(20);
            }
            await Drain(8);
            Console.WriteLine($"utcElapsed={(DateTimeOffset.UtcNow-utc).TotalSeconds:F2}");
            Console.WriteLine($"realtime={realtime} peakQueue={peakQueue} maxWait={w.MaxWait} tail={clock.Elapsed.TotalSeconds-realtime:F2}s");
        }
        for(int d=0;d<days;d++)
        {
            for(int step=0;step<60;step++)
            {
                w.Advance(60);
                await Drain(8);
                if(step%5==4) Console.WriteLine($"{w.Clock} count={w.Completed} elapsed={timer.Elapsed.TotalSeconds:F1}s");
            }
            db.Save(w); w=db.Load()!;
        }
        Console.WriteLine($"DONE n={size} days={days} tasks={w.Completed} elapsed={timer.Elapsed.TotalSeconds:F1}s peakMB={peak/1048576}");
    }
}
