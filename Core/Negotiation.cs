namespace SecondLife;

public static class Negotiation
{
    // These checks can only veto an intent. They never create agreements or transfer money.
    private static bool Has(string text,params string[] cues)=>cues.Any(c=>text.Contains(c,StringComparison.Ordinal));
    private static bool Dated(string text)=>Has(text,"明日","明天","明早","明晚","明儿","明晨","明午","明個","明个","次日","翌日","明朝");
    private static bool Terms(string text)=>Has(text,"帮","工","见","约","去","来","到","钓","垂","借","合伙","入股","出资","搬","卸","碰头","一起","一道","会面","商量","赴","等你","文钱");
    public static bool Possible(Request job,Resident actor)
    {
        if(job.Kind!="对话") return false;
        var speech=job.Speech;
        if(Has(speech,"如果","假设","要是","取消","算了","不去","不来","不约","不用了","别来","不必","作罢")) return false;
        if(Dated(speech) && Terms(speech)) return true;
        if(Has(speech,"改到","改在","换到","推迟","提前") && job.Schedule?.Length>0) return true;
        if(!Has(speech,"好","行","定","成","答应","同意","可以","文","时","就","改到")) return false;
        var last=actor.Conversations.LastOrDefault(c=>c.Life==job.Speaker);
        if(last==null || job.Created-last.Second>300) return false;
        var context=last.Heard+last.Said+speech;
        return Dated(context) && Terms(context);
    }
}
