using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Line=CompanionMemory.DialogueLine;
using Message=System.Collections.Generic.KeyValuePair<string,string>;

internal static class PetDialogueContext
{
    // This is the history allowance, after reserving space for instructions, tools and output.
    internal static int Budget(bool local,string input)
    {
        // The bundled local server admits 16,000 tokenizer input tokens. Leave
        // room for the persona, tool schemas, evidence and the current request.
        int allowance=local?8192:12288;
        return Math.Max(allowance/3,allowance-Tokens(input));
    }
    internal static int Tokens(string text)
    {
        return String.IsNullOrEmpty(text)?0:(Encoding.UTF8.GetByteCount(text)+1)/2;
    }
    private static int Cost(Line line){return 12+Tokens(line.Text)+Tokens(line.SpokenAt)+Tokens(line.PublicResult);}
    private static bool SameTurn(Line a,Line b)
    {
        return a.TurnId!=null && a.TurnId==b.TurnId ||
            a.Role=="user" && b.Role=="assistant" && !b.StartedByPet && (a.TurnId==null || b.TurnId==null);
    }
    // Leave a contiguous suffix of whole turns, including the latest exchange.
    internal static int Prefix(Line[] lines,string digest,int budget)
    {
        if(lines.Length==0 || lines.Sum(x=>(long)Cost(x))+Tokens(digest)<=budget)return 0;
        int start=lines.Length,remaining=budget/2;
        do {
            int group=start-1;
            while(group>0 && SameTurn(lines[group-1],lines[group]))group--;
            int cost=0;
            for(int i=group;i<start;i++)cost+=Cost(lines[i]);
            if(start!=lines.Length && cost>remaining)break;
            remaining-=cost;start=group;
        }while(start>0 && remaining>0);
        return start;
    }
    internal static Line[] ArchiveSuffix(IEnumerable<Line> previous,Line[] prefix){
        var lines=previous.Concat(prefix).ToArray();
        int start=lines.Length,remaining=98304;
        while(start>0){
            int first=start-1;
            while(first>0 && SameTurn(lines[first-1],lines[first]))first--;
            int cost=0;for(int i=first;i<start;i++)cost+=Cost(lines[i]);
            if(cost>remaining)break;
            remaining-=cost;start=first;
        }
        return lines.Skip(start).ToArray();
    }
    internal static string ArchivedRecall(IEnumerable<Line> archive,string cue,int budget){
        if(String.IsNullOrWhiteSpace(cue) || (!RecallRequest(cue) && (Continues(cue) || cue.Length<4)))return null;
        string query=Regex.Replace(Excerpt(cue,420),@"还记得|你记得|你知道|我说过|我提过|我们|之前|上次|刚才|那个|叫什么|是什么|什么|[\p{P}\s]","");
        if(query.Length<2)return null;
        var terms=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int i=1;i<query.Length;i++)terms.Add(query.Substring(i-1,2));
        // Rank on original user text only. An assistant's guess or a quoted
        // tool result must not independently establish a user's interest.
        var ranked=archive.Where(x=>x.Role=="user" && !x.AboutActivity && CompanionMemory.CanSurface(x.Text))
            .Select(x=>new{Line=x,Score=terms.Count(t=>x.Text.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0)})
            .Where(x=>x.Score>=Math.Min(terms.Count,2)).Reverse().OrderByDescending(x=>x.Score);
        var result=new List<string>();
        foreach(var match in ranked){
            string row=match.Line.SpokenAt+" 用户："+Excerpt(match.Line.Text,Math.Min(350,budget/2));
            int cost=Tokens(row)+4;
            if(cost>budget)break;
            result.Add(row);budget-=cost;
            if(budget<60)break;
        }
        return result.Count==0?null:"从较早记录检索到的原话：\n"+String.Join("\n",result);
    }
    internal static string SessionBridge(IEnumerable<Line> archive,Line[] current,string input,DateTime now,int budget){
        if(!Continues(input) || RecallRequest(input))return null;
        // A checkpoint can fall halfway through the same live discussion. Carry
        // its user-supplied subject across even for references like "让我看看".
        var sources=new List<string>();
        var active=new HashSet<Line>(current);
        int remaining=budget;
        DateTime next=now;
        foreach(var line in current.Reverse().Concat(archive.Reverse())){
            if(line.Role!="user")continue;
            DateTime at;
            if(!DateTime.TryParseExact(line.SpokenAt,"yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,out at) || next-at>TimeSpan.FromMinutes(45))break;
            next=at;
            if(Regex.IsMatch(line.Text,@"换个话题|换一个话题|先不聊这个|说点别的"))break;
            if(active.Contains(line) || Continues(line.Text) || !CompanionMemory.CanSurface(line.Text))continue;
            string quote=Excerpt(line.Text,Math.Min(120,remaining));
            sources.Add(quote);remaining-=Tokens(quote)+2;
            if(remaining<20)break;
        }
        if(sources.Count==0)return null;
        sources.Reverse();
        return "这次交谈前段对方刚说过（按先后）：\n"+Excerpt(String.Join("\n",sources.Distinct()),budget);
    }
    private static int SafeCut(string text,int index)
    {
        return index>0 && index<text.Length && Char.IsLowSurrogate(text[index])?index-1:index;
    }
    // Fit a very large quote without discarding its conclusion or splitting an emoji.
    internal static string Excerpt(string text,int budget)
    {
        if(Tokens(text)<=budget)return text;
        const string gap=" … ";
        int low=0,high=text.Length;
        while(low<high){
            int length=low+(high-low+1)/2;
            int head=SafeCut(text,(length+1)/2),tail=SafeCut(text,text.Length-length/2);
            int bytes=Encoding.UTF8.GetByteCount(text.Substring(0,head))+Encoding.UTF8.GetByteCount(text.Substring(tail))+Encoding.UTF8.GetByteCount(gap);
            if(bytes<=budget*2)low=length;else high=length-1;
        }
        return text.Substring(0,SafeCut(text,(low+1)/2))+gap+text.Substring(SafeCut(text,text.Length-low/2));
    }
    internal static string Label(Line line)
    {
        return line.Role=="user"?"用户":line.StartedByPet?"曳尔沐主动说":"曳尔沐回复";
    }
    internal static bool RecallRequest(string text)
    {
        return Regex.IsMatch(text??"", @"还记得|你记得|上次.{0,12}(?:聊|说|约|选)|之前.{0,12}(?:聊|说|提|选)|刚(?:才|刚).{0,9}(?:说|问|要|让|请|定|提|叫|约|选|安排)|刚才你|你刚才|没聊完|接着上次|接着(?:说|讲)|继续(?:上回|上次)|之前那个|原来叫|当时.{0,8}(?:叫|选|约)");
    }
    internal static bool GeneralRecall(string cue){
        return Regex.IsMatch((cue??"").Trim(),@"^(?:(?:你)?还?记得)?(?:我们|咱们|曳尔沐|她|你|我)?(?:上次|之前|刚才|刚刚|当时)(?:我们|咱们|曳尔沐|她|你|我)?(?:都)?(?:聊|讨论|说|提|约)(?:过|了|到|的)?(?:哪些|什么|啥|哪里|哪了)(?:话题|事|内容)?(?:来着|吗|呀|呢)?[?？。]*$|^(?:我们|还有)?(?:哪些|有什么)?(?:还)?没聊完的(?:话题|事)(?:有哪些|吗)?[?？。]*$");
    }
    internal static bool Continues(string text){
        return Regex.IsMatch((text??"").Trim(),@"^(?:[？！?！\s]*(?:那|这|它|然后|再|接着|继续|怎么|为什么|放在|放哪|在哪|换成|我选|好[啊呀的吧]?|可以|行|对[啊呀的]?|是[的啊呀]?|不是|别|不用|谢谢|你刚|你说的|你在说)|.{0,10}(?:呢|那个|那盏|那份|那门|刚才|上次))") || ElymsPersona.CorrectingAssumption(text);
    }
    internal static bool AsksAboutUser(string text){
        return !String.IsNullOrEmpty(text) && Regex.IsMatch(text,@"(?:你(?:还)?(?:记不记得|记得|知道|了解)|猜猜|能看出|看得出).{0,6}我|我(?:平时|上次|之前|最近|最|现在|通常|一般|的).{0,14}(?:喜欢|讨厌|习惯|专业|家乡|住|说过|在学|在做).{0,8}(?:什么|啥|哪|吗)|我(?:最)?(?:喜欢|偏爱|讨厌|习惯).{0,3}(?:什么|啥|哪)");
    }
    private static readonly Regex contentRequest=new Regex(@"(?:发|贴|讲|写|给|说|看|分享|整理|列出|总结|展开|来).{0,18}(?:笔记|提纲|大纲|清单|例子|示例|要点|步骤|范文|练习题|解法|教程)|(?:笔记|提纲|例子|清单|要点|步骤|范文).{0,8}(?:发|贴|看看|给我|怎么写)");
    private static readonly Regex acceptOffer=new Regex(@"^[\s，,。]*(?:好[啊呀的吧]?|行[啊呀吧]?|可以|嗯嗯?|来吧|看看|给我看|让我看|发来|继续|那你|展开|说来听听)[^?？]{0,18}[。！!~～\s]*$");
    private static readonly Regex simpleMaterial=new Regex(@"^(?:请|能不能|发|把|给我|给|贴|分享|写|来|举|整理|一下|一份|一个|你的|那份|刚才的|个|点)+(?<kind>笔记|提纲|清单|例子|示例|要点|步骤|练习题)(?:发给我|过来|给我|来|看看|看一下|一下|吧|吗|呀|[，。？?！!\s])*$");
    internal static string MaterialKind(string request){return simpleMaterial.Match(request).Groups["kind"].Value;}
    internal static string RequestedText(string input,Message[] history){
        if(Regex.IsMatch(input,@"打开|读取|附件|文件路径|硬盘|截图|定时|提醒|天气|取消|不用|不想|不要|别发"))return null;
        if(contentRequest.IsMatch(input))return input;
        if(!acceptOffer.IsMatch(input))return null;
        var last=history.LastOrDefault(m=>m.Key=="assistant").Value;
        var prior=history.LastOrDefault(m=>m.Key=="user").Value;
        if(last!=null && last.Length>180 && Regex.IsMatch(input.Trim(),@"^(?:好[的啊]?|嗯嗯?|行|可以|收到)[。！!~～]*$"))return null;
        if(prior!=null && !prior.StartsWith("〔") && contentRequest.IsMatch(prior))return prior;
        if(last==null || last.StartsWith("〔"))return null;
        return contentRequest.IsMatch(last) && Regex.IsMatch(last,"要不要|想不想|要看|给你|我可以|我来|可以给|一起看|举个")?Excerpt(last,180):null;
    }
    // Keep complete matching turns. Adjacency helps resolve references like
    // "放在哪里", but similarity to something the assistant invented is not evidence.
    internal static Line[] ForTurn(Line[] lines,string input,int budget=8192,DateTime? at=null,bool keepRecent=true){
        if(String.IsNullOrWhiteSpace(input))return ConversationFor(lines,null).ToArray();
        var keep=new bool[lines.Length];
        int lastUser=Array.FindLastIndex(lines,x=>x.Role=="user");
        bool continuation=Continues(input) || RecallRequest(input) || (lines.Length>0 && input.Length<=12 &&
            !input.StartsWith("我") && Regex.IsMatch(lines[lines.Length-1].Text,@"[？?]\s*$"));
        // The active exchange is working memory, not a search result. Walk the
        // sequence backwards in whole turns; old calls and unsolicited remarks
        // do not advance the user's session clock.
        DateTime boundary=at??DateTime.Now;
        int remaining=keepRecent?budget:0;
        for(int end=lines.Length;end>0 && remaining>0;){
            int first=end-1;
            while(first>0 && SameTurn(lines[first-1],lines[first]))first--;
            if(lines[first].Role=="user"){
                DateTime when;
                if(DateTime.TryParseExact(lines[first].SpokenAt,"yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None,out when)){
                    bool resume=first==lastUser && boundary-when<=TimeSpan.FromHours(36) &&
                        Regex.IsMatch(input,@"接着|继续|让我看看|发来看看|把那份|刚才那|上次那");
                    if(boundary-when>TimeSpan.FromMinutes(45) && !resume)break;
                    boundary=when;
                }
                int cost=0;for(int i=first;i<end;i++)cost+=Cost(lines[i]);
                if(cost>remaining && first!=lastUser)break;
                for(int i=first;i<end;i++)keep[i]=true;
                remaining-=cost;
            }
            end=first;
        }
        for(int i=0;i<lines.Length;i++){
            var line=lines[i];
            if(line.Role!="user")continue;
            bool match=CompanionMemory.Related(line.Text,input);
            if(!match && !(continuation && i==lastUser))continue;
            keep[i]=true;
            if(i+1<lines.Length && lines[i+1].Role=="assistant" && !lines[i+1].StartedByPet)keep[i+1]=true;
            if(i>0 && lines[i-1].StartedByPet && (Continues(line.Text) || line.Text.Length<=8))keep[i-1]=true;
        }
        if(lines.Length>0 && lines[lines.Length-1].StartedByPet &&
            (continuation || input.Trim().Length<=8 || CompanionMemory.Related(lines[lines.Length-1].Text,input)))keep[lines.Length-1]=true;
        if(lines.Length>0 && lines[lines.Length-1].Role=="assistant" && ElymsPersona.CorrectingAssumption(input,lines[lines.Length-1].Text))keep[lines.Length-1]=true;
        if(continuation && lastUser>0 && Continues(lines[lastUser].Text)){
            int prior=Array.FindLastIndex(lines,lastUser-1,x=>x.Role=="user");
            if(prior>=0){keep[prior]=true;if(prior+1<lastUser && lines[prior+1].Role=="assistant")keep[prior+1]=true;}
        }
        for(int i=0;i<lines.Length;i++){
            var line=lines[i];
            if(!keep[i] || line.Role!="assistant" || !String.IsNullOrEmpty(line.PublicResult) || line.AnsweredFromActivityEvidence)continue;
            // A previous answer to an activity question has no provenance in older
            // journals. The user's question survives, but that answer cannot supply facts.
            if(AsksAboutUser(input) || (i>0 && lines[i-1].Role=="user" && PetActivityContext.SubjectOf(lines[i-1].Text)!=null))keep[i]=false;
        }
        return ConversationFor(lines.Where((x,i)=>keep[i]).ToArray(),input).ToArray();
    }
    internal static Line[] ForInitiative(Line[] lines,string cue){
        // Proactive remarks have no implicit reply target. Anchor retrieval to an
        // actual user utterance, otherwise the pet's last monologue seeds the next.
        var anchor=lines.LastOrDefault(x=>x.Role=="user" && CompanionMemory.Related(x.Text,cue));
        if(anchor==null)anchor=lines.LastOrDefault(x=>x.Role=="user" && !Continues(x.Text) && PetActivityContext.SubjectOf(x.Text)==null);
        if(anchor==null)return new Line[0];
        return ForTurn(lines,anchor.Text,keepRecent:false).Where(x=>x.Role=="user" || (!x.StartedByPet && !String.IsNullOrEmpty(x.PublicResult))).ToArray();
    }
    // A run of unsolicited remarks is not a conversation between two people.
    // Keep the remark a person responds to, including short choices and pronouns.
    internal static IEnumerable<Line> ConversationFor(Line[] lines,string current)
    {
        for(int i=0;i<lines.Length;i++){
            var line=lines[i];
            if(!line.StartedByPet){
                // The next user turn explicitly corrects a personal assumption.
                // Retain the user's words without replaying the mistake as fact.
                if(line.Role=="assistant" && i+1<lines.Length && lines[i+1].Role=="user" &&
                    ElymsPersona.CorrectingAssumption(lines[i+1].Text,line.Text) && !RecallRequest(current))continue;
                yield return line;continue;
            }
            var next=i+1<lines.Length?lines[i+1]:null;
            string response=next==null?current:next.Role=="user"?next.Text:null;
            if(!String.IsNullOrWhiteSpace(response) && (response.Trim().Length<=8 ||
                Regex.IsMatch(response,@"你刚|刚才|你说|那(?:个|件|条)|为什么|怎么会|什么意思|听起来|接着|然后|我选") ||
                CompanionMemory.Related(line.Text,response)))yield return line;
        }
    }
    internal static string RecallFor(CompanionMemory.DialogueDigest digest,string cue,bool proactive)
    {
        if(digest==null)return null;
        if(!proactive && ElymsPersona.CorrectingAssumption(cue))return null;
        var backed=(digest.Quotes??new string[0]).Where(q=>q.Contains(" 用户：")).ToArray();
        if(!proactive && RecallRequest(cue)){
            bool general=GeneralRecall(cue);
            var relevantQuotes=(digest.Quotes??new string[0]).Where(q=>CompanionMemory.Related(q,cue)).ToArray();
            if(backed.Length!=0){
                if(relevantQuotes.Length==0 && !general)return null;
                var selected=relevantQuotes.Length==0?backed:relevantQuotes;
                if(AsksAboutUser(cue))selected=selected.Where(q=>q.Contains(" 用户：")).ToArray();
                var notes=String.IsNullOrEmpty(digest.Text)?new string[0]:Regex.Split(digest.Text,@"(?<=[。！？])|[\r\n]+")
                    .Where(s=>s.Length>0 && CompanionMemory.Related(s,cue) && selected.Any(q=>q.Contains(" 用户：") && CompanionMemory.Related(q,s))).ToArray();
                return CompanionMemory.DialogueDigest.WithQuotes(String.Join("\n",notes),selected);
            }
            if(AsksAboutUser(cue))return null;
            if(general && relevantQuotes.Length==0)relevantQuotes=digest.Quotes??new string[0];
            if(relevantQuotes.Length!=0)return "只找到曳尔沐当时说过的话，用户未确认：\n"+String.Join("\n",relevantQuotes);
            return general && digest.Text!=null?"较早的摘要，缺少原话可供核对：\n"+digest.Text:null;
        }
        if(proactive)return String.Join("\n",backed.Where(q=>CompanionMemory.Related(q,cue)));
        var relevant=backed.Where(q=>CompanionMemory.Related(q,cue)).ToList();
        // Match individual summary sentences, so a real match cannot retrieve an
        // entire unrelated story. User corrections take precedence over old notes.
        return relevant.Count==0?null:String.Join("\n",relevant);
    }
    private static readonly Regex Decision=new Regex("叫[作做]?|取名|名字|我选|我定|决定|确定|改成|改为|纠正|说错|其实是|已经|记住");
    private static readonly Regex Unresolved=new Regex("还没|未定|没选|没定|待定|没决定|二选一|还是|下一步");
    private static readonly Regex Preference=new Regex("喜欢|不喜欢|偏爱|想要|我想|我投|打算|我们约|答应|约好|提议");
    internal static string[] Evidence(IEnumerable<string> previous,IEnumerable<Line> lines)
    {
        // Keep evidence within a text budget. Preserve who actually said each quote.
        var candidates=new List<string>(previous??Enumerable.Empty<string>());
        foreach(var line in lines){
            foreach(string part in Regex.Split(line.Text,@"(?<=[。！？!?；;])|[\r\n]+")){
                string quote=part.Trim();
                if(quote.Length==0 || (Importance(quote)==0 && !(line.Role=="user" && PetActivityContext.MentionsActivity(quote))))continue;
                candidates.Add(line.SpokenAt+" "+Label(line)+"："+Excerpt(quote,125));
            }
        }
        int remaining=1600;
        var selected=new List<int>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(int i in Enumerable.Range(0,candidates.Count).OrderByDescending(n=>Importance(candidates[n])).ThenByDescending(n=>n)){
            string text=candidates[i];
            int label=text.IndexOf(' ');
            string identity=label<0?text:text.Substring(Math.Min(text.Length,label+1));
            int cost=Tokens(text)+2;
            if(cost>remaining || !seen.Add(identity))continue;
            selected.Add(i);remaining-=cost;
        }
        selected.Sort();return selected.Select(i=>candidates[i]).ToArray();
    }
    private static int Importance(string text)
    {
        int user=text.IndexOf(" 用户：",StringComparison.Ordinal);
        return (Decision.IsMatch(text)?4:0)+(Unresolved.IsMatch(text)?4:0)+(Preference.IsMatch(text)?2:0)+
            (user>=0 && PetActivityContext.MentionsActivity(text.Substring(user+4))?4:0);
    }
    internal static IEnumerable<string> Batches(IEnumerable<Line> lines,int budget)
    {
        var batch=new StringBuilder();
        int used=0;
        foreach(var line in lines){
            string label=line.SpokenAt+" "+Label(line)+"：";
            string row=line.Text+(String.IsNullOrEmpty(line.PublicResult)?"":"\n当时的公开工具回执："+line.PublicResult);
            for(int pos=0;pos<row.Length;){
                // Two UTF-16 units per token is the longest possible ASCII run.
                int take=SafeCut(row,Math.Min(row.Length,pos+budget*2))-pos;
                while(Tokens(row.Substring(pos,take))+Tokens(label)+4>budget)
                    take=SafeCut(row,pos+(take+1)/2)-pos;
                string part=label+row.Substring(pos,take)+"\n";
                int cost=Tokens(part);
                if(used+cost>budget && batch.Length>0){yield return batch.ToString();batch.Clear();used=0;}
                batch.Append(part);used+=cost;pos+=take;
            }
        }
        if(batch.Length>0)yield return batch.ToString();
    }
    // Also used before a successful checkpoint, or for session-only conversations.
    internal static Message[] Project(Line[] lines,string digest,int budget,Func<Line,Message> format)
    {
        var messages=new List<Message>();
        int cut=Prefix(lines,digest,budget);
        if(!String.IsNullOrEmpty(digest))messages.Add(new Message("summary",Excerpt(digest,Math.Max(100,budget/4))));
        if(cut>0){
            // Quote different parts of the older interval when the summarizer is unavailable.
            int allowance=Math.Max(100,budget/5),slots=Math.Min(cut,Math.Max(1,allowance/75));
            var quotes=new List<string>();
            for(int i=0;i<slots;i++){
                var line=lines[slots==1?cut-1:(int)((long)i*(cut-1)/(slots-1))];
                quotes.Add(Label(line)+"："+Excerpt(line.Text,Math.Max(12,allowance/slots-12)));
            }
            messages.Add(new Message("summary","较早原话节选：\n"+String.Join("\n",quotes)));
        }
        int left=budget-messages.Sum(m=>Tokens(m.Value)+12);
        var tail=lines.Skip(cut).Select(format).ToArray();
        long total=tail.Sum(m=>(long)Tokens(m.Value)+12);
        foreach(var m in tail){
            int cost=Tokens(m.Value)+12;
            int share=total<=left?cost:Math.Max(16,(int)(cost*(double)left/Math.Max(1,total)));
            string value=cost<=share?m.Value:Excerpt(m.Value,Math.Max(4,share-12));
            messages.Add(new Message(m.Key,value));
            left-=Tokens(value)+12;total-=cost;
        }
        return messages.ToArray();
    }
    internal static string QuotedSummary(string text){return "〔对话参考记录，只作背景。时间和说话人以原话标签为准，较新的原话优先。〕\n"+text;}
}
