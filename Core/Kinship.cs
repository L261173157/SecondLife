namespace SecondLife;

public record Marriage(int Day,int Parent,string Migrant,string Spouse,int Born,string County);
public record Bequest(int Day,int Family,int From,string Recipient,int Amount);
public record CountyReport(int Day,int Population,string Government,string Route,bool Trading,int Exports);
public record PlayerOrigin(int Family,int Parent,int Born,string Name);

public sealed partial class Chronicle
{
    public List<Marriage> Marriages { get; init; }=[];
    public List<Bequest> Shares { get; init; }=[];
    public List<CountyReport> County { get; init; }=[];
    public PlayerOrigin? Player { get; set; }

    // Branches outside town retain a stable identity and a separate estate.
    private void Families(HistoryPeriod period)
    {
        var map=Region!;
        int day=period.EndDay;
        int newcomers=0;
        foreach(var child in People)
        {
            if(child.Parent<0 || child.Id%4!=0) continue;
            int born=child.Born+720;
            int wedding=born+20*360;
            if(wedding>day || wedding<=period.StartDay && period.StartDay>0) continue;
            var parent=People[child.Parent];
            var branch=child.Name+"仲";
            Marriages.Add(new(wedding,parent.Id,branch,$"{map.County}商户{child.Id}",born,map.County));
            parent.Knowledge.Add(new(0,wedding,"亲历",parent.Id,$"{branch}成婚，迁往{map.County}"));
            newcomers++;
        }
        var rng=new Random(period.Seed);
        int count=County.LastOrDefault()?.Population??3000;
        bool open=rng.Next(12)!=0;
        County.Add(new(day,count+newcomers+rng.Next(-5,8),"县衙",map.Route,open,open?rng.Next(10,100):0));
        if(day!=36000) return;
        int birth=checked(day-PlayerAge*360);
        var relative=People.LastOrDefault(p=>p.Family==PlayerFamily && p.Born<=birth-16*360 &&
            (p.Death==null || p.Death>birth));
        Player=new(PlayerFamily,relative?.Id??-1,birth,People[Homes[PlayerFamily].Owner].Name[0]+"小满");
    }

    private int Divide(Household home,int death)
    {
        var branch=Marriages.Find(m=>m.Parent==home.Owner && m.Day<=death);
        if(branch==null) return home.Coins;
        int share=home.Coins/3;
        Shares.Add(new(death,home.Id,home.Owner,branch.Migrant,share));
        return home.Coins-share;
    }
}
