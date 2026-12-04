using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

internal sealed partial class CompanionMemory
{
    public sealed class FonsDay
    {
        public long Earned;
        public Dictionary<string,long> Time = new Dictionary<string,long>();
    }
    public sealed class FonsCommission
    {
        public string Day, Kind, Line, Status;
        public long AcceptedUtc, ProgressMs;
    }
    public sealed class FonsBook
    {
        public bool Enabled = true;
        public long Balance, CarryMs;
        public int OwnedStyles, WornStyles;
        public bool AutoCall=true;
        public Dictionary<string,FonsDay> Days = new Dictionary<string,FonsDay>();
        public FonsCommission Commission;
    }
    internal const long FonsStepMs=300000, FonsGoalMs=900000;
    internal const int FonsBonus=30;
    internal event Action<long> FonsEarned;
    internal static readonly string[] FonsKinds={"学习","工作","创作","规划"};
    internal FonsBook Wallet {get{return journal.Wallet;}}
    internal bool FonsOn {get{return CanEdit && Wallet.Enabled;}}
    internal string FonsDayKey {get{return DayOf(utc());}}
    private static string DayOf(DateTime time){return time.ToLocalTime().ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    internal FonsDay FonsToday {
        get {FonsDay d;return Wallet.Days.TryGetValue(FonsDayKey,out d)?d:new FonsDay();}
    }
    internal FonsCommission CurrentCommission {
        get {var c=Wallet.Commission;return c!=null && (c.Day==FonsDayKey || c.Status=="进行中")?c:null;}
    }
    internal string InviteKind() {
        if(!FonsOn || CurrentCommission!=null)return null;
        return FonsToday.Time.Where(p=>p.Value>=45000 && FonsKinds.Contains(p.Key)).OrderByDescending(p=>p.Value).Select(p=>p.Key).FirstOrDefault();
    }
    private bool SaveWallet(Action<FonsBook> change)
    {
        if(!CanEdit)return false;
        // Wallet and commission rewards share the journal's atomic save and conflict check.
        var old=Wallet;
        var next=new FonsBook{Enabled=old.Enabled,Balance=old.Balance,CarryMs=old.CarryMs,
            OwnedStyles=old.OwnedStyles,WornStyles=old.WornStyles,AutoCall=old.AutoCall,
            Days=new Dictionary<string,FonsDay>(old.Days)};
        var c=old.Commission;
        if(c!=null)next.Commission=new FonsCommission{Day=c.Day,Kind=c.Kind,Line=c.Line,Status=c.Status,AcceptedUtc=c.AcceptedUtc,ProgressMs=c.ProgressMs};
        change(next);
        bool previousDirty=dirty;journal.Wallet=next;dirty=true;
        if(Save())return true;
        journal.Wallet=old;dirty=previousDirty;return false;
    }
    internal bool SetFonsOn(bool enabled){return SaveWallet(w=>w.Enabled=enabled);}
    internal bool OfferFons(string kind,string line)
    {
        if(InviteKind()!=kind || !FonsKinds.Contains(kind) || !CanSurface(line) || line.Length>110 || line.Any(Char.IsControl))return false;
        return SaveWallet(w=>w.Commission=new FonsCommission{Day=FonsDayKey,Kind=kind,Line=line,Status="可接取"});
    }
    internal string ChangeFonsCommission(bool accept)
    {
        var c=CurrentCommission;
        if(c==null || (accept?c.Status!="可接取":(c.Status!="进行中" && c.Status!="可接取")))return "没有可执行这个操作的养成委托。";
        if(!SaveWallet(w=>{w.Commission.Status=accept?"进行中":"已放下";if(accept)w.Commission.AcceptedUtc=utc().Ticks;}))return Error;
        return accept?"已接取。接下来累计"+c.Kind+" 15 分钟，另得 30 方斯。":"已放下这张委托，日常方斯照常累计。";
    }
    internal bool CreditFons(string kind,DateTime from,DateTime until)
    {
        if(!FonsOn || !FonsKinds.Contains(kind) || until<=from || (until-from)>TimeSpan.FromMinutes(8))return false;
        long previousBalance=Wallet.Balance;
        bool saved=SaveWallet(w=>{
            while(from<until){
                DateTime midnight=from.ToLocalTime().Date.AddDays(1).ToUniversalTime();
                DateTime end=midnight<until && midnight>from?midnight:until;
                long ms=(long)(end-from).TotalMilliseconds;
                string day=DayOf(from);
                FonsDay prior;
                if(!w.Days.TryGetValue(day,out prior))prior=new FonsDay();
                var d=new FonsDay{Earned=prior.Earned,Time=new Dictionary<string,long>(prior.Time)};
                long previous;d.Time.TryGetValue(kind,out previous);d.Time[kind]=previous+ms;
                w.CarryMs+=ms;long earned=(w.CarryMs/FonsStepMs)*10;w.CarryMs%=FonsStepMs;
                var c=w.Commission;
                if(c!=null && c.Status=="进行中" && c.Kind==kind){
                    long eligible=Math.Max(0,(end.Ticks-Math.Max(from.Ticks,c.AcceptedUtc))/TimeSpan.TicksPerMillisecond);
                    c.ProgressMs=Math.Min(FonsGoalMs,c.ProgressMs+eligible);
                    if(c.ProgressMs==FonsGoalMs){c.Status="已完成";c.Day=day;earned+=FonsBonus;}
                }
                d.Earned+=earned;w.Balance+=earned;w.Days[day]=d;from=end;
            }
        });
        var notify=FonsEarned;
        if(saved && Wallet.Balance>previousBalance && notify!=null)notify(Wallet.Balance-previousBalance);
        return saved;
    }
    internal static string FonsDuration(long ms)
    {
        long s=ms/1000;return (s/60)+" 分 "+(s%60)+" 秒";
    }
    internal string FonsReport()
    {
        var day=FonsToday;var c=CurrentCommission;
        return "余额 "+Wallet.Balance+" 方斯　｜　今日 +"+day.Earned+" 方斯\n今日有效时间 "+FonsDuration(day.Time.Values.Sum())+
            (day.Time.Count==0?"":"\n"+String.Join("　",FonsKinds.Where(day.Time.ContainsKey).Select(k=>k+" "+FonsDuration(day.Time[k]))))+
            "\n距下一笔 10 方斯还差 "+FonsDuration(FonsStepMs-Wallet.CarryMs)+
            (c==null?"\n今日暂无委托。":"\n曳尔沐的委托 · "+c.Status+"\n"+c.Line+"\n"+c.Kind+" "+FonsDuration(c.ProgressMs)+" / 15 分钟　奖励 30 方斯");
    }
}

// Two matching visual observations bound each credited interval. A process name alone cannot earn currency.
internal sealed class FonsMeter
{
    internal int Epoch {get;private set;}
    private long tick=-1,heartbeat=-1,classifiedAt=-1;
    private DateTime utc;
    private string kind;
    private byte[] fingerprint;
    internal void Break(){unchecked{Epoch++;}tick=heartbeat=classifiedAt=-1;kind=null;fingerprint=null;}
    internal void Pulse(long now,bool eligible)
    {
        if(!eligible || (heartbeat>=0 && (now<heartbeat || now-heartbeat>6000))){
            if(heartbeat>=0 || tick>=0)Break();
        }
        if(eligible)heartbeat=now;
    }
    internal bool Cached(byte[] hash,long now,out string activity)
    {
        activity=kind;
        return fingerprint!=null && classifiedAt>=0 && now>=classifiedAt && now-classifiedAt<360000 && fingerprint.SequenceEqual(hash);
    }
    internal bool Observe(CompanionMemory memory,int epoch,long now,DateTime at,string activity,byte[] hash,bool fresh,bool local)
    {
        if(epoch!=Epoch || !memory.FonsOn || (tick>=0 && now<=tick))return false;
        long elapsed=now-tick;
        bool matches=tick>=0 && elapsed<=(local?165000:480000) && kind==activity && CompanionMemory.FonsKinds.Contains(activity) &&
            Math.Abs((at-utc).TotalMilliseconds-elapsed)<3000 && at>utc;
        bool saved=!matches || memory.CreditFons(activity,utc,at);
        tick=now;utc=at;kind=activity;fingerprint=hash;if(fresh)classifiedAt=now;
        return saved;
    }
}
