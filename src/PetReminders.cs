using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal sealed class PetReminders
{
    internal sealed class Entry
    {
        public string Id,Subject,DailyTime;
        public int EveryMinutes;
        public long DueUtc;
        public bool Paused;
        public string[] Recent=new string[0],Used=new string[0];

        internal Entry Copy(){return (Entry)MemberwiseClone();}
        internal string Schedule {
            get {return DailyTime!=null?"每天 "+DailyTime:EveryMinutes==0?"一次 · "+LocalDue:"每 "+EveryMinutes+" 分钟";}
        }
        internal string LocalDue {get{return new DateTime(DueUtc,DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm");}}
        internal bool Covers(string line){
            if(Subject=="休息一下眼睛")return Regex.IsMatch(line,"眼睛|双眼|歇歇眼|闭.{0,2}眼|望远|远眺|(?:看|瞧|望|瞅|目光|视线).{0,6}(?:远|窗外)|(?:远处|远方).{0,18}(?:看|瞧|望)");
            if(Subject=="站起来走一走")return Regex.IsMatch(line,"走动|走一走|走走|走.{0,3}步|散.{0,2}步|踱.{0,3}步|起来走|起身走|绕.{0,6}一圈");
            return line.Contains(Subject);
        }
    }
    private readonly string path;
    private readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue};
    private List<Entry> rows=new List<Entry>();
    internal event Action Changed;
    internal string Error {get;private set;}
    internal IEnumerable<Entry> Items {get{return rows.OrderBy(e=>e.Paused).ThenBy(e=>e.DueUtc);}}
    internal PetReminders(string folder,DateTime now)
    {
        path=Path.Combine(folder,"reminders-v1.bin");
        try{
            if(!File.Exists(path)){
                Save(new List<Entry>{Make("休息一下眼睛",20,now.AddMinutes(20)),Make("站起来走一走",60,now.AddHours(1))});
                return;
            }
            byte[] data=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
            try{
                var saved=json.Deserialize<List<Entry>>(Encoding.UTF8.GetString(data));
                if(saved==null || saved.Any(e=>e==null || String.IsNullOrWhiteSpace(e.Id) || String.IsNullOrWhiteSpace(e.Subject) ||
                    e.EveryMinutes<0 || e.DueUtc<=0 || e.DueUtc>DateTime.MaxValue.Ticks || e.Recent==null || e.Used==null) ||
                    saved.GroupBy(e=>e.Id).Any(g=>g.Count()!=1))throw new InvalidDataException();
                rows=saved;
            }finally{Array.Clear(data,0,data.Length);}
        }catch(Exception){Error="定时提醒文件未能读取或保存。";}
    }
    private static Entry Make(string subject,int interval,DateTime when){
        return new Entry{Id=Guid.NewGuid().ToString("N"),Subject=subject,EveryMinutes=interval,DueUtc=when.ToUniversalTime().Ticks};
    }
    private void Save(List<Entry> changed){
        if(Error!=null)throw new InvalidOperationException(Error);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        byte[] plain=Encoding.UTF8.GetBytes(json.Serialize(changed));
        string stage=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            byte[] cipher=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
            using(var fs=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)){fs.Write(cipher,0,cipher.Length);fs.Flush(true);}
            if(File.Exists(path))File.Replace(stage,path,null);else File.Move(stage,path);
            rows=changed;
            if(Changed!=null)Changed();
        }finally{Array.Clear(plain,0,plain.Length);if(File.Exists(stage))File.Delete(stage);}
    }
    private static DateTime NextDaily(string clock,DateTime now){
        DateTime time;
        if(!DateTime.TryParseExact(clock,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out time))
            throw new ArgumentException("每日提醒的时间应为 HH:mm。");
        DateTime local=now.ToLocalTime().Date+time.TimeOfDay;
        if(local<=now.ToLocalTime())local=local.AddDays(1);
        while(TimeZoneInfo.Local.IsInvalidTime(DateTime.SpecifyKind(local,DateTimeKind.Unspecified)))local=local.AddMinutes(1);
        return local.ToUniversalTime();
    }
    internal Entry AddDaily(string subject,string clock,DateTime now){return AddCore(subject,1440,NextDaily(clock,now),now,clock);}
    internal Entry Add(string subject,int interval,DateTime when,DateTime now){return AddCore(subject,interval,when,now,null);}
    private Entry AddCore(string subject,int interval,DateTime when,DateTime now,string clock){
        subject=(subject??"").Trim();
        if(Regex.IsMatch(subject,@"^(?:提醒我)?(?:休息(?:一下)?(?:眼睛|双眼)|(?:让)?眼睛休息(?:一下)?|放松(?:一下)?双眼)$"))subject="休息一下眼睛";
        if(Regex.IsMatch(subject,@"^(?:提醒我)?(?:站起来|起身)(?:走(?:一走|走|几步|两步)|活动一下)$"))subject="站起来走一走";
        if(subject.Length==0 || subject.Length>60 || subject.Any(Char.IsControl))throw new ArgumentException("提醒事项请写 1 至 60 个字。");
        if(interval<0 || interval>525600 || when<=now)throw new ArgumentException("请指定未来的提醒时间，重复间隔为 1 至 525600 分钟。");
        var existing=rows.FirstOrDefault(e=>e.Subject==subject && e.EveryMinutes==interval && e.DailyTime==clock && (interval!=0 || e.DueUtc/TimeSpan.TicksPerMinute==when.ToUniversalTime().Ticks/TimeSpan.TicksPerMinute));
        if(existing!=null){
            if(existing.Paused)SetPaused(existing,false,now);
            return rows.Single(e=>e.Id==existing.Id);
        }
        var item=Make(subject,interval,when);item.DailyTime=clock;
        Save(rows.Concat(new[]{item}).ToList());return item;
    }
    internal void SetPaused(Entry item,bool pause,DateTime now){
        if(!rows.Contains(item))return;
        var next=item.Copy();next.Paused=pause;
        if(!pause && next.EveryMinutes>0)next.DueUtc=next.DailyTime==null?now.AddMinutes(next.EveryMinutes).Ticks:NextDaily(next.DailyTime,now).Ticks;
        Save(rows.Select(e=>e==item?next:e).ToList());
    }
    internal void Remove(Entry item){if(rows.Contains(item))Save(rows.Where(e=>e!=item).ToList());}
    internal Entry[] Due(DateTime now){
        return Items.Where(e=>!e.Paused && e.DueUtc<=now.Ticks).Take(2).ToArray();
    }
    internal bool Current(Entry[] batch){return batch.All(e=>rows.Contains(e) && !e.Paused);}
    private static string Fingerprint(string line){
        string folded=Regex.Replace(line,@"[\s\p{P}\p{S}]","").ToLowerInvariant();
        using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(folded)),0,12);
    }
    internal static bool Suitable(Entry[] batch,string line){
        return !String.IsNullOrWhiteSpace(line) && line.Length<=Math.Max(72,batch.Sum(e=>e.Subject.Length)+35) && !line.Any(Char.IsControl) &&
            !Regex.IsMatch(line,"快瞎|眼瞎|烧起来|熏出毛病|我这就去|我替你去|我刚.{0,8}游戏|揉.{0,4}眼睛|副队长[，,：:]") && !line.StartsWith("{") && !line.StartsWith("```") && !CompanionMemory.ContainsSensitiveData(line) &&
            batch.All(e=>e.Covers(line) && !e.Used.Contains(Fingerprint(line)) &&
                !e.Recent.Any(old=>CompanionMemory.Echoes(line,old) || CompanionMemory.Echoes(old,line)));
    }
    internal bool Complete(Entry[] batch,DateTime now,string line){
        if(!Current(batch))return false;
        var changed=rows.Where(e=>!batch.Contains(e)).ToList();
        foreach(var e in batch.Where(e=>e.EveryMinutes>0)){
            var next=e.Copy();long period=TimeSpan.FromMinutes(e.EveryMinutes).Ticks;
            next.DueUtc=e.DailyTime==null?e.DueUtc+(Math.Max(0,now.Ticks-e.DueUtc)/period+1)*period:NextDaily(e.DailyTime,now).Ticks;
            if(line!=null){next.Used=e.Used.Concat(new[]{Fingerprint(line)}).ToArray();next.Recent=new[]{line}.Concat(e.Recent).Take(4).ToArray();}
            changed.Add(next);
        }
        Save(changed);return true;
    }
    internal string Describe(){
        if(Error!=null)return Error;
        return rows.Count==0?"当前没有定时提醒。":String.Join("\n",Items.Select(e=>e.Subject+" · "+e.Schedule+(e.Paused?" · 已暂停":" · 下次 "+e.LocalDue)));
    }
    internal static int SmallNumber(string source){
        int n;if(Int32.TryParse(source,NumberStyles.None,CultureInfo.InvariantCulture,out n))return n;
        if(!Regex.IsMatch(source,"^(?:[一二两三四五六七八九]?十[一二三四五六七八九]?|零?[零一二两三四五六七八九])$"))return -1;
        string digits="零一二三四五六七八九",s=source.Replace('两','二');
        int ten=s.IndexOf('十');
        return ten<0?digits.IndexOf(s[s.Length-1]):(ten==0?1:digits.IndexOf(s[0]))*10+(ten==s.Length-1?0:digits.IndexOf(s[ten+1]));
    }
    // Unambiguous durations in a direct chat command are interpreted exactly as written.
    // Other wording and follow-ups use the model's reminder tool.
    internal bool TryDirectCreate(string text,DateTime now,out string receipt){
        receipt=null;
        var clock=Regex.Match(text,@"^(?:请(?:你)?|帮我|麻烦你)?\s*(?<day>每天|今天|明天)\s*(?<period>上午|下午|早上|晚上|中午)?\s*(?<hour>\d{1,2}|[零一二两三四五六七八九十]{1,3})(?:(?:[:：](?<minutes>\d{2}))|[点时](?:(?<half>半)|(?<minutes>\d{1,2}|[零一二三四五六七八九十]{1,3})分?)?)\s*[，, ]*(?:提醒|喊|叫)我(?<what>[^，,。！？!?；;\r\n]+)[。！! ]*$");
        if(clock.Success){
            int hour=SmallNumber(clock.Groups["hour"].Value),minute=clock.Groups["half"].Success?30:clock.Groups["minutes"].Success?SmallNumber(clock.Groups["minutes"].Value):0;
            string period=clock.Groups["period"].Value;
            if(hour<0 || hour>23 || minute<0 || minute>59 || (period.Length>0 && (hour==0 || hour>12))){receipt="提醒未创建，请再确认钟点。";return true;}
            if((period=="下午" || period=="晚上" || (period=="中午" && hour<=6)) && hour<12)hour+=12;
            if((period=="上午" || period=="早上") && hour==12)hour=0;
            string day=clock.Groups["day"].Value,subject=clock.Groups["what"].Value;
            try{
                DateTime target=now.ToLocalTime().Date.AddDays(day=="明天"?1:0).AddHours(hour).AddMinutes(minute);
                receipt=Confirmation(day=="每天"?AddDaily(subject,target.ToString("HH:mm",CultureInfo.InvariantCulture),now):Add(subject,0,target.ToUniversalTime(),now));
            }catch(ArgumentException ex){receipt="提醒未创建："+ex.Message;}
            return true;
        }
        var m=Regex.Match(text,@"^(?:请(?:你)?|帮我|麻烦你)?\s*(?<repeat>每(?:隔)?)?\s*(?<n>\d+|半|[一二两三四五六七八九十]{1,3})\s*(?<u>个?小时|分钟)\s*(?<after>之后|以后|后)?[，, ]*(?:提醒|喊|叫)我(?<what>[^，,。！？!?；;\r\n]+)(?:[，,]\s*(?:只提醒一次|就一次))?[。！! ]*$");
        if(!m.Success || m.Groups["repeat"].Success==m.Groups["after"].Success)return false;
        if(Regex.IsMatch(m.Groups["what"].Value,@"(?:每|分钟后|小时后).{0,12}(?:提醒|喊|叫)我"))return false;
        string n=m.Groups["n"].Value;bool hours=m.Groups["u"].Value.EndsWith("小时",StringComparison.Ordinal);
        if(n=="半" && !hours)return false;
        decimal count=n=="半"?.5m:SmallNumber(n);
        if(count<=0 || count>(hours?8760:525600)){receipt="提醒未创建：时间间隔超出可设置范围。";return true;}
        int minutes=(int)(count*(hours?60:1));
        try{
            var item=Add(m.Groups["what"].Value,m.Groups["repeat"].Success?minutes:0,now.AddMinutes(minutes),now);
            receipt=Confirmation(item);
        }catch(ArgumentException ex){receipt="提醒未创建："+ex.Message;}
        return true;
    }
    private static string Confirmation(Entry item){
        return "已启用提醒："+item.Subject+" · "+item.Schedule+" · 下次 "+item.LocalDue+"（本机时间）。";
    }
    internal string CreateFromTool(Dictionary<string,object> args,DateTime now){
        object value;
        string subject=args.TryGetValue("subject",out value)?value as string:null;
        string mode=args.TryGetValue("schedule",out value)?value as string:null;
        if(args.Count!=3 || !args.TryGetValue("when",out value) || (mode!="once_after" && mode!="repeat" && mode!="once_at" && mode!="daily_at"))
            throw new ArgumentException("需要提醒事项、提醒类型和时间。");
        string time=Convert.ToString(value,CultureInfo.InvariantCulture);
        if(mode=="daily_at")return Confirmation(AddDaily(subject,time,now));
        int minutes=0;DateTime when;
        if(mode=="once_at"){
            DateTime local;
            if(DateTime.TryParseExact(time,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out local)){
                var date=now.ToLocalTime().Date+local.TimeOfDay;
                if(date<=now.ToLocalTime())date=date.AddDays(1);
                when=date.ToUniversalTime();
            }else if(DateTime.TryParseExact(time,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out local))when=local.ToUniversalTime();
            else throw new ArgumentException("请给出 HH:mm 或 yyyy-MM-dd HH:mm 的本地时间。");
        }else{
            if(!Int32.TryParse(time,NumberStyles.None,CultureInfo.InvariantCulture,out minutes) || minutes<1 || minutes>525600)
                throw new ArgumentException("提醒间隔请用 1 至 525600 之间的整数分钟。");
            when=now.AddMinutes(minutes);
        }
        var item=Add(subject,mode=="repeat"?minutes:0,when,now);
        return Confirmation(item);
    }
}
