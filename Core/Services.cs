namespace SecondLife;

public sealed record Relief(long Day,int Employer,int Worker,int Place,int Wage)
{
    public int Served { get; set; }
    public string State { get; set; }="已排班";
}

public sealed partial class World
{
    public List<Relief> Shifts { get; init; }=[];
    public long Wake { get; set; }
    public List<string> Dreams { get; init; }=[];
    public int PlayerHunger { get; set; }
    public string Feeling { get; set; }="";
    public bool Asleep=>Seconds<Wake;
    public bool Rest()
    {
        if(Deceased || Failure!=null || Asleep || Location!=Destination || Location is not (4 or 5)) return false;
        Wake=Seconds+1200;
        Dreams.Clear();
        Revision++;
        return true;
    }

    public bool Eat()
    {
        if(Deceased || Failure!=null || Asleep || Food<=0 || PlayerHunger<=0) return false;
        Food--; PlayerHunger=Math.Max(0,PlayerHunger-8); Revision++; return true;
    }

    private void SleepTick()
    {
        if(Seconds%150==0) PlayerHunger++;
        if(Seconds==Wake)
        {
            Feeling=Dreams.Count>0 ? "梦醒，若有所思" : "睡醒";
            Dreams.Clear();
            Queue.RemoveAll(j=>j.Kind=="梦境" && !running.ContainsKey(j));
            Revision++;
        }
        if(Asleep && (Wake-Seconds)%150==0)
            Queue.Add(new(++Serial,-1,"梦境",string.Join("。",Dreams),Seconds,Wake));
    }

    private Resident Dreamer()=>new() {
        Name=Generation==0 ? Origins?.Player?.Name??"旅人" : "旅人",Trade="平民",Temper=Feeling,Memory=Generation==0 ? Origins?.Biography??"" : Biography, Knowledge=Memories,
        Conversations=People.SelectMany(r=>r.Conversations).Where(c=>c.Life==Generation).OrderBy(c=>c.Second).TakeLast(6).ToList()
    };

    private Dictionary<int,Relief> Staff(Dictionary<int,Promise> reserved,int hour)
    {
        var active=new Dictionary<int,Relief>();
        long day=Seconds/Day;
        if(hour is <7 or >=12)
        {
            if(Seconds%Day==1800)
                foreach(var s in Shifts.Where(s=>s.Day==day && s.State=="已排班")) s.State="未到岗";
            return active;
        }
        foreach(var s in Shifts.Where(s=>s.Day==day))
            if(!reserved.ContainsKey(s.Worker) && People[s.Worker].Alive && People[s.Employer].Alive)
                active.TryAdd(s.Worker,s);
        if(Seconds%150!=0) return active;
        // Only residents who offered relief during planning can take a shift.
        var available=new Queue<int>(Enumerable.Range(0,People.Length).Where(i=>
            Local(i) && People[i].Place<CountyPlace && People[i].Plan=="代班" && People[i].AgeDays>=16*YearDays &&
            !reserved.ContainsKey(i) && !Shifts.Any(s=>s.Day==day && s.Worker==i)));
        for(int i=0;i<People.Length && available.Count>0;i++)
        {
            var boss=People[i];
            if(!Local(i) || boss.Place>=CountyPlace || boss.Plan!="休息" || boss.Cash<20 ||
                boss.Trade is not ("茶商" or "掌柜" or "船家") ||
                Shifts.Any(s=>s.Day==day && s.Employer==i)) continue;
            int worker=available.Dequeue();
            var shift=new Relief(day,i,worker,Streets.Work(boss.Trade),20);
            active.Add(worker,shift);
            Shifts.Add(shift);
            Revision++;
        }
        return active;
    }

    private void Serve(Relief shift)
    {
        if(shift.State!="已排班") return;
        shift.Served+=5;
        var boss=People[shift.Employer];
        if(shift.Served<150 || boss.Cash<shift.Wage) return;
        boss.Cash-=shift.Wage;
        People[shift.Worker].Cash+=shift.Wage;
        Ledger.Add(new(Ledger.Count+1,Seconds,shift.Employer,shift.Worker,shift.Wage,"代班"));
        shift.State="已付钱";
        Revision++;
    }
}
