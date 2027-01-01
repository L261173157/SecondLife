namespace SecondLife;

public sealed record Shipment(long Id,int Carrier,string Origin,string Product,int Units,long Depart,long Due)
{
    public long? Delivered { get; set; }
    // Units still to be paid for at the post when they are bought.
    public int Pending { get; set; }
    // Set when the carrier died on the river and nothing landed.
    public long? Lost { get; set; }
    public HashSet<int> Informed { get; init; }=[];
}

public sealed partial class World
{
    public List<Shipment> Freight { get; init; }=[];
    public Dictionary<string,int> Warehouse { get; init; }=[];
    public int Exported { get; set; }
    public bool Away(int i)=>People[i].Place<0 || Freight.Any(s=>s.Carrier==i && s.Delivered==null && s.Lost==null);

    // A porter still holding a flour order finishes it before taking a freight run.
    public bool Dispatch(int carrier,int units)
    {
        if(Failure!=null || Deceased || !OpenRoute || Origins?.Region==null || Origins.County.LastOrDefault() is not {Trading:true} report ||
            units<=0 || units>report.Exports-Exported || (uint)carrier>=People.Length ||
            !Local(carrier) || Cargo(carrier)!=null || People[carrier].Place!=0 || People[carrier].AgeDays<16*YearDays || Away(carrier) ||
            Queue.Any(j=>j.Actor==carrier) || Diary.Any(p=>p.Actor==carrier && p.Start+150>=Seconds)) return false;
        if(!Customs(carrier,units)) return false;
        var resident=People[carrier];
        Freight.Add(new(Freight.Count+1,carrier,Origins.Region.County,Origins.Region.Product,units,Seconds,Seconds+300){Pending=units});
        Exported+=units;
        resident.Place=-1;
        resident.Doing="在途";
        Revision++;
        return true;
    }

    public bool Relay(long shipment,int from,int to)
    {
        var record=Freight.Find(x=>x.Id==shipment);
        if(Failure!=null || record?.Delivered==null || !record.Informed.Contains(from) ||
            (uint)to>=People.Length || !People[from].Alive || !People[to].Alive ||
            People[from].Place!=People[to].Place || People[from].Place<0 ||
            People[from].Doing=="熟睡" || People[to].Doing=="熟睡" || !record.Informed.Add(to)) return false;
        People[to].Knowledge.Add(new(checked((int)(1000+shipment)),36000+(int)(Seconds/Day),
            "转述",People[from].Identity,$"{record.Origin}的{record.Product}已到渡口"));
        Revision++;
        return true;
    }

    private void Deliver()
    {
        foreach(var f in Freight)
        {
            if(f.Delivered!=null || f.Lost!=null || f.Due>Seconds) continue;
            var carrier=People[f.Carrier];
            // A carrier who died on the river took his cargo down with him.
            if(!carrier.Alive) { f.Lost=Seconds; Revision++; continue; }
            f.Delivered=Seconds;
            carrier.Place=0;
            carrier.Doing="卸货";
            Warehouse[f.Product]=Warehouse.GetValueOrDefault(f.Product)+f.Units;
            int day=36000+(int)(Seconds/Day);
            string note=$"{f.Origin}的{f.Product}已到渡口";
            for(int i=0;i<People.Length;i++)
            {
                var actor=People[i];
                if(!Local(i) || actor.Place!=0 || actor.Doing=="熟睡") continue;
                f.Informed.Add(i);
                // A boat a day would otherwise fill the memory of everyone who stands at the dock.
                if(actor.Knowledge.Any(k=>k.Day==day && k.Text==note)) continue;
                actor.Knowledge.Add(new(checked((int)(1000+f.Id)),day,i==f.Carrier?"亲历":"目击",carrier.Identity,note));
            }
            Revision++;
        }
    }
}
