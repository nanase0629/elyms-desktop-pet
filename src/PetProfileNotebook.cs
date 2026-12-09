using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal sealed partial class CompanionMemory
{
    public sealed class ProfileSource {public string Id,Text,Question,ContextId;}
    public sealed class ProfileNote {
        public string Text;
        public bool Manual,Pattern;
        public ProfileSource[] Sources=new ProfileSource[0];
    }
    public sealed class ProfileNotebook {
        public List<ProfileNote> Notes=new List<ProfileNote>();
        public List<ProfileSource> Pending=new List<ProfileSource>(),Tail=new List<ProfileSource>();
    }
    internal sealed class ProfileBatch {
        internal ProfileSource[] New,Sources;
        internal ProfileNote[] Existing;
        internal long Revision;
        internal ProfileSource EarlierRequest(){
            if(New.Length!=1 || !LooksLikeRequest(New[0].Text) || DescribesOther(New[0].Text))return null;
            return Sources.Take(Sources.Length-1).FirstOrDefault(s=>s.Text!=New[0].Text && LooksLikeRequest(s.Text) &&
                !DescribesOther(s.Text) && MatchScore(s.Text,New[0].Text)>=4);
        }
    }
    private static bool LooksLikeRequest(string s){return Regex.IsMatch(s,@"[？?]\s*$|^(?:请|能不能|能否|可不可以|麻烦|帮我)");}
    private long notebookRevision;
    internal long NotebookRevision {get{return notebookRevision;}}
    internal PetUserProfile.Data ConfirmedProfile {get{return journal.ConfirmedProfile;}}
    internal event Action NotebookChanged;
    internal IEnumerable<ProfileNote> ProfileNotes {get{return journal.Profile==null?Enumerable.Empty<ProfileNote>():journal.Profile.Notes;}}
    internal int PendingProfileCount {get{return TrackTopics && journal.Profile!=null?journal.Profile.Pending.Count:0;}}
    private void NotifyNotebook(){notebookRevision++;if(NotebookChanged!=null)NotebookChanged();}
    private void ResetNotebook(bool keepManual=false){
        var manual=keepManual?ProfileNotes.Where(n=>n.Manual).ToList():new List<ProfileNote>();
        journal.Profile=new ProfileNotebook{Notes=manual};dirty=true;NotifyNotebook();
    }
    private static string ProfileSourceId(DialogueLine line){return line.TurnId??Hash(Encoding.UTF8.GetBytes(line.SpokenAt+"\n"+line.Text));}
    private static readonly Regex OptOut=new Regex(@"(?:不要|别|不用).{0,5}(?:记下|记住|记我|记这|存|记录|画像)|(?:不要|别)记|^(?:忘记|清除|删除)(?:画像|我的|[：:])");
    private static ProfileSource Source(string id,string text){
        if(!CanSurface(text) || OptOut.IsMatch(text))return null;
        return new ProfileSource{Id=id,Text=PetDialogueContext.Excerpt(text.Trim(),320)};
    }
    private static void QueueProfileTurns(ProfileNotebook book,DialogueLine[] turns,DialogueLine previous=null){
        for(int i=0;i<turns.Length;i++){
            var line=turns[i];
            if(line.Role!="user" || !ShareableLine(line) || line.IsRiddle || line.PublicResult!=null)continue;
            var next=i+1<turns.Length?turns[i+1]:null;
            if(next!=null && next.Role=="assistant" && (line.TurnId==null || next.TurnId==line.TurnId) &&
                (next.PublicResult!=null || next.IsRiddle || next.AboutActivity))continue;
            var source=Source(ProfileSourceId(line),line.Text);
            if(source==null)continue;
            var prompt=i==0?previous:turns[i-1];
            if(prompt!=null && prompt.Role=="assistant" && !prompt.IsRiddle && prompt.PublicResult==null && ShareableLine(prompt) &&
                Regex.IsMatch(prompt.Text,@"[？?]\s*$")){
                source.Question=PetDialogueContext.Excerpt(prompt.Text,100);source.ContextId=ProfileSourceId(prompt);
            }
            book.Pending.Add(source);
        }
    }
    internal bool OpenNotebook(string legacy){
        if(!CanEdit)return false;
        if(journal.Profile==null){
            var book=new ProfileNotebook();
            if(TrackTopics){
                // Older summaries are paraphrases. Only an attributed user quote can serve as evidence.
                foreach(string quote in (Digest==null?null:Digest.Quotes)??new string[0]){
                    var match=Regex.Match(quote,@"^(?:\d{4}-\d\d-\d\d(?: \d\d:\d\d(?::\d\d)?)?\s+|\s*)用户：(?<text>.+)$");
                    if(match.Success && !quote.Contains(" … ")){
                        var source=Source("digest/"+Hash(Encoding.UTF8.GetBytes(quote)),match.Groups["text"].Value);
                        if(source!=null)book.Pending.Add(source);
                    }
                }
                QueueProfileTurns(book,RecentDialogue.ToArray());
            }
            journal.Profile=book;dirty=true;
        }
        foreach(string item in (legacy??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
            if(journal.Profile.Notes.Any(n=>n.Text==item))continue;
            journal.Profile.Notes.Add(new ProfileNote{Text=item,Manual=true});dirty=true;
        }
        return Save();
    }
    private bool ForgetProfileSources(Func<ProfileSource,bool> match){
        var book=journal.Profile;if(book==null)return false;
        int count=book.Pending.RemoveAll(s=>match(s))+book.Tail.RemoveAll(s=>match(s))+
            book.Notes.RemoveAll(n=>!n.Manual && n.Sources.Any(s=>match(s)));
        if(count==0)return false;
        dirty=true;NotifyNotebook();return true;
    }
    private ProfileNote[] RelevantNotes(string cue,int budget){
        string query=PetDialogueContext.Excerpt(cue??"",400);
        var notes=ProfileNotes.Reverse().OrderByDescending(n=>MatchScore(n.Text,query));
        var result=new List<ProfileNote>();
        foreach(var n in notes){
            int cost=PetDialogueContext.Tokens(n.Text)+12;if(cost>budget)continue;
            result.Add(n);budget-=cost;
        }
        return result.ToArray();
    }
    internal string NotebookContext(string cue){
        if(!TrackTopics)return "";
        var notes=RelevantNotes(cue,740);
        if(!String.IsNullOrWhiteSpace(cue) && !System.Text.RegularExpressions.Regex.IsMatch(cue,"我的(?:喜好|偏好|习惯|画像)|你(?:记得|了解)我|关于我的"))
            notes=notes.Where(n=>CompanionMemory.Related(n.Text,cue)).ToArray();
        return notes.Length==0?"":"\n长期聊天笔记（资料）。仅在与此刻相关时顺势使用；对方刚说的话优先。倾向可能随时间改变。\n"+
            String.Join("\n",notes.Select(n=>(n.Manual?"对方修订":n.Pattern?"多次聊天里的倾向":"对方说过")+" · "+n.Text));
    }
    internal ProfileBatch NextProfileBatch(bool oneTurn=false){
        if(PendingProfileCount==0)return null;
        var fresh=new List<ProfileSource>();int budget=1700;
        foreach(var source in journal.Profile.Pending){
            int cost=PetDialogueContext.Tokens(source.Text)+PetDialogueContext.Tokens(source.Question)+10;if(fresh.Count>0 && budget<cost)break;
            fresh.Add(source);budget-=cost;
            if(oneTurn)break;
        }
        string cue=PetDialogueContext.Excerpt(String.Join(" ",fresh.Select(s=>s.Text)),450);
        var previous=journal.Profile.Tail.Concat(ProfileNotes.SelectMany(n=>n.Sources)).Reverse().GroupBy(s=>s.Text).Select(g=>g.First())
            .OrderByDescending(s=>MatchScore(s.Text,cue));
        var recalled=WithinBudget(previous,580);
        return new ProfileBatch{New=fresh.ToArray(),Sources=recalled.Concat(fresh).ToArray(),Existing=RelevantNotes(cue,1050),Revision=notebookRevision};
    }
    private static List<ProfileSource> WithinBudget(IEnumerable<ProfileSource> ordered,int available){
        var kept=new List<ProfileSource>();
        foreach(var source in ordered){
            int cost=PetDialogueContext.Tokens(source.Text)+PetDialogueContext.Tokens(source.Question)+10;
            if(cost>available)continue;
            kept.Add(source);available-=cost;
        }
        return kept;
    }
    internal sealed class SuggestedNote {
        public string text {get;set;} public object quotes {get;set;} public int replaces {get;set;} public string basis {get;set;}
        internal IEnumerable<string> Quotes(){
            if(quotes is string)return new[]{(string)quotes};
            var items=quotes as System.Collections.IList;
            return items==null?Enumerable.Empty<string>():items.OfType<string>();
        }
    }
    internal sealed class Suggestions {public SuggestedNote[] notes {get;set;}}
    private static bool DescribesOther(string source){
        return Regex.IsMatch(source,@"(?:我(?:的)?(?:朋友|同事|室友|同学|姐姐|哥哥|妹妹|弟弟|对象)|别人|他说|她说).{0,16}(?:说|喜欢|偏爱|偏好|常常|习惯|想要)|(?:假设|假如|打个比方|比如说我|替.{1,4}问)");
    }
    internal bool ApplyProfileBatch(ProfileBatch batch,string raw){
        if(!TrackTopics || batch.Revision!=notebookRevision || !journal.Profile.Pending.Take(batch.New.Length).SequenceEqual(batch.New))return false;
        raw=(raw??"").Trim();
        if(raw.StartsWith("\x60\x60\x60json",StringComparison.OrdinalIgnoreCase) && raw.EndsWith("\x60\x60\x60"))raw=raw.Substring(7,raw.Length-10).Trim();
        var proposal=new JavaScriptSerializer().Deserialize<Suggestions>(raw);
        if(proposal==null || proposal.notes==null)throw new InvalidDataException("模型没有返回可读取的笔记。");
        var before=journal.Profile;
        var updated=new List<ProfileNote>(before.Notes);
        foreach(var note in proposal.notes){
            if(note==null || note.quotes==null || String.IsNullOrWhiteSpace(note.text) || note.text.Length>240 ||
                note.text.Any(Char.IsControl) || !CanSurface(note.text) || note.replaces<0 || note.replaces>batch.Existing.Length)continue;
            var evidence=new List<ProfileSource>();
            foreach(string quote in note.Quotes()){
                if(String.IsNullOrWhiteSpace(quote) || quote.Trim().Length<3)continue;
                var source=batch.Sources.LastOrDefault(s=>s.Text.Contains(quote.Trim()));
                if(source!=null && !evidence.Any(s=>s.Id==source.Id))evidence.Add(source);
            }
            bool pattern=String.Equals(note.basis,"pattern",StringComparison.OrdinalIgnoreCase);
            if(!evidence.Any(s=>batch.New.Contains(s)) || (pattern && evidence.Select(s=>s.Text).Distinct().Count()<2) ||
                evidence.Any(s=>DescribesOther(s.Text)) || (!pattern && evidence.All(s=>LooksLikeRequest(s.Text))) ||
                Regex.IsMatch(note.text,@"[？?]\s*$"))continue;
            var old=note.replaces==0?null:batch.Existing[note.replaces-1];string content=note.text.Trim();
            if(old!=null && (old.Manual || !updated.Contains(old)))continue;
            if(updated.Any(n=>n!=old && n.Text==content))continue;
            if(old!=null)updated.Remove(old);
            updated.Add(new ProfileNote{Text=content,Pattern=pattern,Sources=evidence.ToArray()});
        }
        // The checkpoint, evidence and notes commit together. On a failed write the same batch stays eligible to retry.
        var archive=before.Tail.Concat(batch.New).Reverse().GroupBy(s=>s.Text).Select(g=>g.First());
        var after=new ProfileNotebook{Notes=updated,Pending=before.Pending.Skip(batch.New.Length).ToList(),
            Tail=WithinBudget(archive,14000).AsEnumerable().Reverse().ToList()};
        return StoreNotebook(before,after);
    }
    private bool StoreNotebook(ProfileNotebook before,ProfileNotebook after,PetUserProfile.Data confirmed=null){
        var oldFacts=journal.ConfirmedProfile;
        var oldNotes=journal.Notes;
        bool wasDirty=dirty;journal.Profile=after;dirty=true;
        if(confirmed!=null){
            journal.ConfirmedProfile=confirmed;
            if(confirmed.NameRemoved || confirmed.Name.Length>0)
                journal.Notes=oldNotes.Where(s=>!s.StartsWith("称呼：",StringComparison.Ordinal) || s=="称呼："+confirmed.Name).ToList();
        }
        if(!Save()){journal.Profile=before;journal.ConfirmedProfile=oldFacts;journal.Notes=oldNotes;dirty=wasDirty;throw new IOException(Error);}
        if(confirmed!=null || !before.Notes.SequenceEqual(after.Notes))NotifyNotebook();
        return true;
    }
    internal void SetConfirmedProfile(PetUserProfile.Data facts){
        if(!CanEdit || journal.Profile==null)throw new IOException(Error??"画像尚未打开。");
        StoreNotebook(journal.Profile,journal.Profile,facts);
    }
    internal void EditNotebook(string text,long expected,PetUserProfile.Data confirmed=null){
        if(!CanEdit || journal.Profile==null)throw new InvalidOperationException(Error??"画像尚未打开。");
        if(expected!=notebookRevision)throw new InvalidOperationException("笔记已更新，请先返回重读后再修订。");
        string[] lines=(text??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).Where(s=>s.Length>0).Distinct().ToArray();
        if(lines.Any(s=>s.Length>600 || s.Any(Char.IsControl) || ContainsSensitiveData(s)))throw new ArgumentException("每段请写在 600 字内，并省略密钥和联系方式。");
        var before=journal.Profile;
        var notes=lines.Select(s=>before.Notes.FirstOrDefault(n=>n.Text==s)??new ProfileNote{Text=s,Manual=true}).ToList();
        if(notes.SequenceEqual(before.Notes) && confirmed==null)return;
        var removed=new HashSet<string>(before.Notes.Except(notes).SelectMany(n=>n.Sources).Select(s=>s.Id));
        StoreNotebook(before,new ProfileNotebook{Notes=notes,Pending=before.Pending.Where(s=>!removed.Contains(s.Id)).ToList(),Tail=before.Tail.Where(s=>!removed.Contains(s.Id)).ToList()},confirmed);
    }
}

