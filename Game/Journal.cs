using Godot;
using System.Collections.Generic;
using System.Linq;
using SecondLife;

public partial class Town
{
    private readonly Button[] districts=new Button[8];
    private readonly Window bulletin=new(){Title="清溪渡口 · 见闻与账簿",Size=new(710,490),Exclusive=true,Visible=false};
    private readonly RichTextLabel entries=new(){Position=new(24,70),Size=new(662,390),SelectionEnabled=true};
    private int section;
    private static StyleBoxFlat Surface(string color,int radius,int margin=6)
    {
        var style=new StyleBoxFlat{BgColor=new Color(color),ContentMarginLeft=margin,ContentMarginRight=margin};
        style.SetCornerRadiusAll(radius);
        return style;
    }
    private void SetupJournal()
    {
        var open=new Button{Text="见闻与账簿"};
        Add(open,815,12,138,41,16);
        AddChild(bulletin);
        bulletin.AddChild(entries);
        entries.AddThemeFontSizeOverride("normal_font_size",17);
        bulletin.CloseRequested+=bulletin.Hide;
        open.Pressed+=()=>{
            if(world==null || world.Asleep || world.Deceased) return;
            input.ReleaseFocus();
            RefreshJournal();
            bulletin.PopupCentered();
        };
        string[] captions=["镇上告示","我的约定","钱物往来","今生对话"];
        for(int i=0;i<captions.Length;i++)
        {
            int index=i;
            var button=new Button{Text=captions[i],Position=new(24+i*165,15),Size=new(157,38)};
            bulletin.AddChild(button);
            button.Pressed+=()=>{section=index;RefreshJournal();};
        }
    }

    private void RefreshJournal()
    {
        var lines=new System.Collections.Generic.List<string>();
        static string At(long t)=>$"第{t/World.Day+1}日 {t%World.Day/150:00}时";
        if(section==0)
        {
            lines.Add($"今日粮价  {world.Price} 文一份     商路  {(world.AtWar?"交战":world.OpenRoute?"通行":"封关")}");
            var council=world.LocalCouncil;
            string term=council.LimitedTerm && council.Head>=0?$" · 任满于{At(council.TermEnd)}":"";
            string late=council.Claim>=0?world.People.FirstOrDefault(p=>p.Identity==council.Claim)?.Name??"先主":"";
            lines.Add($"主事  {(council.Head<0?(late==""?"空缺":late+"身故，待成年子女承任"):world.People[council.Head].Name)}{term}");
            lines.Add($"承任制度  {(council.Hereditary?"身故后成年子女可自愿承任，推举优先":"由议事推举")}");
            if(world.GranaryBooks.LastOrDefault() is {} book)
                lines.Add($"常平仓 · 第{book.Day+1}日  收 {book.Bought}  粜 {book.Sold}  损耗 {book.Lost}  余粮 {book.Stock}  库钱 {book.Fund} 文");
            if(!world.Warehouse.TryGetValue("茶",out int tea)) tea=0;
            long today=world.Seconds/World.Day;
            string wares=world.Sold.Count==0?"":$"  卖货 {string.Join(" ",world.Sold.Select(s=>$"{s.Key}{s.Value}"))}（每日{string.Join("、",World.Wares.Select(w=>$"{w.Key}{w.Value.Quota}件"))}）";
            if(world.Ledger.Any(l=>l.Item is "茶脚" or "喝茶" or "粜粮" or "工赈") || tea>0 || world.LocalCouncil.Fund>0 || wares!="")
                lines.Add($"渡口货栈  存茶 {tea} 担  本日茶 {world.Ledger.Count(l=>l.Item=="喝茶" && l.Second/World.Day==today)} 盏  粜粮 {world.Provision} 份{wares}  外埠货款 {world.Abroad} 文    公仓谷 {world.Warehouse.GetValueOrDefault("谷物")} 担  库钱 {council.Fund} 文  工赈 {world.Hired} 人");
            foreach(var m in world.Motions.Where(m=>m.Region=="清溪").TakeLast(16).Reverse())
                lines.Add($"{At(m.Time)}   {m.Subject}    {m.Votes}/{m.Eligible} 人");
            foreach(var b in world.Battles.TakeLast(8).Reverse())
                lines.Add($"{At(b.Time)}   {b.Outcome}    在乡民勇 {b.TownHost} 对邻县 {b.CountyHost}");
            foreach(var b in world.Buildings)
                lines.Add($"{Streets.Names[b.Site]} · {b.Kind}    {(b.Proprietor<0?"无主，可出资承接":b.Complete?(b.Wear>=100?"待修":"已建成"):$"施工 {b.Progress}/4")}");
        }
        if(section==1)
            foreach(var p in world.Diary.Where(p=>p.Life==world.Generation).Reverse())
                lines.Add($"{At(p.Start)}   {p.Terms.Place} · {world.People[p.Actor].Name} · {p.Terms.Kind}    {p.Terms.Wage-p.Repaid} 文    {(p.Seen?p.Status:p.Status=="已改约"?"已改约":"已约定")}");
        if(section==2)
            foreach(var r in world.Ledger.Where(r=>r.Life==world.Generation && (r.From==-1 || r.To==-1)).Reverse())
                lines.Add($"{At(r.Second)}   {r.Item} · {world.People[r.From==-1?r.To:r.From].Name}    {(r.From==-1?"支出":"收入")} {r.Amount} 文");
        if(section==3)
            foreach(var c in world.People.SelectMany(p=>p.Conversations.Where(c=>c.Life==world.Generation)
                .Select(c=>(p.Name,Chat:c))).OrderByDescending(c=>c.Chat.Second).Take(100))
                lines.Add($"{At(c.Chat.Second)}   我  {c.Chat.Heard}\n{c.Name}  {c.Chat.Said}");
        entries.Text=lines.Count>0?string.Join("\n\n",lines):"尚无记录";
        entries.ScrollToLine(0);
    }
}
