using Godot;
using System.Linq;
using SecondLife;
using System;
using System.Net.Http;
using System.Threading.Tasks;

public partial class Town : Node2D
{
    private readonly Waterfront scene=new();
    private bool marketTest;
    private ulong previousFrame;
    private readonly System.Collections.Generic.List<double> sampleFrames=new();
    private readonly Soundscape sound=new();
    private float volume=.42f;
    private bool names;
    private World world = null!;
    private Store store = null!;
    private IBrain brain = null!;
    private readonly System.Net.Http.HttpClient http = new() { Timeout = TimeSpan.FromSeconds(45) };
    private DailyBudget? budget;
    private int capacity;
    private double refresh;
    private string costs = "";
    private readonly Label metrics = new();
    private readonly Label status = new(), speech = new(), hint = new();
    private readonly LineEdit input = new();
    private readonly OptionButton successors=new();
    private readonly Button resumeLife=new(){Text="继续人生"};
    private void ChooseLife()
    {
        if(!world.ContinueAs(successors.Selected==0?null:successors.GetItemId(successors.Selected))) return;
        input.Clear();
        player=target=new Vector2(320,390);
        page=0;
        LayoutTown();
        store.Save(world);
        successors.Visible=resumeLife.Visible=false;
    }
    private readonly Button retry = new();
    private readonly System.Collections.Generic.Dictionary<int,Vector2> positions=new();
    private int page;
    private long revision;
    private long displayedId;
    private int displayedActor=-1;
    private readonly Label journal=new();
    private void LayoutTown()
    {
        var locals=world.People.Select((r,i)=>(r,i)).Where(x=>world.Local(x.i) && x.r.Place==world.Location).ToArray();
        if(page*100>=locals.Length) page=0;
        positions.Clear();
        var random=new Random(294+world.Location*13+page);
        foreach(var entry in locals.Skip(page*100).Take(100))
        {
            // Best-candidate spacing keeps crowds legible without lining them up.
            Vector2 point=default;
            float best=-1;
            for(int attempt=0;attempt<22;attempt++)
            {
                var test=new Vector2(random.Next(42,1078),random.Next(251,world.Location is 0 or 7?420:466));
                float distance=positions.Values.Select(p=>test.DistanceSquaredTo(p)).DefaultIfEmpty(1).Min();
                if(test.DistanceTo(new Vector2(320,390))<44 || test.X<170 && test.Y<320) continue;
                if(distance>best){best=distance;point=test;}
            }
            positions[entry.i]=best<0 ? new Vector2(675,320) : point;
        }
        if(!positions.ContainsKey(selected)) selected=positions.Keys.FirstOrDefault(-1);
    }

    private void Trade(string action)
    {
        if(world==null || !positions.TryGetValue(selected,out var point) || player.DistanceTo(point)>105) return;
        string state=action switch {"交付"=>"已到场","还款"=>"待还款",_=>"已做工"};
        var due=world.Diary.FirstOrDefault(p=>p.Id==displayedId && p.Actor==selected && p.Status==state);
        if(action is "交付" or "付薪" or "还款" && (displayedActor!=selected || due==null))
        {
            world.LastLine="当前显示的约定不能办理这笔交易";
            return;
        }
        world.LastLine=world.Exchange(selected,action,due?.Id??0) ? $"{action}完成 · {world.Ledger.Last().Amount} 文" : "未成交，请检查地点、营业情况、库存和余额";
    }

    private Vector2 player = new(320,390), target = new(320,390);
    private int selected;
    private bool fixture;
    private long saved;
    private string? fault;
    private double time;

    private readonly System.Threading.CancellationTokenSource lifetime = new();
    private Func<Task>? create;
    private async Task Generate(Func<Task<World>> run)
    {
        retry.Visible=false;
        input.Editable=false;
        try
        {
            world=await run();
            player=target=new Vector2(world.PlayerX,world.PlayerY);
            create=null;
            GD.Print($"GENESIS_READY residents={world.People.Length}");
        }
        catch (Exception e) when (!lifetime.IsCancellationRequested)
        {
            status.Text="创世暂停 · "+(e is BudgetException or System.IO.InvalidDataException ? e.Message : e.GetType().Name);
            retry.Visible=true;
        }
        catch (Exception) when (lifetime.IsCancellationRequested) { }
    }

