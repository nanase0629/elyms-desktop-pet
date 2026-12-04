using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

internal enum DateGesture { Star, Bell, Cake, Letter, Lantern, Mooncake, Zongzi, Sprig }
internal static class PetCalendar
{
    internal const int ActionBase=400;
    internal static bool IsGesture(int id){return id>=ActionBase && id<ActionBase+Gestures.Length;}
    internal static readonly string[] Kinds={"生日","纪念日","重要日期"};
    internal static readonly string[] Repeats={"仅这一天","每年 · 公历","每年 · 农历"};
    internal static readonly string[] Gestures={"托起许愿星","轻摇圣诞铃","捧起生日蛋糕","展开纪念卡","提起小灯笼","递一块月饼","捧起粽子","捧一枝新绿"};
    internal sealed class Occasion {
        internal string Id,Title,Kind;internal DateGesture Gesture;internal bool Christmas,Personal;
        internal string Label {get{return Kind=="节日"?Title:Title+" · "+Kind;}}
        public override string ToString(){return Label;}
    }
    private sealed class Feast {
        internal readonly string Id,Name;internal readonly int Month,Day;internal readonly DateGesture Motion;internal readonly bool Lunar;
        internal Feast(string id,string name,int m,int d,DateGesture motion,bool lunar=false){
            Id=id;Name=name;Month=m;Day=d;Motion=motion;Lunar=lunar;
        }
    }
    private static readonly Feast[] Feasts={
        new Feast("newyear","元旦",1,1,DateGesture.Star),new Feast("valentine","情人节",2,14,DateGesture.Letter),
        new Feast("labour","劳动节",5,1,DateGesture.Sprig),new Feast("children","儿童节",6,1,DateGesture.Star),
        new Feast("national","国庆节",10,1,DateGesture.Lantern),new Feast("eve","平安夜",12,24,DateGesture.Bell),
        new Feast("christmas","圣诞节",12,25,DateGesture.Bell),new Feast("spring","春节",1,1,DateGesture.Lantern,true),
        new Feast("yuanxiao","元宵节",1,15,DateGesture.Lantern,true),new Feast("duanwu","端午节",5,5,DateGesture.Zongzi,true),
        new Feast("qixi","七夕",7,7,DateGesture.Letter,true),new Feast("midautumn","中秋节",8,15,DateGesture.Mooncake,true),
        new Feast("chongyang","重阳节",9,9,DateGesture.Sprig,true)
    };
    private static readonly ChineseLunisolarCalendar Chinese=new ChineseLunisolarCalendar();
    internal static string Stamp(DateTime date){return date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    internal static bool Parse(string text,out DateTime date){return DateTime.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date);}
    // A negative lunar month is its leap counterpart; a leap birthday only repeats in that same leap month.
    internal static int LunarKey(DateTime date){
        date=date.Date;if(date<Chinese.MinSupportedDateTime || date>Chinese.MaxSupportedDateTime)return 0;
        int m=Chinese.GetMonth(date),leap=Chinese.GetLeapMonth(Chinese.GetYear(date)),d=Chinese.GetDayOfMonth(date);
        return m==leap?-((m-1)*100+d):(leap>0 && m>leap?m-1:m)*100+d;
    }
    internal static string LunarLabel(DateTime date){
        int k=LunarKey(date);if(k==0)return "";
        string[] months={"正","二","三","四","五","六","七","八","九","十","冬","腊"};
        return (k<0?"闰":"")+months[Math.Abs(k)/100-1]+"月"+(Math.Abs(k)%100)+"日";
    }
    // Apparent solar longitude at the end of this civil day in China; Qingming crosses 15 degrees.
    private static double AprilLongitude(DateTime day){
        double t=((day.Date-new DateTime(2000,1,1)).TotalDays+4.0/24+69.0/86400)/36525;
        double rad=Math.PI/180,mean=(357.52911+35999.05029*t-.0001537*t*t)*rad;
        double lon=280.46646+36000.76983*t+.0003032*t*t+(1.914602-.004817*t-.000014*t*t)*Math.Sin(mean)
            +(.019993-.000101*t)*Math.Sin(2*mean)+.000289*Math.Sin(3*mean)-.00569-.00478*Math.Sin((125.04-1934.136*t)*rad);
        return (lon%360+360)%360;
    }
    internal static Occasion Personal(CompanionMemory.CalendarDate e){
        return new Occasion{Id=e.Id,Title=e.Title,Kind=Kinds[e.Kind],Gesture=e.Kind==0?DateGesture.Cake:e.Kind==1?DateGesture.Letter:DateGesture.Star,Personal=true};
    }
    private static Occasion Festival(string key,string title,DateGesture motion){
        return new Occasion{Id="holiday/"+key,Title=title,Kind="节日",Gesture=motion,Christmas=key=="eve" || key=="christmas"};
    }
    internal static IEnumerable<Occasion> On(DateTime date,IEnumerable<CompanionMemory.CalendarDate> custom){
        date=date.Date;int lunar=LunarKey(date);
        foreach(var e in custom.OrderBy(x=>x.Kind).ThenBy(x=>x.Title)){
            DateTime start;if(!Parse(e.Start,out start) || date<start)continue;
            if(date==start || (e.Repeat==1 && date.Month==start.Month && date.Day==start.Day) ||
                (e.Repeat==2 && lunar!=0 && lunar==LunarKey(start)))yield return Personal(e);
        }
        foreach(var f in Feasts)
            if(f.Lunar?lunar==f.Month*100+f.Day:date.Month==f.Month && date.Day==f.Day)
                yield return Festival(f.Id,f.Name,f.Motion);
        if((date.Month==1 || date.Month==2) && LunarKey(date.AddDays(1))==101)yield return Festival("springeve","除夕",DateGesture.Lantern);
        if(date.Month==4 && date.Day>=3 && date.Day<=6 && AprilLongitude(date)>=15 && AprilLongitude(date.AddDays(-1))<15)
            yield return Festival("qingming","清明",DateGesture.Sprig);
    }
}

