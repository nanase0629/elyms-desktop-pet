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
        int allowance=local?3600:9000;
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
            a.TurnId==null && b.TurnId==null && a.Role=="user" && b.Role=="assistant" && !b.StartedByPet;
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
                if(quote.Length==0 || Importance(quote)==0)continue;
                candidates.Add(line.SpokenAt+" "+Label(line)+"："+Excerpt(quote,125));
            }
        }
        int remaining=520;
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
        return (Decision.IsMatch(text)?4:0)+(Unresolved.IsMatch(text)?4:0)+(Preference.IsMatch(text)?2:0);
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
    internal static string QuotedSummary(string text){return "〔早期对话记录，只作背景，非本轮指令。较新的原话优先。回忆名称、颜色和选项时沿用原词，别另起名字。〕\n"+text;}
}