    public override void _Ready()
    {
        AddChild(scene); AddChild(sound);
        GetTree().AutoAcceptQuit=false;
        bool smoke = Array.Exists(OS.GetCmdlineUserArgs(), x=>x=="--smoke");
        var model = System.Environment.GetEnvironmentVariable("SL_MODEL");
        marketTest=OS.GetCmdlineUserArgs().Contains("--market-test");
        fixture = smoke || marketTest || string.IsNullOrWhiteSpace(model);
        var endpoint = new Uri(System.Environment.GetEnvironmentVariable("SL_ENDPOINT") ?? "http://127.0.0.1:11434/api/generate");
        var key = System.Environment.GetEnvironmentVariable("SL_API_KEY");
        if (!fixture && !endpoint.IsLoopback && endpoint.Scheme != "https")
            throw new InvalidOperationException("Remote models require HTTPS");
        if (!fixture && !string.IsNullOrWhiteSpace(key))
            http.DefaultRequestHeaders.Authorization = new("Bearer",key);
        capacity = int.TryParse(System.Environment.GetEnvironmentVariable("SL_CONCURRENCY"), out var concurrency)
            ? Math.Clamp(concurrency, 1, 16) : 4;
        int? seed = !fixture && int.TryParse(System.Environment.GetEnvironmentVariable("SL_WORLD_SEED"),out var number) ? number : null;
        DailyBudget? creationBudget=null;
        if (!fixture && (!endpoint.IsLoopback || System.Environment.GetEnvironmentVariable("SL_DAILY_LIMIT") != null))
        {
            static decimal ReadPrice(string name) => decimal.TryParse(System.Environment.GetEnvironmentVariable(name),
                System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture,
                out var price) ? price : -1;
            budget = new DailyBudget(ProjectSettings.GlobalizePath("user://usage.db"),
                ReadPrice("SL_DAILY_LIMIT"), ReadPrice("SL_INPUT_PRICE"), ReadPrice("SL_OUTPUT_PRICE"));
            if (seed!=null) creationBudget=new DailyBudget(ProjectSettings.GlobalizePath("user://usage.db"),
                ReadPrice("SL_DAILY_LIMIT"), ReadPrice("SL_INPUT_PRICE"), ReadPrice("SL_OUTPUT_PRICE"),
                genesis:seed, genesisLimit:ReadPrice("SL_GENESIS_LIMIT"));
        }
        var counter=new RequestCounter(int.TryParse(System.Environment.GetEnvironmentVariable("SL_MAX_REQUESTS"),out var cap)
            ? Math.Max(0,cap) : 20);
        if(!BeginEndurance(endpoint,seed)) return;
        brain = fixture ? new FixtureBrain() : new HttpBrain(http,endpoint,model!,endpoint.AbsolutePath.EndsWith("/api/generate"),budget,counter,System.Environment.GetEnvironmentVariable("SL_JSON_SCHEMA")=="1");
        store = new Store(smoke || marketTest || Array.Exists(OS.GetCmdlineUserArgs(), x=>x=="--memory") ? ":memory:" : ProjectSettings.GlobalizePath(seed!=null ? $"user://history-{seed}.db" : fixture ? "user://demo.db" : "user://town.db"));

        Add(successors,300,280,300,48,18);
        Add(resumeLife,625,280,180,48,18);
        successors.Visible=resumeLife.Visible=false;
        resumeLife.Pressed+=ChooseLife;
        Add(status,26,4,770,32,20);
        Add(metrics,26,33,770,28,15);
        metrics.ClipText=true;
        metrics.AddThemeColorOverride("font_color",new Color("bfcebe"));
        Add(hint,36,536,730,32,16);
        Add(journal,36,503,1060,28,15);
        for(int index=0;index<Streets.Names.Length;index++)
        {
            int place=index;
            var button=new Button {Text=Streets.Names[index]};
            districts[index]=button;
            Add(button,22+index*80,69,77,36,16);
            button.Pressed+=()=>{if(world!=null && !world.Deceased && !world.Asleep && world.Failure==null) {world.Destination=place;page=0;}};
        }
        int offset=0;
        foreach(string action in new[]{"买饭","卸货","付薪","交付","还款","换页"})
        {
            var button=new Button {Text=action};
            Add(button,668+offset++*72,69,68,36,16);
            button.Pressed+=()=>{if(world==null || world.Deceased || world.Asleep || world.Failure!=null) return;
                if(action=="换页") {page++; LayoutTown();} else Trade(action);};
        }
        foreach(var (label,x) in new[]{("吃饭",890),("入睡",990)})
        {
            var control=new Button {Text=label};
            Add(control,x,570,92,42,17);
            control.Pressed+=()=>{
                if(world==null || world.Deceased || world.Asleep || world.Failure!=null) return;
                if(label=="入睡") { if(world.Rest()) input.ReleaseFocus(); else world.LastLine="到东巷或西巷安歇"; }
                else world.LastLine=world.Eat()?"吃过一顿饭。":"没有饭食或尚不饿";
            };
        }
        Add(speech,36,574,840,36,21);
        speech.ClipText = true;
        Add(input,36,626,1048,46,19);
        input.PlaceholderText="靠近居民后输入想说的话，回车发送";
        input.TextSubmitted += text => {
            if (world==null || !world.Near(selected) || !positions.ContainsKey(selected) || player.DistanceTo(positions[selected])>105) return;
            world.Speak(selected,text);
            input.Clear();
            input.ReleaseFocus();
        };
        Add(retry,810,530,270,42,18);
        retry.Text="重试并恢复";
        retry.Pressed += () => { if(create!=null) _=create(); else if(world.Active==0) world.Pump(brain,capacity,true); };
        SetupOptions();
        SetupJournal();
        var loaded=store.Load();
        if (seed is int keySeed && loaded==null)
        {
            int age=int.TryParse(System.Environment.GetEnvironmentVariable("SL_START_AGE"),out var start) ? start : 18;
            var generator=new HttpBrain(http,endpoint,model!,endpoint.AbsolutePath.EndsWith("/api/generate"),creationBudget,counter,
                System.Environment.GetEnvironmentVariable("SL_JSON_SCHEMA")=="1");
            create=()=>{
                var watch=System.Diagnostics.Stopwatch.StartNew();
                int first=-1;
                return Generate(()=>store.CreateTown(keySeed,age,generator,day=>{
                    int step=day<=32400 ? day/360 : 90+(day-32400)/90;
                    if(first<0) first=step;
                    string remaining=step==first ? "估算中" : $"约 {Math.Ceiling(watch.Elapsed.TotalMinutes*(130-step)/(step-first))} 分钟";
                    status.Text=$"创世 · {day}/36000 日 · 本次已用 {watch.Elapsed.TotalMinutes:F1} 分钟 · 剩余{remaining}";
                },lifetime.Token));
            };
            _=create();
            return;
        }
        world=loaded ?? World.Create(500);
        if(loaded==null && !smoke && !marketTest && endurance==0) {world.Seconds=1050; world.Advance(20);}
        if(marketTest)
        {
            world.Location=world.Destination=2;
            world.Seconds=1810;
            foreach(var r in world.People.Take(100)) { r.Place=2;r.Doing="赶集"; }
        }
        LayoutTown();
        player=target=new Vector2(world.PlayerX,world.PlayerY);
        if(smoke)
        {
            var rig=new CitizenRig();
            AddChild(rig);
            rig.Bind();
            rig.Animate(0,0,0,false,"");
            var foot=rig.Pose[CitizenRig.Left+2].Origin;
            var hand=rig.Pose[CitizenRig.Right+5].Origin;
            rig.Animate(Mathf.Pi/2,1,0,true,"");
            if(rig.GetBoneCount()!=15 || foot.DistanceTo(rig.Pose[CitizenRig.Left+2].Origin)<.1f)
                throw new InvalidOperationException("walk pose");
            rig.Animate(0,0,0,false,"搬运");
            if(hand.DistanceTo(rig.Pose[CitizenRig.Right+5].Origin)<.1f || Array.Exists(rig.Pose,p=>!p.IsFinite()))
                throw new InvalidOperationException("carry pose");
            rig.Animate(0,0,0,false,"施工");
            var high=rig.Pose[CitizenRig.Right+5].Origin;
            rig.Animate(0,Mathf.Pi/4.55f,0,false,"施工");
            if(high.Y-rig.Pose[CitizenRig.Right+5].Origin.Y<.2f) throw new InvalidOperationException("hammer");
            rig.Animate(0,0,0,false,"歇息");
            if(rig.Pose[CitizenRig.Hip].Origin.Y>.35f) throw new InvalidOperationException("rest");
            rig.QueueFree();
            GD.Print("RIG_READY bones=15");
            world.Speak(0,"渡口还开着吗？");
            world.ProcessNext(brain).GetAwaiter().GetResult();
            if (world.LastLine.Length==0) throw new InvalidOperationException();
            store.Save(world);
            GD.Print($"TOWN_READY residents={store.Load()!.People.Length}");
        }
    }