internal sealed partial class CompanionMemory
{
    public sealed class CalendarDate {
        public string Id,Title,Start;public int Kind,Repeat;
        public override string ToString(){return Title;}
    }
    public sealed class CalendarBook {
        public List<CalendarDate> Dates=new List<CalendarDate>();
        public Dictionary<string,string> Delivered=new Dictionary<string,string>();
        public List<string> Muted=new List<string>();
        internal CalendarBook Copy(){return new CalendarBook{Dates=new List<CalendarDate>(Dates),Delivered=new Dictionary<string,string>(Delivered),Muted=new List<string>(Muted)};}
    }
    internal CalendarBook DatesBook {get{return journal.Calendar??(journal.Calendar=new CalendarBook());}}
    internal event Action CalendarChanged;
    private bool ChangeCalendar(Action<CalendarBook> change){
        if(!CanEdit)return false;
        var old=DatesBook;bool prior=dirty;var next=old.Copy();change(next);journal.Calendar=next;dirty=true;
        if(!Save()){journal.Calendar=old;dirty=prior;return false;}
        if(CalendarChanged!=null)CalendarChanged();return true;
    }
    internal bool StoreDate(string id,string title,DateTime start,int kind,int repeat){
        string saved;return TrySaveDate(id,title,start,kind,repeat,out saved);
    }
    internal bool TrySaveDate(string id,string title,DateTime start,int kind,int repeat,out string saved){
        saved=null;
        title=(title??"").Trim();
        if(title.Length==0 || title.Length>60 || title.Any(Char.IsControl) || kind<0 || kind>2 || repeat<0 || repeat>2 ||
            (repeat==2 && PetCalendar.LunarKey(start)==0) || (id!=null && !DatesBook.Dates.Any(x=>x.Id==id)))return false;
        var e=new CalendarDate{Id=id??Guid.NewGuid().ToString("N"),Title=title,Start=PetCalendar.Stamp(start),Kind=kind,Repeat=repeat};
        if(!ChangeCalendar(b=>{b.Dates.RemoveAll(x=>x.Id==e.Id);b.Dates.Add(e);}))return false;
        saved=e.Id;return true;
    }
    internal bool RemoveDate(string id){
        return DatesBook.Dates.Any(x=>x.Id==id) && ChangeCalendar(b=>{b.Dates.RemoveAll(x=>x.Id==id);b.Delivered.Remove(id);b.Muted.Remove(id);});
    }
    internal bool MuteDate(string id,bool mute){
        return ChangeCalendar(b=>{b.Muted.Remove(id);if(mute)b.Muted.Add(id);});
    }
    internal PetCalendar.Occasion[] DatesOn(DateTime day){return PetCalendar.On(day,DatesBook.Dates).ToArray();}
    internal PetCalendar.Occasion[] DueDates(DateTime day){
        string stamp=PetCalendar.Stamp(day);
        return DatesOn(day).Where(x=>{string last;return !DatesBook.Muted.Contains(x.Id) &&
            (!DatesBook.Delivered.TryGetValue(x.Id,out last) || String.CompareOrdinal(last,stamp)<0);}).ToArray();
    }
    internal bool MarkDate(PetCalendar.Occasion e,DateTime day){
        return DueDates(day).Any(x=>x.Id==e.Id && x.Title==e.Title && x.Kind==e.Kind) &&
            ChangeCalendar(b=>b.Delivered[e.Id]=PetCalendar.Stamp(day));
    }
}
