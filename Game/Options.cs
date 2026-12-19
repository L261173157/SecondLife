using System;
using System.Linq;
using Godot;
using SecondLife;

public partial class Town
{
    private readonly Window options=new(){Title="清溪渡口 · 设置与诊断",Size=new(580,450),Visible=false,Exclusive=true};
    private readonly Label diagnostics=new(),notice=new();
    private readonly ConfigFile preferences=new();
    private bool confirming;
    private double sampleTime;
    private readonly System.Collections.Generic.List<double> frames=[];
    private double p95;

    private void SetupOptions()
    {
        bool transient=OS.GetCmdlineUserArgs().Any(a=>a is "--memory" or "--smoke");
        const string path="user://preferences.cfg";
        if(!transient && preferences.Load(path)==Error.Ok)
        {
            volume=Math.Clamp((float)preferences.GetValue("sound","volume",volume),0,1);
            names=(bool)preferences.GetValue("display","names",names);
            if(System.Environment.GetEnvironmentVariable("SL_CONCURRENCY")==null)
                capacity=Math.Clamp((int)preferences.GetValue("model","capacity",capacity),1,16);
        }
        var open=new Button{Text="设置与诊断"};
        Add(open,966,12,132,41,16);
        open.Pressed+=()=>{ input.ReleaseFocus(); options.PopupCentered(); };
        AddChild(options);
        options.CloseRequested+=options.Hide;
        var column=new VBoxContainer{Position=new(26,20),Size=new(526,415)};
        options.AddChild(column);
        column.AddThemeConstantOverride("separation",10);
        var title=new Label{Text="声音与显示"};
        title.AddThemeFontSizeOverride("font_size",21);
        column.AddChild(title);
        var slider=new HSlider{MinValue=0,MaxValue=100,Step=1,Value=volume*100};
        column.AddChild(slider);
        var labels=new CheckButton{Text="显示全部居民姓名",ButtonPressed=names};
        column.AddChild(labels);
        var row=new HBoxContainer();
        column.AddChild(row);
        row.AddChild(new Label{Text="同时运行的模型请求  "});
        var threads=new SpinBox{MinValue=1,MaxValue=16,Value=capacity};
        row.AddChild(threads);
        void Persist()
        {
            if(transient) return;
            preferences.SetValue("sound","volume",volume);
            preferences.SetValue("display","names",names);
            preferences.SetValue("model","capacity",capacity);
            if(preferences.Save(path)!=Error.Ok) notice.Text="偏好设置写入失败";
        }
        slider.ValueChanged+=value=>{volume=(float)value/100;Persist();};
        labels.Toggled+=value=>{names=value;Persist();};
        threads.ValueChanged+=value=>{capacity=(int)value;Persist();};
        column.AddChild(new HSeparator());
        column.AddChild(diagnostics);
        var buttons=new HBoxContainer();
        column.AddChild(buttons);
        var copy=new Button{Text="备份当前进度",Disabled=transient};
        var restore=new Button{Text="恢复最近备份",Disabled=transient};
        var close=new Button{Text="返回游戏"};
        foreach(var b in new[]{copy,restore,close}) buttons.AddChild(b);
        column.AddChild(notice);
        void Reset(){confirming=false;restore.Text="恢复最近备份";}
        options.VisibilityChanged+=()=>{Reset();notice.Text=transient?"内存模式不写入存档":"设置即时生效，世界继续运行。";};
        close.Pressed+=options.Hide;
        copy.Pressed+=()=>{
            if(world==null) return;
            Reset();
            try {store.Save(world);store.Snapshot();notice.Text="备份完成，存放在当前世界存档旁。";}
            catch(Exception e){notice.Text="备份失败 · "+e.GetType().Name;}
        };
        restore.Pressed+=()=>{
            if(world==null) return;
            try
            {
                if(store.Latest()==null){notice.Text="没有手动备份";return;}
                if(!confirming)
                {
                    confirming=true; restore.Text="确认回退";
                    notice.Text="将回退本世界。当前进度会另存，费用记录不回退。";
                    return;
                }
                if(world.Active!=0){notice.Text="请等本批请求结束";return;}
                store.Save(world);
                world=store.RestoreLatest();
                page=0; LayoutTown(); input.Clear();
                player=target=new Vector2(world.PlayerX,world.PlayerY);
                successors.Visible=resumeLife.Visible=false;
                notice.Text="已恢复最近一次手动备份。";
            }
            catch(Exception e){notice.Text="恢复失败 · "+e.GetType().Name;}
            finally {Reset();}
        };
    }

    private void RefreshOptions(double delta)
    {
        frames.Add(delta*1000);
        sampleTime+=delta;
        if(sampleTime>=2)
        {
            frames.Sort(); p95=frames[(int)System.Math.Ceiling(frames.Count*.95)-1];
            frames.Clear();sampleTime=0;
        }
        if(!options.Visible) return;
        diagnostics.Text=$"运行诊断    {Engine.GetFramesPerSecond()} FPS    帧耗时 P95 {p95:F1} ms\n"+
            $"存档版本 {world.SaveVersion}    排队 {world.Queue.Count-world.Active}    执行中 {world.Active}    逾期完成 {world.OverdueCompleted}\n"+
            $"模型模式  {(fixture?"固定回复":"HTTP")}    {costs}\n"+
            $"粮价 {world.Price} 文    议事记录 {world.Governments.Count}    图纸 {world.Designs.Count}\n"+
            $"在世人口 {world.People.Count(r=>r.Alive&&!r.Retired)}    婚姻记录 {world.Couples.Count}";
    }
}