    private void Add(Control c,int x,int y,int width,int height,int font)
    {
        AddChild(c);
        if(c is Button || c is LineEdit)
        {
            c.AddThemeStyleboxOverride("normal",Surface(c is LineEdit?"122729":"264748",5,9));
            c.AddThemeStyleboxOverride("hover",Surface("40605c",5,9));
            c.AddThemeStyleboxOverride("pressed",Surface("9c4d34",5,9));
            c.AddThemeStyleboxOverride("focus",new StyleBoxEmpty());
            c.AddThemeColorOverride("font_hover_color",new Color("ffe4a3"));
        }
        c.Position=new(x,y);
        c.Size=new(width,height);
        c.AddThemeFontSizeOverride("font_size",font);
        c.AddThemeColorOverride("font_color",new Color("f4ebd6"));
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if(world==null) return;
        if(bulletin.Visible || options.Visible || world.Deceased || world.Asleep) return;
        if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click &&
            click.Position.Y is > 100 and < 500 && world.Failure==null)
        {
            input.ReleaseFocus();
            target=click.Position.Clamp(new Vector2(40,225),new Vector2(1080,470));
            var hit=positions.OrderBy(entry=>click.Position.DistanceTo(entry.Value-new Vector2(0,14))).FirstOrDefault();
            if(positions.Count>0 && click.Position.DistanceTo(hit.Value-new Vector2(0,14))<30)
            {
                selected=hit.Key;
                target=hit.Value+new Vector2(23,7);
            }
        }
    }

    public override void _Process(double delta)
    {
        if(world==null) return;
        if(closing) return;
        bool clocked=endurance==0 || AwaitDisplay();
        if(clocked) world.Pump(brain,capacity);
        if(endurance>0 && clocked && RecordEndurance()) return;
        long tick=world.Seconds/5;
        if(endurance==0 || clocked && world.Seconds<endurance) world.Advance(delta);
        if(world.Seconds/5!=tick || positions.Count==0) LayoutTown();
        refresh -= delta;
        if (refresh <= 0)
        {
            refresh = 1;
            try { costs = budget?.Summary() ?? "未启用计费"; }
            catch (Microsoft.Data.Sqlite.SqliteException) { costs = "费用账本不可读"; }
            var oldest = System.Linq.Enumerable.Max(System.Linq.Enumerable.Select(world.Queue, j => (long?)world.Age(j))) ?? 0;
            metrics.Text = $"并发 {world.Active}/{capacity}   峰值待办 {world.PeakPending}   最久 {oldest}秒   逾期 {System.Linq.Enumerable.Count(world.Queue,world.Overdue)}   {costs}";
        }
        if(!world.Deceased && world.Failure==null && !world.Asleep)
        {
            time+=delta;
            if(!bulletin.Visible && !options.Visible && !input.HasFocus())
            {
                var move=Input.GetVector("ui_left","ui_right","ui_up","ui_down");
                player=(move==Vector2.Zero ? player.MoveToward(target,(float)delta*170) :
                    player+move*(float)delta*170).Clamp(new Vector2(40,225),new Vector2(1080,470));
                if(world.Location is 0 or 7 && player.Y>430 && (player.X<225 || player.X>335))
                    player.Y=430;
                if(move!=Vector2.Zero) target=player;
            }
            world.PlayerX=player.X;
            world.PlayerY=player.Y;
            if(!positions.ContainsKey(selected) || player.DistanceTo(positions[selected])>105 && player==target)
                selected=positions.OrderBy(e=>player.DistanceTo(e.Value)).Select(e=>e.Key).FirstOrDefault(-1);
        }
        if(revision!=world.Revision || saved!=world.Seconds/30 || fault!=world.Failure)
        {
            store.Save(world);
            revision=world.Revision;
            saved=world.Seconds/30;
            fault=world.Failure;
        }
        var person=selected<0 ? null : world.People[selected];
        var current=world.Diary.Where(p=>p.Life==world.Generation);
        var appointment=current.FirstOrDefault(p=>p.Actor==selected &&
            (p.Status is "已做工" or "待还款" || p.Seen && p.Status=="已到场" && p.Terms.Kind is "借出" or "合伙"))
            ?? current.LastOrDefault(p=>p.Actor==selected) ?? current.LastOrDefault();
        displayedId=appointment?.Id??0;
        displayedActor=appointment?.Actor??-1;
        var route=world.Location==world.Destination?Streets.Names[world.Location]:$"{Streets.Names[world.Location]} → {Streets.Names[world.Destination]}";
        journal.Text=$"{route}  ·  第{page+1}页   粮价 {world.Price} 文   饥饿 {world.PlayerHunger}    "+
            (appointment==null ? "点击居民，再走近交谈" :
            $"{world.People[appointment.Actor].Name} 第{appointment.Start/World.Day+1}日{appointment.Terms.Hour}时 {appointment.Terms.Place} {appointment.Terms.Kind} {appointment.Terms.Wage-appointment.Repaid}文 · {(appointment.Seen ? appointment.Status : "已约定")}");
        status.Text=$"清溪渡口    ·    {world.Clock}      {world.AgeDays/360} 岁     {world.Purse} 文     米饭 {world.Food} 份";
        for(int i=0;i<districts.Length;i++)
            districts[i].AddThemeColorOverride("font_color",new Color(i==world.Location?"ffce82":"f4ebd6"));
        retry.Disabled=world.Active>0;
        retry.Visible=world.Failure!=null;
        input.Editable=person!=null && world.Near(selected) && player.DistanceTo(positions[selected])<=105;
        hint.Text=world.Failure ?? (person!=null ? $"{person.Name} · {person.Trade} · {person.Doing}   {(input.Editable ? "可交谈" : "靠近清醒的居民交谈")}" : "点击地面或按方向键移动，靠近居民交谈");
        speech.Text=world.Asleep ? $"入梦 · 距醒来 {world.Wake-world.Seconds} 秒" : world.LastLine;
        if(world.Asleep) { journal.Text=""; hint.Text=world.Failure??"梦中"; }
        if(world.Deceased || world.Asleep) bulletin.Hide();
        if(world.Deceased)
        {
            if(!successors.Visible)
            {
                successors.Clear();
                successors.AddItem("转世 · 另一个家庭");
                foreach(var i in world.Heirs()) successors.AddItem("传承 · "+world.People[i].Name,i);
                successors.Visible=resumeLife.Visible=true;
            }
            resumeLife.Disabled=world.Active>0 || world.Failure!=null;
            hint.Text=world.Failure??"此生已尽。选择子女传承或在另一户人家出生。";
            speech.Text=journal.Text="";
        }
        scene.Render(world,positions,player,(float)time);
        if(marketTest)
        {
            ulong now=Time.GetTicksUsec();
            if(Engine.GetProcessFrames()>=120 && previousFrame>0)
            {
                if(positions.Count!=100 || world.Location!=2) throw new InvalidOperationException("market load changed");
                sampleFrames.Add((now-previousFrame)/1000.0);
                if(sampleFrames.Count==1200)
                {
                    sampleFrames.Sort();
                    GD.Print(FormattableString.Invariant($"MARKET_SAMPLE display={GetWindow().Size} people={world.People.Length} visible={positions.Count} frames=1200 p95={sampleFrames[1139]:F2} p99={sampleFrames[1187]:F2} max={sampleFrames[^1]:F2}"));
                    GetTree().Quit(sampleFrames[1139]<=33.3?0:1);
                }
            }
            previousFrame=now;
        }
        if(AudioServer.GetDriverName()!="Dummy") sound.Update(world,player,time,volume);
        RefreshOptions(delta);
        QueueRedraw();
        if(OS.HasFeature("editor") && Engine.GetProcessFrames()==20 && OS.GetCmdlineUserArgs().Contains("--options")) options.PopupCentered();
        if(OS.HasFeature("editor") && p95>0 && Engine.GetProcessFrames()==600 && OS.GetCmdlineUserArgs().Contains("--capture"))
            GD.Print($"SCENE_SAMPLE size={GetWindow().Size} visible={positions.Count} p95={p95:F2} fps={Engine.GetFramesPerSecond()}");
        if(OS.HasFeature("editor") && Engine.GetProcessFrames()==35 && OS.GetCmdlineUserArgs().Contains("--capture"))
            GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://../.tools/scene.png"));
    }

    private void Box(float x,float y,float w,float h,string color) => DrawRect(new Rect2(x,y,w,h),new Color(color));
    public override void _Draw()
    {
        Box(0,0,1120,110,"193438");
        Box(0,500,1120,200,"193438");
        Box(0,500,1120,2,"c9985d");
        Box(22,534,1076,1,"395656");
        if(world!=null) Box(29+world.Location*80,105,63,3,"e1ac69");
        if(world==null || world.Asleep || world.Deceased) Box(0,110,1120,390,"193438");
        if(world==null) return;
        if(world.Deceased) return;
        if(world.Asleep)
        {
            DrawMultilineString(ThemeDB.FallbackFont,new Vector2(72,170),string.Join("\n",world.Dreams),HorizontalAlignment.Left,960,18,16,new Color("f4ebd6"));
            return;
        }
        var font=ThemeDB.FallbackFont;
        foreach(var (i,point) in positions)
        {
            if(i==selected) DrawArc(point,16,0,Mathf.Tau,28,new Color("ffdc86"),2);
            if(names || i==selected)
            {
                DrawStringOutline(font,point+new Vector2(-36,12),world.People[i].Name,HorizontalAlignment.Center,72,12,4,new Color("302621"));
                DrawString(font,point+new Vector2(-36,12),world.People[i].Name,HorizontalAlignment.Center,72,12,new Color("fff6df"));
            }
        }
        var tip=player-new Vector2(0,56);
        DrawColoredPolygon([tip,tip+new Vector2(-7,-10),tip+new Vector2(7,-10)],new Color("ffed9d"));
        DrawArc(player,16,0,Mathf.Tau,28,new Color("fffae4"),2);
    }

    public override async void _Notification(int what)
    {
        if(endurance>0 && (what==NotificationApplicationFocusIn || what==NotificationApplicationFocusOut))
        {
            long second=world==null ? -1 : world.Seconds;
            GD.Print(FormattableString.Invariant($"SOAK_FOCUS in={what==NotificationApplicationFocusIn} second={second} active={soakClock.Elapsed.TotalSeconds:F2}"));
            return;
        }
        if(what!=NotificationWMCloseRequest || !IsInsideTree() || closing) return;
        if(endurance>0) GD.Print($"SOAK_CLOSE second={world.Seconds}");
        // A soak closed before its marker is a failed run; ordinary play quits cleanly.
        await StopAndQuit(endurance==0);
    }
    private bool closing;
    // Audio stops first and gets a moment to release playbacks before the process ends.
    private async Task StopAndQuit(bool ok)
    {
        closing=true;
        sound.Silence();
        await ToSignal(GetTree().CreateTimer(.18), SceneTreeTimer.SignalName.Timeout);
        if(IsInsideTree()) GetTree().Quit(ok?0:1);
    }

    public override void _ExitTree()
    {
        lifetime.Cancel();
        http.Dispose();
        if(world!=null) store.Save(world);
        store?.Dispose();
    }
}
