using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed partial class CompanionMemory
{
    public sealed class Agreement
    {
        public string Id, Subject, Source;
        public long EarliestUtc;
        public bool Asked, Closed;
    }

    internal IEnumerable<Agreement> Agreements {get{return TrackTopics?journal.Agreements.AsEnumerable():Enumerable.Empty<Agreement>();}}
    internal Agreement DueAgreement()
    {
        return Agreements.Where(x=>!x.Closed && !x.Asked && x.EarliestUtc<=utc().Ticks && !ReducedTopic(x.Subject))
            .OrderBy(x=>x.EarliestUtc).FirstOrDefault();
    }

    internal string AgreementContext(string cue=null)
    {
        var relevant=Agreements.Where(a=>cue==null || Regex.IsMatch(cue,@"约定|打算|计划|改期|推迟|约好|周末再说|做完了") || Related(a.Subject,cue)).ToArray();
        if(relevant.Length==0)return "";
        return "\n约定记录（与定时提醒分开；回答或更新时以此为准）：\n"+
            String.Join("\n",relevant.Where(x=>!x.Closed).Select(x=>x.Id+" "+x.Subject+" 最早跟进 "+
                new DateTime(x.EarliestUtc,DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm")+(x.Asked?" 已经问过，等待用户":"")))+
            "\n已结束，不再追问："+String.Join("、",relevant.Where(x=>x.Closed).Select(x=>x.Subject));
    }

    private static readonly Regex RelativeDay=new Regex(@"(?<day>下周[一二三四五六日天]|周末|后天|明天|明晚|明早|今晚|今天)(?<period>早上|上午|中午|下午|晚上)?(?:(?<h>\d{1,2}|[一二三四五六七八九十两]{1,3})(?:点(?<half>半)?|[:：](?<m>\d{2})))?");
    private static bool LocalDay(string text,DateTime now,out DateTime at,out Match match)
    {
        at=now;match=RelativeDay.Match(text);if(!match.Success)return false;
        string day=match.Groups["day"].Value,period=match.Groups["period"].Value;
        int weekday=((int)now.DayOfWeek+6)%7;
        int days=day=="周末"?Math.Max(0,5-weekday):day=="后天"?2:day.StartsWith("明")?1:0;
        if(day.StartsWith("下周"))days=7-weekday+"一二三四五六日".IndexOf(day[2]=='天'?'日':day[2]);
        int hour=period=="下午"?15:period=="中午"?12:period=="晚上"||day.EndsWith("晚")?19:10,minute=0;
        if(match.Groups["h"].Success){
            hour=PetReminders.SmallNumber(match.Groups["h"].Value);minute=match.Groups["half"].Success?30:match.Groups["m"].Success?int.Parse(match.Groups["m"].Value):0;
            if(hour<0||hour>23||minute>59)return false;
            if((period=="下午"||period=="晚上"||day.EndsWith("晚")||(period=="中午"&&hour<=6))&&hour<12)hour+=12;
        }
        at=now.Date.AddDays(days).AddHours(hour).AddMinutes(minute);
        if(at<=now && day=="周末" && weekday>=5 && !match.Groups["h"].Success)at=now.AddMinutes(30);
        return at>now;
    }
    private static bool Indirect(string text){
        return Regex.IsMatch(text,@"假如|假设|举例|例如|比如|如果|据说|他说|她说|别人说|原话是|别记|不要记|不要保存|私密|保密|隐私|[“「『]|[?？]|提醒我|提醒一下|不打算|没打算|不准备|没准备|不确定");
    }
    internal bool TryAgreementTurn(string text,string previous,out string result)
    {
        result=null;
        if(!CanTrackTopics(text) || text.Length>240 || Indirect(text))return false;
        DateTime at;Match date;
        bool dated=LocalDay(text,utc().ToLocalTime(),out at,out date);
        var pending=Agreements.Where(x=>!x.Closed).ToArray();
        bool defer=dated && Regex.IsMatch(text,@"改到|改成|推到|推迟|延到|再说|再聊|延期");
        bool close=!dated && !Regex.IsMatch(text,@"还没|没有|没完成|差点|要是") &&
            Regex.IsMatch(text,@"已经.{0,8}(?:好了|完了|发了|交了|完成|做完|搞定)|(?:发完|做完|搞定|办完|取消|不用跟进|不用再问|不做)了?[。，,！!吧呀啦\s]*$");
        if(pending.Length>0 && (defer || close)){
            var matches=pending.Where(x=>Related(text,x.Subject)).ToArray();
            bool referring=defer || Regex.IsMatch(text,@"^(?:嗯[，, ]*)?(?:我|这事儿?|那件事|那个)?(?:已[经]?|都|早就)?(?:发|交|做|办|弄|写)?(?:完|好|搞定|完成)?了[呀啦吧。！!，,\s]*$") || text.Contains("这事儿搞定");
            if(matches.Length==0 && referring)matches=pending.Where(x=>Related(previous,x.Subject) || Related(previous,x.Source)).ToArray();
            if(matches.Length==0 && referring && pending.Length==1 && (pending[0].Asked || LastAgreementId==pending[0].Id))matches=pending;
            if(matches.Length==1){
                result=ChangeAgreement(close?"close":"defer",matches[0].Id,null,text,at.ToString("yyyy-MM-dd HH:mm"),text);return true;
            }
            if(matches.Length>1){result="有多项约定，请问用户指哪一项，暂不变更。";return true;}
        }
        if(!dated || !Regex.IsMatch(text,@"我(?:们)?(?:打算|计划|准备|想在|明天|明晚|明早|后天|周末|下周)|咱们|我们约好|还要.{1,15}[，,].{0,12}再"))return false;
        string subject=Regex.Replace(text.Substring(date.Index+date.Length),@"^[\s，,]*(?:有空|再|一起|打算|准备|去|要)*","").Trim(' ','。','！','!','吧','呀','啦');
        if(subject.Length<2 || subject.Length>75 || subject.Contains("，") || subject.Contains(",") || !CanSurface(subject))return false;
        result=ChangeAgreement("create",null,subject,text,at.ToString("yyyy-MM-dd HH:mm"),text);return true;
    }
    internal string LastAgreementId {get;private set;}
    internal void EndAgreementTurn(){LastAgreementId=null;}
    internal string ChangeAgreement(string action,string id,string subject,string quote,string when,string user)
    {
        if(!TrackTopics || String.IsNullOrWhiteSpace(user) || ContainsSensitiveData(user))return "未记录：当前不能保存约定。";
        if(String.IsNullOrWhiteSpace(quote) || !user.Contains(quote) || quote.Length>240)return "未记录：需要本次用户原话作为依据。";
        if(Indirect(user) || Regex.IsMatch(user,@"住址|电话号|手机号|身份证|诊断|病历|工资|薪水|账户|账号|客户|机密|https?://|www\.|[A-Za-z]:[\\/]|\\\\|\b1[3-9]\d{9}\b"))return "未变更约定。";
        var existing=Agreements.FirstOrDefault(x=>x.Id==id);
        bool create=action=="create",close=action=="close";
        if(!create && !close && action!="defer")return "未知约定操作。";
        if(create && (String.IsNullOrWhiteSpace(subject) || subject.Trim().Length<2 || subject.Length>75 || !user.Contains(subject) || !CanSurface(subject) || subject.Any(Char.IsControl)))
            return "未建立：事项需要是用户原话中的具体内容。";
        if(create){
            existing=Agreements.FirstOrDefault(x=>!x.Closed && x.Subject==subject);
            if(existing!=null)return "这项约定已经存在："+existing.Subject;
        }else if(existing==null || existing.Closed)return "未变更：没有这项待跟进的约定。";
        DateTime at=utc().ToLocalTime();Match date;
        if(!close && LocalDay(user,at,out at,out date))when=at.ToString("yyyy-MM-dd HH:mm");
        if(!close && (!DateTime.TryParseExact(when,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out at) ||
            at.ToUniversalTime()<=utc() || at.ToUniversalTime()>utc().AddYears(5)))return "未记录：请确认未来的本地跟进时间。";
        if(create && Regex.IsMatch(user,@"不想|不去|不发|不会|不用做|未决定|还没决定"))return "未建立约定。";
        var row=new Agreement{Id=create?Guid.NewGuid().ToString("N").Substring(0,8):existing.Id,Subject=create?subject:existing.Subject,
            Source=create?quote:existing.Source,EarliestUtc=close?existing.EarliestUtc:at.ToUniversalTime().Ticks,Closed=close};
        var previous=journal.Agreements;
        journal.Agreements=previous.Where(x=>x!=existing).Concat(new[]{row}).ToList();
        bool wasDirty=dirty;dirty=true;
        if(!Save()){journal.Agreements=previous;dirty=wasDirty;return Error;}
        LastAgreementId=row.Id;
        return close?"已结束约定："+row.Subject:"已保存约定："+row.Subject+"，最早跟进 "+when;
    }

    internal bool MarkAsked(Agreement item)
    {
        if(!Agreements.Contains(item) || item.Closed || item.Asked)return false;
        bool wasDirty=dirty;item.Asked=true;dirty=true;
        if(Save()){LastAgreementId=item.Id;return true;}
        item.Asked=false;dirty=wasDirty;return false;
    }

    internal static bool Related(string text,string topic)
    {
        if(String.IsNullOrWhiteSpace(text)||String.IsNullOrWhiteSpace(topic))return false;
        return text.Contains(topic) || topic.Contains(text) || MatchScore(text,topic)>=Math.Max(2,Math.Min(5,(topic.Length+2)/3));
    }
    internal bool ReducedTopic(string text){return TrackTopics && journal.LessTopics.Any(t=>Related(text,t));}
    internal bool HoldTopic(string text,Agreement allowed)
    {
        return ReducedTopic(text) || Agreements.Any(x=>x!=allowed && (x.Closed || x.Asked || x.EarliestUtc>utc().Ticks) && Related(text,x.Subject));
    }
    internal string VoiceGuidance(){return !TrackTopics || journal.VoiceExamples.Count==0?"":"\n用户喜欢下面这些话的语气。只学习表达方式，不复述、不引用事实："+String.Join(" / ",journal.VoiceExamples);}
    internal string InitiativeGuidance()
    {
        if(!TrackTopics)return "";
        return VoiceGuidance()+
            (journal.LessTopics.Count==0?"":"\n用户希望你少主动聊这些内容，换个话题："+String.Join(" / ",journal.LessTopics))+
            "\n不主动追问这些已经结束、改期或已问过的约定："+String.Join("、",Agreements.Where(x=>x.Closed || x.Asked || x.EarliestUtc>utc().Ticks).Select(x=>x.Subject));
    }
    internal bool RateInitiative(string text,bool voice)
    {
        if(!TrackTopics || !CanSurface(text))return false;
        var before=voice?journal.VoiceExamples:journal.LessTopics;
        var next=before.Where(t=>t!=text).Concat(new[]{text}).Reverse().Take(16).Reverse().ToList();
        if(voice)journal.VoiceExamples=next;else journal.LessTopics=next;
        bool wasDirty=dirty;dirty=true;if(Save())return true;
        if(voice)journal.VoiceExamples=before;else journal.LessTopics=before;
        dirty=wasDirty;return false;
    }
    internal sealed class LinePreference{internal bool Voice;internal string Text;}
    internal IEnumerable<LinePreference> LinePreferences {get{return journal.VoiceExamples.Select(s=>new LinePreference{Voice=true,Text=s}).Concat(journal.LessTopics.Select(s=>new LinePreference{Text=s}));}}
    private bool ForgetCompanionPreferences(string term)
    {
        if(String.IsNullOrWhiteSpace(term))return false;
        int count=journal.Agreements.RemoveAll(x=>x.Subject.Contains(term)||x.Source.Contains(term)||term.Contains(x.Subject));
        count+=journal.VoiceExamples.RemoveAll(x=>x.Contains(term)||term.Contains(x));
        count+=journal.LessTopics.RemoveAll(x=>x.Contains(term)||term.Contains(x));
        if(count>0)dirty=true;return count>0;
    }
    private void ClearCompanionPreferences()
    {
        LastAgreementId=null;journal.Agreements.Clear();journal.VoiceExamples.Clear();journal.LessTopics.Clear();
    }
}
