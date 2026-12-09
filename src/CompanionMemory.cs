using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed partial class CompanionMemory
{
    public sealed class Topic
    {
        public int Id {get;set;}
        public string Summary {get;set;}
        public bool IsMoment {get;set;}
        public string ReplyDetail {get;set;}
        internal string RecallText {get{return Summary+(String.IsNullOrEmpty(ReplyDetail)?"":"\n你当时说过："+ReplyDetail);}}
    }
    public sealed class Visit
    {
        public string Key {get;set;}
        public string App {get;set;}
        public string Title {get;set;}
        public int CodexState {get;set;}
        public long Start {get;set;}
        public long End {get;set;}
        internal string Subject {get{return (String.IsNullOrEmpty(Title)?App:App+" · "+Title)+
            (CodexState==1?"（观察到回合结束）":CodexState==2?"（观察到回合运行中）":"");}}
        internal DateTime LocalStart {get{return new DateTime(Start,DateTimeKind.Utc).ToLocalTime();}}
    }
    public sealed class DialogueLine
    {
        public string Role,Text,PublicResult,SpokenAt,TurnId;
        public bool AboutActivity,StartedByPet,IsAfterthought,IsRiddle,AnsweredFromActivityEvidence;
        internal string DesktopAppSubject; // Session-only reference for "那它现在呢？".
    }
    public sealed class DialogueDigest
    {
        public string Text {get;set;}
        public string[] Quotes {get;set;}
        internal string Context {get{return WithQuotes(Text,Quotes);}}
        internal static string WithQuotes(string text,string[] quotes){
            return (quotes==null || quotes.Length==0?"":"关键原话（优先于转述）：\n"+String.Join("\n",quotes)+"\n")+
                (String.IsNullOrEmpty(text)?"":"整理笔记："+text);
        }
    }
    public sealed class Journal
    {
        public FonsBook Wallet = new FonsBook();
        public ChristmasBook Christmas = new ChristmasBook();
        public CalendarBook Calendar = new CalendarBook();
        public List<Agreement> Agreements = new List<Agreement>();
        public List<string> VoiceExamples = new List<string>();
        public List<string> LessTopics = new List<string>();
        public int Version {get;set;}
        public bool Recording {get;set;}
        public bool Titles {get;set;}
        public bool Share {get;set;}
        public List<Visit> Visits {get;set;}
        public List<string> Notes {get;set;}
        public List<Topic> Topics {get;set;}
        public PetRiddleState Riddle {get;set;}
        public List<DialogueLine> Dialogue {get;set;}
        public List<DialogueLine> ArchivedDialogue=new List<DialogueLine>();
        public ProfileNotebook Profile {get;set;}
        public PetUserProfile.Data ConfirmedProfile {get;set;}
        public DialogueDigest EarlierDialogue {get;set;}
        public bool TrackTopics {get;set;}
        public bool Muted {get;set;}
        public Dictionary<string,long> Recalled {get;set;}
        public Journal(){Dialogue=new List<DialogueLine>();Version=1;Recording=true;Titles=true;TrackTopics=true;Visits=new List<Visit>();Notes=new List<string>();Topics=new List<Topic>();Recalled=new Dictionary<string,long>();}
    }
    private const int MaxVisits=10000,MaxNotes=150;
    private readonly string path;
    private readonly Func<DateTime> utc;
    private readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=8000000};
    private readonly Dictionary<string,string> allowed=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    private Journal journal=new Journal();
    private Visit active;
    private bool committed,dirty,unreadable;
    private long dialogueRevision;
    private long nextFlush;
    private string diskStamp;
    internal string Error {get;private set;}
    internal bool Recording {get{return !unreadable && journal.Recording;}}
    internal bool Titles {get{return journal.Titles;}}
    internal bool Share {get{return !unreadable && journal.Share;}}
    internal bool CanEdit {get{return !unreadable;}}
    internal bool TrackTopics {get{return CanEdit && journal.TrackTopics;}}
    internal bool Muted {get{return journal.Muted;}}
    internal DialogueDigest Digest {get{return TrackTopics?journal.EarlierDialogue:null;}}
    internal IEnumerable<DialogueLine> RecentDialogue
    {
        get{return TrackTopics?journal.Dialogue.Where(ShareableLine):Enumerable.Empty<DialogueLine>();}
    }
    internal IEnumerable<DialogueLine> ArchivedDialogue {get{return TrackTopics?journal.ArchivedDialogue.Where(ShareableLine):Enumerable.Empty<DialogueLine>();}}
    private static bool ShareableLine(DialogueLine line)
    {
        return line!=null && (line.Role=="assistant" || line.Role=="user") && !line.AboutActivity &&
            CanSurface(line.Text) && (line.PublicResult==null || !ContainsSensitiveData(line.PublicResult));
    }
    internal bool CommitDialogue(params DialogueLine[] published)
    {
        // An answer may contain an example URL or other non-shareable material.
        // Keep the user's eligible request, never the excluded response or screen turn.
        if(published.Length==2 && ShareableLine(published[0]) && published[0].Role=="user" &&
            published[1]!=null && published[1].Role=="assistant" && !published[1].AboutActivity && !ShareableLine(published[1]))
            published=new[]{published[0]};
        if(!TrackTopics || published.Length==0 || !published.All(ShareableLine))return true;
        string turnId=Guid.NewGuid().ToString("N");
        foreach(var line in published)line.TurnId=turnId;
        if(journal.Profile!=null)QueueProfileTurns(journal.Profile,published,journal.Dialogue.LastOrDefault());
        journal.Dialogue.AddRange(published);
        dirty=true;return Save();
    }
    internal bool Checkpoint(DialogueDigest previous,DialogueLine[] prefix,string summary,string[] quotes)
    {
        if(!TrackTopics || prefix.Length==0 || previous!=Digest || !journal.Dialogue.Take(prefix.Length).SequenceEqual(prefix) ||
           !ValidDigest(summary))return false;
        var before=journal.Dialogue;
        var oldArchive=journal.ArchivedDialogue;
        bool wasDirty=dirty;
        journal.ArchivedDialogue=PetDialogueContext.ArchiveSuffix(ArchivedDialogue,prefix.Where(ShareableLine).ToArray()).ToList();
        journal.Dialogue=before.Skip(prefix.Length).ToList();
        journal.EarlierDialogue=new DialogueDigest{Text=summary,Quotes=quotes};
        dirty=true;
        if(Save())return true;
        journal.Dialogue=before;journal.ArchivedDialogue=oldArchive;journal.EarlierDialogue=previous;dirty=wasDirty;return false;
    }
    internal async Task<DialogueLine[]> CompactAsync(int budget,bool local,Func<string,string,Task<string>> summarize,Action checkActive)
    {
        checkActive();
        var previous=Digest;
        long revision=dialogueRevision;
        var lines=RecentDialogue.ToArray();
        // Older builds sometimes summarized a run of solo remarks as shared
        // history. Rebuild from the attributable words when that's all we have.
        string summary=previous==null?null:previous.Quotes!=null && previous.Quotes.Length!=0 &&
            previous.Quotes.All(q=>q.Contains(" 曳尔沐主动说："))?null:previous.Text;
        int count=PetDialogueContext.Prefix(lines,previous==null?null:previous.Context,budget);
        // Even a single exchange can exceed the allowance (for example a pasted document).
        if(count==0 && lines.Sum(x=>(long)PetDialogueContext.Tokens(x.Text))>budget)count=lines.Length;
        if(count==0)return new DialogueLine[0];
        var prefix=lines.Take(count).ToArray();
        var quotes=PetDialogueContext.Evidence(previous==null?null:previous.Quotes,prefix);
        string following=count<lines.Length && lines[count].Role=="user"?lines[count].Text:null;
        var exchange=prefix.Any(x=>x.Role=="user")?PetDialogueContext.ConversationFor(prefix,following).ToArray():new DialogueLine[0];
        foreach(string batch in PetDialogueContext.Batches(exchange,local?3000:6400)){
            summary=await summarize(DialogueDigest.WithQuotes(summary,quotes.Where(q=>q.Contains(" 用户：")).ToArray()),batch);
            checkActive();
            if(revision!=dialogueRevision || !TrackTopics || previous!=Digest)return new DialogueLine[0];
            if(!ValidDigest(summary))throw new InvalidDataException("未取得完整的对话摘要。");
        }
        if(String.IsNullOrEmpty(summary))summary="这一段只有曳尔沐主动发过消息。";
        return Checkpoint(previous,prefix,summary,quotes)?prefix:new DialogueLine[0];
    }
    internal static bool ValidDigest(string text)
    {
        return !String.IsNullOrWhiteSpace(text) && text.Length<=6000 && !ContainsSensitiveData(text);
    }
    internal bool SetMuted(bool muted){journal.Muted=muted;dirty=true;return Save();}
    // The review window can forget a stored project even while topic tracking is paused.
    internal PetRiddleState RiddleForReview {get{return CanEdit && journal.Riddle!=null?journal.Riddle.Clone():null;}}
    internal PetRiddleState ReadRiddle(){return TrackTopics?RiddleForReview:null;}
    internal bool SaveRiddle(PetRiddleState next)
    {
        if(!CanEdit || (next!=null && !TrackTopics))return false;
        var previous=journal.Riddle;
        if(previous==null && next==null)return true;
        bool previouslyDirty=dirty;
        journal.Riddle=next==null?null:next.Clone();
        dirty=true;
        if(Save())return true;
        // A later activity flush must not commit a turn the pet never delivered.
        journal.Riddle=previous;dirty=previouslyDirty;
        return false;
    }
    internal IEnumerable<Topic> Topics {get{return journal.Topics.AsEnumerable().Reverse().Where(t=>!t.IsMoment);}}
    internal IEnumerable<Topic> Moments {get{return journal.Topics.AsEnumerable().Reverse().Where(t=>t.IsMoment);}}
    internal IEnumerable<string> Notes {get{return journal.Notes.AsEnumerable().Reverse();}}
    internal IEnumerable<Visit> Visits {get{Trim();return journal.Visits.AsEnumerable().Reverse();}}
    internal string Nickname {get{
        if(ConfirmedProfile!=null && ConfirmedProfile.Name.Length>0)return ConfirmedProfile.Name;
        if(ConfirmedProfile!=null && ConfirmedProfile.NameRemoved)return null;
        var n=Notes.FirstOrDefault(s=>s.StartsWith("称呼：",StringComparison.Ordinal));return n==null?null:n.Substring(3);
    }}

    internal CompanionMemory(string file,IEnumerable<string> paths,Func<DateTime> clock)
    {
        path=file;utc=clock;
        try {
            if(File.Exists(path)){
                byte[] encrypted=ReadBounded();diskStamp=Hash(encrypted);
                byte[] plain=ProtectedData.Unprotect(encrypted,null,DataProtectionScope.CurrentUser);
                try {
                    var restored=json.Deserialize<Journal>(Encoding.UTF8.GetString(plain));
                    if(restored==null || restored.Version!=1 || restored.Visits==null || restored.Notes==null ||
                        restored.Topics==null || restored.Recalled==null || restored.Topics.Any(t=>t==null || t.Id<=0 || String.IsNullOrWhiteSpace(t.Summary)) ||
                        restored.Visits.Any(v=>v==null || String.IsNullOrWhiteSpace(v.Key) || String.IsNullOrWhiteSpace(v.App) ||
                            v.Start<=0 || v.End<v.Start || v.End>DateTime.MaxValue.Ticks) || restored.Notes.Any(String.IsNullOrWhiteSpace))
                        throw new InvalidDataException();
                    if(restored.Wallet==null)restored.Wallet=new FonsBook();
                    if(restored.Wallet.Days==null || restored.Wallet.Days.Values.Any(d=>d==null || d.Time==null))throw new InvalidDataException();
                    if(restored.Dialogue==null)restored.Dialogue=new List<DialogueLine>();
                    if(restored.ArchivedDialogue==null)restored.ArchivedDialogue=new List<DialogueLine>();
                    if(restored.Agreements==null)restored.Agreements=new List<Agreement>();
                    if(restored.VoiceExamples==null)restored.VoiceExamples=new List<string>();
                    if(restored.LessTopics==null)restored.LessTopics=new List<string>();
                    if(restored.EarlierDialogue!=null && !ValidDigest(restored.EarlierDialogue.Text))restored.EarlierDialogue=null;
                    if(restored.EarlierDialogue!=null && restored.EarlierDialogue.Quotes!=null)
                        restored.EarlierDialogue.Quotes=restored.EarlierDialogue.Quotes.Where(CanSurface).ToArray();
                    journal=restored;
                } finally{Array.Clear(plain,0,plain.Length);}
            }
        } catch(Exception){unreadable=true;Error="这本手记暂时读不出来，记录和分享已暂停。";}
        SetAllowed(paths);
    }
    private byte[] ReadBounded()
    {
        if(new FileInfo(path).Length>10000000)throw new InvalidDataException();
        return File.ReadAllBytes(path);
    }
    private static string Hash(byte[] bytes)
    {
        using(var h=SHA256.Create())return Convert.ToBase64String(h.ComputeHash(bytes));
    }
    internal void SetAllowed(IEnumerable<string> paths)
    {
        Break();allowed.Clear();
        foreach(string p in paths)allowed[p]=Hash(Encoding.UTF8.GetBytes(p.ToUpperInvariant()));
        var keys=new HashSet<string>(allowed.Values);
        if(journal.Visits.RemoveAll(v=>!keys.Contains(v.Key))>0)dirty=true;
        Trim();if(dirty)Save();
    }
    private void Trim()
    {
        long oldest=utc().ToLocalTime().Date.AddDays(-29).ToUniversalTime().Ticks;
        if(journal.Visits.RemoveAll(v=>v.Start<oldest)>0)dirty=true;
        if(journal.Visits.Count>MaxVisits){journal.Visits.RemoveRange(0,journal.Visits.Count-MaxVisits);dirty=true;}
    }
    private bool Save()
    {
        if(unreadable)return false;
        if(!dirty)return true;
        string tmp=null;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var guard=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None)){
                string actual=File.Exists(path)?Hash(ReadBounded()):null;
                if(!String.Equals(actual,diskStamp,StringComparison.Ordinal)){
                    unreadable=true;Error="另一份桌宠已修改手记，请重新打开桌宠再继续。";return false;
                }
                byte[] plain=Encoding.UTF8.GetBytes(json.Serialize(journal)), encrypted;
                try{encrypted=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);}
                finally{Array.Clear(plain,0,plain.Length);}
                if(encrypted.Length>10000000)throw new IOException("手记超出可读取的大小。");
                tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(encrypted,0,encrypted.Length);f.Flush(true);}
                if(actual==null)File.Move(tmp,path);else File.Replace(tmp,path,null,true);
                tmp=null;diskStamp=Hash(encrypted);dirty=false;Error=null;return true;
            }
        } catch(Exception ex){Error="手记暂时无法写入磁盘（"+ex.HResult.ToString("X8")+"）。";return false;}
        finally{if(tmp!=null)try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    internal void Flush(){Trim();Save();}
    internal void Break(){active=null;committed=false;}
    internal void Maintain()
    {
        long now=utc().Ticks;
        if(now<nextFlush)return;
        nextFlush=now+TimeSpan.FromSeconds(30).Ticks;Flush();
    }
    private static readonly Regex PrivateWindow=new Regex(@"无痕|隐私浏览|隐身模式|InPrivate|Incognito|Private Browsing|1Password|Bitwarden|KeePass",RegexOptions.IgnoreCase);
    private static readonly Regex Sensitive=new Regex(@"(?:api[ _-]?key|password|passwd|access[ _-]?token|private[ _-]?key|验证码|密码|口令|银行卡|私钥)|\b(?:sk-|gh[pousr]_|AKIA)[A-Za-z0-9_-]{8,}|\b[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}|\b[0-9]{12,}\b|[A-Za-z0-9_=-]{32,}",RegexOptions.IgnoreCase);
    private static string Clean(string text,int max)
    {
        string s=Regex.Replace(text??"", @"[\p{Cc}\p{Cf}\s]+"," ").Trim();
        if(s.Length<=max)return s;
        return s.Substring(0,Char.IsHighSurrogate(s[max-1])?max-1:max).TrimEnd();
    }
    internal void Observe(string exe,string label,string title,int codexState=0)
    {
        string key;
        if(!Recording || String.IsNullOrEmpty(exe) || !allowed.TryGetValue(exe,out key) ||
            PrivateWindow.IsMatch((label??"")+" "+(title??""))) {Break();return;}
        title=title??"";
        if(!Titles || Sensitive.IsMatch(title) || Regex.IsMatch(title,@"https?://|[A-Za-z]:\\|\\\\",RegexOptions.IgnoreCase))
            title="";
        else title=Clean(title,90);
        label=Clean(label,55);if(label.Length==0){Break();return;}
        if(String.Equals(title,label,StringComparison.OrdinalIgnoreCase))title="";
        long now=utc().Ticks;
        if(active==null || active.Key!=key || active.Title!=title || now<active.End ||
            now-active.End>TimeSpan.FromSeconds(15).Ticks || active.LocalStart.Date!=utc().ToLocalTime().Date) {
            active=new Visit{Key=key,App=label,Title=title,CodexState=codexState,Start=now,End=now};committed=false;return;
        }
        active.End=now;
        if(codexState==1 || (codexState==2 && active.CodexState==0))active.CodexState=codexState;
        if(!committed && now-active.Start>=TimeSpan.FromSeconds(8).Ticks) {
            journal.Visits.Add(active);committed=true;
        }
        if(committed){dirty=true;Maintain();}
    }
    internal bool Configure(bool recording,bool titles,bool share)
    {
        if(unreadable)return false;
        Break();journal.Recording=recording;journal.Titles=titles;journal.Share=share;
        if(!titles)foreach(var v in journal.Visits)v.Title="";
        dirty=true;return Save();
    }
    internal bool Forget(object item)
    {
        if(unreadable)return false;
        dialogueRevision++;
        if(item is DialogueDigest){
            if(item!=journal.EarlierDialogue)return false;
            ForgetProfileSources(s=>s.Id.StartsWith("digest/"));
            journal.ArchivedDialogue.Clear();
            journal.EarlierDialogue=null;dirty=true;return Save();
        }
        if(item is ChristmasPhoto)return SaveChristmas(book=>book.Photos.Remove((ChristmasPhoto)item));
        var agreement=item as Agreement;var preference=item as LinePreference;
        if(agreement!=null){journal.Agreements.Remove(agreement);dirty=true;return Save();}
        if(preference!=null){(preference.Voice?journal.VoiceExamples:journal.LessTopics).Remove(preference.Text);dirty=true;return Save();}
        var line=item as DialogueLine;
        if(line!=null){
            ForgetCompanionPreferences(line.Text);
            ForgetProfileSources(s=>s.Id==ProfileSourceId(line) || s.ContextId==ProfileSourceId(line) || s.Text==line.Text);
            journal.Dialogue.RemoveAll(x=>x==line || (line.TurnId!=null && x.TurnId==line.TurnId));
            if(journal.ArchivedDialogue.RemoveAll(x=>x==line || (line.TurnId!=null && x.TurnId==line.TurnId))>0){
                journal.EarlierDialogue=null;ForgetProfileSources(s=>s.Id.StartsWith("digest/"));
            }
            dirty=true;return Save();
        }
        string term=item is Topic?((Topic)item).Summary:item as string;
        if(!String.IsNullOrWhiteSpace(term))RemoveMatchingDialogue(term);
        if(item is PetRiddleState)return SaveRiddle(null);
        if(item is Visit){var v=(Visit)item;if(active==v)Break();journal.Visits.Remove(v);}
        else if(item is Topic)journal.Topics.Remove((Topic)item);
        else journal.Notes.Remove(item as string);
        dirty=true;return Save();
    }
    private bool RemoveMatchingDialogue(string term)
    {
        bool changedPreferences=ForgetCompanionPreferences(term);
        bool profileChanged=ForgetProfileSources(s=>s.Text.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);
        var matches=journal.Dialogue.Concat(journal.ArchivedDialogue).Where(x=>x.Text.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
        bool digestMatch=journal.EarlierDialogue!=null && (journal.EarlierDialogue.Context.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0 ||
            (term.Length>=4 && MatchScore(journal.EarlierDialogue.Context,term)>=Math.Max(3,(term.Length-1)*2/3)));
        if(matches.Length==0 && !digestMatch)return profileChanged || changedPreferences;
        dialogueRevision++;
        if(digestMatch)journal.EarlierDialogue=null;
        var turns=new HashSet<string>(matches.Where(x=>x.TurnId!=null).Select(x=>x.TurnId));
        journal.Dialogue.RemoveAll(x=>matches.Contains(x) || turns.Contains(x.TurnId));
        if(journal.ArchivedDialogue.RemoveAll(x=>matches.Contains(x) || turns.Contains(x.TurnId))>0)journal.EarlierDialogue=null;
        dirty=true;return true;
    }
    internal bool Clear()
    {
        dialogueRevision++;
        ResetNotebook();
        if(unreadable){journal=new Journal{Recording=false,Share=false};unreadable=false;}
        ClearCompanionPreferences();
        journal.Christmas=new ChristmasBook{InviteYear=Holiday.InviteYear,Invites=Holiday.Invites};
        Break();journal.Dialogue.Clear();journal.ArchivedDialogue.Clear();journal.EarlierDialogue=null;journal.Visits.Clear();journal.Notes.Clear();journal.Topics.Clear();journal.Recalled.Clear();journal.Riddle=null;dirty=true;return Save();
    }
    internal void SetTopicTracking(bool enabled)
    {
        if(!CanEdit)return;
        dialogueRevision++;
        journal.TrackTopics=enabled;
        if(!enabled)ClearCompanionPreferences();
        if(!enabled){journal.Dialogue.Clear();journal.ArchivedDialogue.Clear();journal.EarlierDialogue=null;ResetNotebook(true);}else NotifyNotebook();
        dirty=true;Save();
    }
    internal static bool ContainsSensitiveData(string input){return Sensitive.IsMatch(input);}
    internal bool CanTrackTopics(string input){return TrackTopics && !Sensitive.IsMatch(input);}
    private static readonly Regex PrivateOrDeferred=new Regex(
        @"私事|隐私|保密|别(?:再)?(?:提|说|聊|打扰)|不(?:要|用|想)(?:再)?(?:提|聊|打扰)|先不聊|先忙|晚安|安静一会|改天|等我回来|下次再|(?:明天|回来|回头|以后|晚点|周末).{0,8}再(?:谈|聊|说|选)|"+
        @"住址|电话号|手机号|身份证|诊断|病历|工资|薪水|账户|账号|客户|机密|https?://|www\.|[A-Za-z]:[\\/]|\\\\|\b1[3-9]\d{9}\b",RegexOptions.IgnoreCase);
    internal static bool AsksForQuiet(string text)
    {
        return Regex.IsMatch(text,@"(?:别|不要|不用)(?:再)?(?:来)?打扰|先别(?:来)?找我|让我(?:先)?(?:静一静|安静一会|专心一会)|我想静静|安静(?:一会儿?|一下)|^(?:我(?:要|得)?|那我)?先忙(?:一会儿?)?[啦了吧。！!…，,\s]*$|^(?:那就|先说声)?晚安[啦呀了。！!…\s]*$|(?:先不聊了|等我回来再聊)");
    }
    internal static bool CanSurface(string text)
    {
        return !String.IsNullOrWhiteSpace(text) && !PrivateOrDeferred.IsMatch(text) && !Sensitive.IsMatch(text) && !AsksForQuiet(text);
    }
    internal static bool Echoes(string line,string earlier)
    {
        string a=Regex.Replace(line,@"[\s\p{P}\p{S}]","").ToLowerInvariant();
        string b=Regex.Replace(earlier,@"[\s\p{P}\p{S}]","").ToLowerInvariant();
        if(b.Contains(a))return true;
        int shared=0;
        for(int i=0;i+3<=a.Length;i++)if(b.Contains(a.Substring(i,3)))shared++;
        return a.Length>=5 && shared>=0.75*(a.Length-2);
    }
    internal IEnumerable<string> RecallChoices()
    {
        if(!TrackTopics)yield break;
        var entries=journal.Topics.AsEnumerable().Reverse().Select(t=>t.RecallText);
        if(Share)entries=entries.Concat(Notes.Where(n=>!n.StartsWith("称呼：")));
        long cutoff=utc().AddHours(-24).Ticks;
        foreach(string detail in entries.Where(CanSurface).Distinct()) {
            long when;
            if(!journal.Recalled.TryGetValue(Hash(Encoding.UTF8.GetBytes(detail)),out when) || when<cutoff)yield return detail;
        }
    }
    internal void Recalled(string detail)
    {
        long cutoff=utc().AddHours(-24).Ticks;
        foreach(var k in journal.Recalled.Where(p=>p.Value<cutoff).Select(p=>p.Key).ToArray())journal.Recalled.Remove(k);
        journal.Recalled[Hash(Encoding.UTF8.GetBytes(detail))]=utc().Ticks;
        dirty=true;Save();
    }
    internal string ReadReflection(string content,string source)
    {
        bool invite;return ReadReflection(content,source,false,out invite);
    }
    internal string ReadReflection(string content,string source,bool hasConversation,out bool invite)
    {
        invite=false;
        if((source!=null && !TrackTopics) || String.IsNullOrWhiteSpace(content))return null;
        content=content.Trim();
        if(content.StartsWith("```json",StringComparison.OrdinalIgnoreCase) && content.EndsWith("```",StringComparison.Ordinal))
            content=content.Substring(7,content.Length-10).Trim();
        IDictionary<string,object> fields;
        try {fields=content.StartsWith("{")?json.Deserialize<Dictionary<string,object>>(content):
            source==null && !content.StartsWith("`") && !content.StartsWith("[") && !content.StartsWith("<")
                ?new Dictionary<string,object>{{"line",content}}:null;}
        catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}
        object anchorValue,lineValue;
        if(fields==null || !fields.TryGetValue("line",out lineValue))return null;
        string line=(lineValue as string??"").Trim();
        object flag;invite=fields.TryGetValue("inviteGame",out flag) && Equals(flag,true);
        if(line.Length==0 || line.Length>180 || Regex.IsMatch(line,@"[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]") || !CanSurface(line))return null;
        if(source==null)return !hasConversation && Regex.IsMatch(line,@"上次|你说过|你提过|你还记得|咱们以前|我们之前")?null:line;
        if(!fields.TryGetValue("anchor",out anchorValue))return null;
        string anchor=(anchorValue as string??"").Trim();
        if(anchor.Length<2 || anchor.Length>20 || !Regex.IsMatch(anchor,@"[\p{L}\p{N}]{2}") ||
            source.IndexOf(anchor,StringComparison.OrdinalIgnoreCase)<0 || line.IndexOf(anchor,StringComparison.OrdinalIgnoreCase)<0 ||
            !CanSurface(source) || Echoes(line,source))return null;
        return line;
    }
    internal string TopicContext(string cue=null)
    {
        bool all=cue==null || PetDialogueContext.GeneralRecall(cue);
        var matches=Topics.Where(t=>all || Related(t.Summary,cue)).ToArray();
        if(!TrackTopics || matches.Length==0)return "";
        return "\n你们还没聊完的话题（最近更新的在前；仅在有关时接着聊）：\n"+
            String.Join("\n",matches.Select(t=>"["+t.Id+"] "+t.Summary));
    }
    internal string ReadChatReply(string content)
    {
        int gesture;
        return ReadChatReply(content,out gesture,null);
    }
    internal string ReadChatReply(string content,out int gesture,string userText,bool saveTopics=true)
    {
        gesture=-1;
        string raw=content.Trim();
        if(raw.StartsWith("```json",StringComparison.OrdinalIgnoreCase) && raw.EndsWith("```",StringComparison.Ordinal))
            raw=raw.Substring(7,raw.Length-10).Trim();
        // Compatible endpoints can return normal prose even when asked for JSON.
        if(!raw.StartsWith("{",StringComparison.Ordinal))return content;
        Dictionary<string,object> envelope;
        try {envelope=json.Deserialize<Dictionary<string,object>>(raw);}
        catch(ArgumentException){throw new InvalidDataException("这条回复没有传完整，重发一次就能接着聊。");}
        catch(InvalidOperationException){throw new InvalidDataException("这条回复没有传完整，重发一次就能接着聊。");}
        object replyValue,updates;
        if(envelope==null || !envelope.TryGetValue("reply",out replyValue) || String.IsNullOrWhiteSpace(replyValue as string))
            throw new InvalidDataException("模型没有返回完整的聊天正文，可以再发一次。");
        string answer=((string)replyValue).Trim();
        object requestedGesture;
        if(envelope.TryGetValue("gesture",out requestedGesture)) gesture=ElymsPersona.ReplyGesture(requestedGesture as string);
        if(!saveTopics || !TrackTopics)return answer;
        bool changed=false;
        int nextId=journal.Topics.Select(t=>t.Id).DefaultIfEmpty(0).Max()+1;
        object detailValue,replyDetailValue;
        if(CanSurface(userText) && CanSurface(answer) && envelope.TryGetValue("memoryDetail",out detailValue)) {
            string detail=(detailValue as string??"").Trim();
            if(detail.Length>=4 && detail.Length<=90 && userText.Contains(detail) && CanSurface(detail) &&
                !Regex.IsMatch(detail,@"[\r\n]") && !journal.Topics.Any(t=>t.Summary==detail)) {
                envelope.TryGetValue("memoryReply",out replyDetailValue);
                string aside=(replyDetailValue as string??"").Trim();
                if(aside.Length>80 || !CanSurface(aside) || !answer.Contains(aside) || Regex.IsMatch(aside,@"[\r\n]"))aside=null;
                journal.Topics.Add(new Topic{Id=nextId++,Summary=detail,IsMoment=true,ReplyDetail=aside});
                if(Moments.Count()>16)journal.Topics.Remove(Moments.Last());
                changed=true;
            }
        }
        envelope.TryGetValue("topics",out updates);
        var topicUpdates=updates as System.Collections.IList;
        if(topicUpdates!=null)foreach(var change in topicUpdates.Cast<object>().Take(12)) {
            var fields=change as IDictionary<string,object>;
            object idValue,summaryValue;
            if(fields==null || !fields.TryGetValue("id",out idValue) || !(idValue is int) ||
                !fields.TryGetValue("summary",out summaryValue) || !(summaryValue is string))continue;
            int id=(int)idValue;
            string summary=Clean((string)summaryValue,280);
            if(id<0 || Sensitive.IsMatch((string)summaryValue))continue;
            var old=Topics.FirstOrDefault(t=>id==0?t.Summary==summary:t.Id==id);
            if(id!=0 && old==null)continue;
            if(old==null && summary.Length==0)continue;
            if(old!=null && summary==old.Summary)continue;
            if(old!=null)journal.Topics.Remove(old);
            if(summary.Length!=0) {
                journal.Topics.Add(new Topic{Id=old==null?nextId++:old.Id,Summary=summary});
                if(Topics.Count()>16)journal.Topics.Remove(Topics.Last());
            }
            changed=true;
        }
        if(changed){dirty=true;Save();}
        return answer;
    }
    private string Keep(string text,bool nickname)
    {
        if(unreadable)return Error;
        string note=Clean(text,180).Trim(' ','，',',','。','！','!');
        if(note.Length==0)return "想让我记住哪一句？";
        if(Sensitive.IsMatch(text))return "这句像是含有私密凭据，我把它留在这次对话里。";
        if(nickname){
            note=Clean(note,24);journal.Notes.RemoveAll(n=>n.StartsWith("称呼：",StringComparison.Ordinal)); note="称呼："+note;
        }
        if(!journal.Notes.Contains(note) && journal.Notes.Count>=MaxNotes)return "手记的便签写满了，去「陪伴手记」挑一条旧便签删掉，就能接着写。";
        journal.Notes.Remove(note);journal.Notes.Add(note);dirty=true;
        if(!Save())return Error;
        return nickname?"称呼已更新。":"便签已保存。";
    }
    private static string Duration(long ticks)
    {
        int sec=(int)TimeSpan.FromTicks(ticks).TotalSeconds;
        return sec<60?"不到 1 分钟":((int)Math.Round(sec/60.0)).ToString(CultureInfo.InvariantCulture)+" 分钟";
    }
    internal string VisitText(Visit v)
    {
        return v.LocalStart.ToString("MM-dd HH:mm")+"　"+v.Subject+"　("+Duration(v.End-v.Start)+")";
    }
    internal const string WorkQuestion="它今天脾气怎么样？";
    internal string WorkRemark(string path)
    {
        string key;
        if(!Recording || !committed || active==null || !allowed.TryGetValue(path,out key) || active.Key!=key ||
            active.End-active.Start<TimeSpan.FromMinutes(15).Ticks)return null;
        return "你和 "+active.App+" 相处好一会儿了。"+WorkQuestion;
    }
    private string Recap(string question)
    {
        if(unreadable)return Error;
        bool yesterday=question.Contains("昨天"),recent=Regex.IsMatch(question,"刚才|刚刚|上一件|上次");
        DateTime today=utc().ToLocalTime().Date,day=yesterday?today.AddDays(-1):today;
        var visits=Visits.Where(v=>recent || (v.LocalStart.Date==day)).ToList();
        if(visits.Count==0)return (yesterday?"昨天":recent?"最近":"今天")+"这页还空着。你在允许的应用里停一会儿，我就能记下一段。";
        if(recent)return "我最近记下的是 "+VisitText(visits[0])+"。这是窗口在前台的那段时间。";
        var main=visits.GroupBy(v=>v.App).OrderByDescending(g=>g.Sum(v=>v.End-v.Start)).Take(3)
            .Select(g=>g.Key+" "+Duration(g.Sum(v=>v.End-v.Start)));
        var lines=visits.Take(5).Reverse().Select(VisitText);
        return (yesterday?"昨天":"今天")+"我陪你时，记下的前台停留有"+String.Join("、",main)+"。给你翻翻最近几段：\n"+String.Join("\n",lines);
    }
    internal bool Reply(string input,out string reply,bool inferPreference=true,bool chatAvailable=false)
    {
        bool read;return TryJournalTurn(input,out reply,out read,inferPreference,chatAvailable);
    }
    internal bool TryJournalTurn(string input,out string reply,out bool readStoredData,bool inferPreference,bool chatAvailable)
    {
        readStoredData=false;reply=null;string q=input.Trim();
        var nick=Regex.Match(q,@"^(?:以后|请|你可以|你就|记住[，,：:\s]*)?(?:叫我|喊我|称呼我)[：:\s]*(.{1,24}?)[。！!~～]?$");
        if(nick.Success && !Regex.IsMatch(q,"[?？吗]$|什么|怎么称呼"))reply=Keep(nick.Groups[1].Value,true);
        else if(q.StartsWith("找手记：") || q.StartsWith("找手记:")) {
            readStoredData=true;
            string term=q.Substring(4).Trim();
            var found=term.Length==0?new string[0]:Visits.Where(v=>v.Subject.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)
                .Take(5).Select(VisitText).ToArray();
            reply=found.Length==0?"没有匹配的手记记录。":String.Join("\n",found);
        }
        else if(q.StartsWith("忘记：") || q.StartsWith("忘记:")) {
            string what=q.Substring(3).Trim();
            string found=Notes.FirstOrDefault(n=>n==what || n=="称呼："+what);
            if(found!=null)reply=Forget(found)?"好，这条便签已经擦掉了。":Error;
            else {
                var matches=journal.Topics.Where(t=>what.Length>0 && t.RecallText.IndexOf(what,StringComparison.OrdinalIgnoreCase)>=0).Take(2).ToArray();
                if(matches.Length==0 && what.Length!=0 && RemoveMatchingDialogue(what))reply=Save()?"已忘记近期对话中提到的那一轮。":Error;
                else reply=matches.Length==1?(Forget(matches[0])?"好，这个话题我放下了。":Error):
                    "你可以在「陪伴手记」里选中要忘记的那一条。";
            }
        }
        else if(Regex.IsMatch(q,@"^(?:请|帮我)?记住[：:，,\s]*(?![了吗])") && !Regex.IsMatch(q,"[?？吗]$")) {
            // Let the conversation resolve "这个" against the previous turn before saving a pending topic.
            if(chatAvailable && CanTrackTopics(q) && Regex.IsMatch(q,"没聊完|未完|接着[聊讲说]|(?:下次|回头|以后|待会|等会|回来|明天|晚点).{0,16}(?:聊|讲|说|选|定|讨论)"))return false;
            reply=Keep(Regex.Replace(q,@"^(?:请|帮我)?记住[：:，,\s]*",""),false);
        }
        else if(inferPreference && Regex.IsMatch(q,@"^我(?:最|比较|很)?(?:喜欢|不喜欢|偏爱|习惯).{1,60}[。！!]?$") && !Regex.IsMatch(q,@"[?？吗]|什么|哪些|哪种|但是|不过|怎么办|喜欢你[啦啊呀。！!]*$") &&
            !(chatAvailable && Regex.IsMatch(q,@"[，,；;。].*(?:推荐|比较|解释|帮我|请|分析|讲讲|为什么|怎么|你觉得)")))
            reply=Keep(q,false);
        else if(Regex.IsMatch(q,@"(叫我什么|怎么称呼我|我的昵称)")){
            readStoredData=true;reply=Nickname==null?"尚未设置称呼。":"已保存的称呼："+Nickname;
        }else if(Regex.IsMatch(q,@"(我的偏好|我(?:最)?喜欢什么|记得我(?:什么|的什么)|记住了什么|我的便签|你记得什么)")){
            readStoredData=true;reply=journal.Notes.Count==0?"尚无已保存的便签。":String.Join("\n",Notes.Take(8));
        }else if(IsActivityRecap(q)){
            readStoredData=true;reply=Recap(q);
        }
        return reply!=null;
    }
    private const string When=@"(?:今天|昨天|刚才|刚刚|最近|上次|刚)";
    internal static bool IsActivityRecap(string q)
    {
        return Regex.IsMatch(q, @"^(?:(?:你(?:还)?(?:记得|知道)|帮我(?:查查|看看)|告诉我)[，, ]*)?(?:"+
            @"(?:我"+When+"|"+When+@"我?)(?:在电脑上|在桌面上)?(?:都)?(?:在?[做干忙](?:了|过)?(?:什么|啥)|在干嘛|忙了多久|开了什么(?:应用|软件|程序)?|用(?:过|了|的)?(?:哪些|哪个|什么)(?:应用|软件|程序|窗口)?)"+
            @"|(?:帮我)?(?:回顾|回忆|总结)(?:一下)?(?:我(?:的)?)?(?:今天|昨天)(?:的(?:活动|工作|电脑使用情况))?"+
            @"|(?:今天|昨天)的(?:活动记录|手记|工作记录))(?:吗|呢|呀|啊)?[?？!！。\s]*$");
    }
    internal static bool RequestsActivityNotes(string q)
    {
        return Regex.IsMatch(q,@"^(?:曳尔沐[，, ]*)?(?:请|可以|能不能|你可以|你能不能|帮我|你帮我)*(?:根据|结合|参考|翻翻|查查|从|看一下|看看)(?:一下)?(?:我(?:的)?|你记的|最近的?|今天的?|昨天的?|刚才的?){0,3}(?:工作记录|活动记录|活动手记|前台记录|电脑使用记录|陪伴手记)");
    }
    private static int MatchScore(string candidate,string query)
    {
        int score=0;
        for(int i=1;i<query.Length;i++) {
            if(!Char.IsLetterOrDigit(query[i-1]) || !Char.IsLetterOrDigit(query[i]))continue;
            if(candidate.IndexOf(query.Substring(i-1,2),StringComparison.OrdinalIgnoreCase)>=0)score++;
        }
        return score;
    }
    internal string ModelContext(string question,bool includeVisits=false)
    {
        if(!Share)return "";
        string query=Clean(question,90);
        var matches=Notes.Select(n=>new {Text=n,Score=n.StartsWith("称呼：")?100:
            MatchScore(Regex.Replace(n,@"^我(?:最|比较|很)?(?:不喜欢|喜欢|偏爱|习惯)",""),query)});
        string notes=String.Join("；",matches.Where(n=>n.Score>0).OrderByDescending(n=>n.Score).Take(4).Select(n=>Clean(n.Text,100)));
        // The full journal stays searchable locally; bound work on the interactive send path.
        string visits=includeVisits?String.Join("；",Visits.Take(120).OrderByDescending(v=>MatchScore(v.Subject,query)).Take(3).Select(VisitText)):"";
        return (notes.Length==0?"":"\n用户亲口留的便签："+notes)+(visits.Length==0?"":"\n用户这次问到的活动手记："+visits);
    }
}
