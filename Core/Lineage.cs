namespace SecondLife;

public record PastLife(int Life,int Family,long End,int Estate,int Rations,int? Heir,string Biography,List<Observation> Knowledge);
public record Estate(long Second,int From,int To,int Coins,int Meals);

public sealed partial class World
{
    public int Generation { get; set; }
    public int Family { get; set; }=-1;
    public int AgeDays { get; set; }=18*YearDays;
    public bool Deceased { get; set; }
    public string Biography { get; set; }="";
    public List<Observation> Memories { get; set; }=[];
    public List<PastLife> Ancestors { get; init; }=[];
    public List<Estate> Estates { get; init; }=[];
    public int FamilyOf(int i)=>People[i].Household??(Origins==null ? i/4 : Origins.People[People[i].Identity].Family);
    public int PlayerHouse=>Family>=0 ? Family : Origins?.PlayerFamily??0;
    public bool Local(int i)=>People[i].Alive && !People[i].Retired && People[i].Place>=0;
    public IEnumerable<int> Heirs()=>Enumerable.Range(0,People.Length).Where(i=>Local(i) && People[i].ChildOf==Generation);

    public bool ContinueAs(int? heir)
    {
        if(!Deceased || Failure!=null || Active!=0) return false;
        if(heir.HasValue && !Heirs().Contains(heir.Value)) return false;
        var families=Enumerable.Range(0,People.Length).Where(Local).Select(FamilyOf).Distinct().Where(f=>f!=PlayerHouse).ToArray();
        if(heir==null && families.Length==0) return false;
        Ancestors.Add(new(Generation,PlayerHouse,Seconds,Purse,Food,heir,Generation==0?Origins?.Biography??Biography:Biography,Memories));
        if(heir==null)
        {
            int recipient=Enumerable.Range(0,People.Length).FirstOrDefault(i=>Local(i) && FamilyOf(i)==PlayerHouse,-1);
            if(recipient>=0)
            {
                People[recipient].Cash+=Purse;
                People[recipient].Meals+=Food;
                Estates.Add(new(Seconds,-1,recipient,Purse,Food));
            }
        }
        Generation++;
        if(heir is int i)
        {
            var child=People[i];
            child.Retired=true;
            foreach(var site in Buildings.Where(b=>b.Proprietor==i)) site.Proprietor=-1;
            Family=FamilyOf(i);
            AgeDays=child.AgeDays;
            PlayerHunger=child.Hunger;
            Biography=child.Name+" · "+child.Memory;
            Memories=[..child.Knowledge];
            Purse+=child.Cash; Food+=child.Meals;
            child.Cash=child.Meals=0;
            Location=child.Place;
            Queue.RemoveAll(j=>j.Actor==i);
            foreach(var p in People.Where(r=>r.ParentIdentity==child.Identity)) p.ChildOf=Generation;
        }
        else
        {
            Family=families[new Random(unchecked((int)Seconds+Generation)).Next(families.Length)];
            Location=4+Family%2;
            AgeDays=PlayerHunger=Purse=Food=0;
            Memories=[]; Biography="";
        }
        Destination=Location;
        Wake=0; Dreams.Clear(); Feeling=LastLine="";
        Queue.RemoveAll(j=>j.Kind is "对话" or "梦境" or "赴约判断");
        Deceased=false;
        Revision++;
        return true;
    }

    private void AgePlayer()
    {
        if(Seconds%Day==0) AgeDays++;
        if(PlayerHunger>=8 && AgeDays<16*YearDays)
        {
            var carer=Enumerable.Range(0,People.Length).FirstOrDefault(i=>Local(i) && FamilyOf(i)==PlayerHouse &&
                People[i].Meals>1 && People[i].Place==Location,-1);
            if(carer>=0) { People[carer].Meals--; PlayerHunger-=8; }
        }
        if(PlayerHunger<72 && AgeDays<100*YearDays) return;
        Deceased=true;
        Revision++;
    }

    // A death in the town or in the ranks. Every fallen soldier is buried at the public charge, whatever he had.
    private void Inherit(int index,bool fallen=false)
    {
        var dead=People[index];
        dead.Alive=false;
        // The public burial ground: one who dies too poor to be buried is coffined at his council's expense,
        // three coins to whichever carpenter is in town, or to one beyond the river if there is none.
        var council=dead.Place<CountyPlace ? LocalCouncil : CountyCouncil;
        if((fallen || dead.Cash<Alms) && council.Fund>=Burial)
        {
            int carpenter=Enumerable.Range(0,People.Length).FirstOrDefault(j=>j!=index && People[j].Alive && !People[j].Retired &&
                People[j].Place>=0 && People[j].Trade=="木匠" && RegionOf(council,People[j]),-1);
            council.Fund-=Burial;
            if(carpenter>=0) People[carpenter].Cash+=Burial; else Abroad+=Burial;
            Ledger.Add(new(Ledger.Count+1,Seconds,ReferenceEquals(council,LocalCouncil)?-3:-6,carpenter>=0?carpenter:-4,Burial,"漏泽园"));
        }
        DeliverFlour();
        var heirs=Enumerable.Range(0,People.Length).Where(j=>People[j].Alive && !People[j].Retired &&
            (People[j].ParentIdentity==dead.Identity || People[j].OtherParent==dead.Identity)).ToArray();
        // The first heir takes every house; without an heir they stand vacant until someone pays to take one over.
        foreach(var site in Buildings.Where(b=>b.Proprietor==index)) site.Proprietor=heirs.FirstOrDefault(-1);
        for(int n=0;n<heirs.Length;n++)
        {
            var recipient=People[heirs[n]];
            int coins=dead.Cash/(heirs.Length-n), meals=dead.Meals/(heirs.Length-n);
            dead.Cash-=coins; dead.Meals-=meals;
            recipient.Cash+=coins; recipient.Meals+=meals;
            Estates.Add(new(Seconds,index,heirs[n],coins,meals));
            recipient.Knowledge.Add(new(0,36000+(int)(Seconds/Day),"亲历",dead.Identity,$"继承{coins}文与{meals}份口粮"));
        }
        Revision++;
    }
}
