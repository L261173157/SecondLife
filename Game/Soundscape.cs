using System.Linq;
using Godot;
using System;
using SecondLife;

public sealed partial class Soundscape : Node
{
    private readonly AudioStreamPlayer water=new(),foot=new(),bell=new(),market=new(),wind=new(),eventSound=new(),tools=new(),birds=new(),insects=new();
    private AudioStreamPlayer[] channels=[];
    private AudioStreamWav[] clips=[];
    private Vector2 last;
    private float distance;
    private long watch=-1;
    private int ledger=-1;
    private int mixBus,ambientBus,actionBus;
    private float duck;
    private AudioEffectCapture? probe;
    private double probeTime;
    private float probePeak;
    private long probeFrames;
    private static int Bus(string name,string send)
    {
        int i=AudioServer.BusCount;
        AudioServer.AddBus();
        AudioServer.SetBusName(i,name);
        AudioServer.SetBusSend(i,send);
        return i;
    }
    private const int Rate=22050;
    private static AudioStreamWav Make(float seconds,int sound,bool loop=false)
    {
        int n=(int)(Rate*seconds);
        byte[] data=new byte[2*n];
        var rng=new Random(52+sound);
        double low=0,breeze=0,peak=0,energy=0;
        for(int i=0;i<n;i++)
        {
            double t=(double)i/Rate;
            double noise=rng.NextDouble()*2-1;
            low+=.074*(noise-low); breeze+=.008*(noise-breeze);
            double Tone(double f)=>Math.Sin(2*Math.PI*f*t);
            double Strike(double f,double decay,double offset=0)=>t<offset?0:
                Math.Sin(2*Math.PI*f*(t-offset))*Math.Exp(-decay*(t-offset));
            double Chirp(double delay,double pitch)
            {
                double u=t-delay;
                if(u<0 || u>.21) return 0;
                return .14*Math.Sin(Math.PI*u/.21)*Math.Sin(Math.Tau*(pitch*u+2100*u*u-8700*u*u*u));
            }
            double beat=t%1.38;
            double a=sound switch {
                0=>.51*low*(.65+.3*Tone(.5))+.15*breeze+.025*Tone(415+2*Tone(1.5))*Math.Pow(.5+.5*Tone(3),7),
                1=>(low+.08*noise+.3*Tone(96))*Math.Exp(-31*t),
                2=>.30*Strike(166,2.6)+.16*Strike(337,3)+.1*Strike(521,3.3)+.21*Strike(166,2.2,.57),
                3=>.25*low+.046*Tone(654)*Math.Pow(.5+.5*Tone(.5),32)+.032*Tone(880)*Math.Pow(.5+.5*Tone(.75),40)
                    +.025*Tone(171+Tone(.25))*Math.Pow(.5+.5*Tone(2.25),4),
                4=>.58*breeze*(.65+.3*Tone(.25))+.05*low,
                5=>.24*Strike(1490,14)+.16*Strike(2180,18,.058)+.11*Strike(1160,15,.105),
                6=>(.29*Tone(179)+.18*Tone(403)+low)*Math.Exp(-20*beat),
                7=>.25*Strike(138,26)+.17*Strike(264,33)+.07*Strike(150,40,.06),
                8=>Chirp(1,2310)+Chirp(1.24,2570)+Chirp(1.56,2230)+Chirp(5.8,1920)+Chirp(6.2,2410)
                    +Chirp(11.6,2100)+Chirp(11.82,2280),
                9=>.11*(Tone(3410)+.32*Tone(3630))*Math.Pow(.5+.5*Tone(18),5)*Math.Pow(.5+.5*Tone(.75),3)
                    +.043*Tone(2870)*Math.Pow(.5+.5*Tone(13),4)*Math.Pow(.5+.5*Tone(.5),3),
                _=>throw new InvalidOperationException()
            };
            double sample=a*Math.Min(1,Math.Min(i,n-i)/120.0);
            energy+=sample*sample;
            peak=Math.Max(peak,Math.Abs(sample));
            short value=(short)(Math.Clamp(sample,-1,1)*30000);
            data[i*2]=(byte)value; data[i*2+1]=(byte)(value>>8);
        }
        if(peak>=1 || energy/n<.000001) throw new InvalidOperationException("Invalid audio range");
        return new AudioStreamWav{Data=data,Format=AudioStreamWav.FormatEnum.Format16Bits,MixRate=Rate,
            LoopMode=loop?AudioStreamWav.LoopModeEnum.Forward:AudioStreamWav.LoopModeEnum.Disabled,LoopEnd=n};
    }
    public override void _Ready()
    {
        mixBus=Bus("Qingxi","Master");
        ambientBus=Bus("Ambient","Qingxi");
        actionBus=Bus("Foley","Qingxi");
        AudioServer.AddBusEffect(mixBus,new AudioEffectHardLimiter{CeilingDb=-1.5f,Release=.12f});
        channels=[water,foot,bell,market,wind,eventSound,tools,birds,insects];
        clips=[Make(6,0,true),Make(.22f,1),Make(3,2),Make(8,3,true),Make(8,4,true),Make(.55f,5),Make(5.52f,6,true),Make(.24f,7),Make(14,8,true),Make(8,9,true)];
        for(int i=0;i<channels.Length;i++) { AddChild(channels[i]); channels[i].Stream=clips[i>=7?i+1:i]; }
        foreach(var p in channels) p.Bus=p==eventSound || p==foot || p==bell?"Foley":"Ambient";
        if(OS.GetCmdlineUserArgs().Contains("--mix-test"))
        {
            AudioServer.SetBusMute(0,true);
            probe=new AudioEffectCapture{BufferLength=2};
            AudioServer.AddBusEffect(mixBus,probe);
            foreach(var p in channels) {p.VolumeDb=6; p.Play();}
        }
        if(OS.GetCmdlineUserArgs().Contains("--smoke")) GD.Print($"AUDIO_READY clips={clips.Length} rate={Rate}");
    }
    public override void _Process(double delta)
    {
        if(probe==null) return;
        int n=probe.GetFramesAvailable();
        if(n>0)
        {
            foreach(var v in probe.GetBuffer(n))
                probePeak=Math.Max(probePeak,Math.Max(Math.Abs(v.X),Math.Abs(v.Y)));
            probeFrames+=n;
        }
        probeTime+=delta;
        if(probeTime<1.5) return;
        if(probeTime<2.1) { Silence(); return; }
        bool ok=probeFrames>=AudioServer.GetMixRate() && probePeak is >.5f and <.85f;
        GD.Print($"MIX_TEST ok={ok} frames={probeFrames} peak={probePeak:F4}");
        GetTree().Quit(ok?0:1);
    }
    public void Silence()
    {
        foreach(var p in channels) if(p.Playing) p.Stop();
    }
    public override void _ExitTree()
    {
        Silence();
        foreach(var p in channels) p.Stream=null;
        foreach(var clip in clips) clip.Dispose();
        foreach(int i in new[]{actionBus,ambientBus,mixBus}) if(i>0) AudioServer.RemoveBus(i);
    }

    public void Update(World w,Vector2 pos,double time,float gain)
    {
        if(probe!=null) return;
        bool active=gain>0 && w.Failure==null && !w.Asleep && !w.Deceased;
        bool foreground=eventSound.Playing || bell.Playing;
        duck=Mathf.MoveToward(duck,foreground?-5:0,(float)GetProcessDeltaTime()*(foreground?80:9));
        AudioServer.SetBusVolumeDb(ambientBus,duck-2);
        float level=Mathf.LinearToDb(Math.Max(.0001f,gain));
        bool day=w.Seconds%World.Day is >=1050 and <2700;
        void Layer(AudioStreamPlayer p,bool play,float attenuation)
        {
            float target=active && play?level-attenuation:-60;
            if(!p.Playing && target>-60) {p.VolumeDb=-60;p.Play();}
            p.VolumeDb=Mathf.MoveToward(p.VolumeDb,target,(float)GetProcessDeltaTime()*65);
            if(p.Playing && p.VolumeDb<=-60) p.Stop();
        }
        Layer(water,w.Location is 0 or 7,Math.Max(0,460-pos.Y)*.047f);
        Layer(market,w.Location is 1 or 2 && day,Math.Abs(pos.X-530)*.021f);
        bool wild=w.Location is 0 or 6 or 7;
        Layer(birds,wild && w.Seconds%3600 is >=750 and <1500,6);
        Layer(insects,wild && w.Seconds%3600 is <750 or >=2850,10);
        Layer(wind,true,day?6:1);
        Layer(tools,w.Location==3 && day,4+pos.DistanceTo(new(580,230))*.035f);
        eventSound.VolumeDb=foot.VolumeDb=bell.VolumeDb=level-4;
        if(active && ledger>=0 && w.Ledger.Count>ledger && (w.Ledger[^1].From==-1 || w.Ledger[^1].To==-1)) eventSound.Play();
        ledger=w.Ledger.Count;
        if(last!=Vector2.Zero && pos!=last) distance+=Math.Min(20,pos.DistanceTo(last));
        if(active && pos!=last && distance>=28)
        {
            foot.Stream=clips[pos.Y>425 && w.Location is 0 or 7?7:1];
            foot.PitchScale=1+.05f*Mathf.Sin((float)time*14);
            foot.Play(); distance%=28;
        }
        if(active && watch>=0 && w.Seconds/300!=watch && w.Seconds%3600 is <900 or >=3000) bell.Play();
        if(!active) Silence();
        last=pos; watch=w.Seconds/300;
    }
}
