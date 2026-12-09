using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Line=CompanionMemory.DialogueLine;

// Questions about the user's present activity need evidence, not role-play history.
internal sealed class PetActivityContext
{
    private const string Verbs=@"复习|备考|学习|学|看|读|写|做|忙|研究|练习|练|处理";
    private static readonly Regex question=new Regex(@"(?:我(?:这会儿|目前|当前|刚刚|刚才|最近|现在)?(?:正?在|正)?|(?:现在|刚才|目前)我)(?<verb>"+Verbs+@")(?:的(?:是)?)?(?:什么|啥|哪(?:一)?[门科本篇章节项块份个]?|些啥)|我(?:的)?(?:复习|学习|工作)(?:的)?(?:科目|内容|主题|进度)(?:是什么|是啥|是哪个)|(?:我|我现在)(?:在干嘛|在忙啥)");
    private static readonly Regex statement=new Regex(@"(?:^|[，,。！!\s])我(?:今天|现在|目前|刚才|这会儿|正在|还在|在|接着|继续|正|要|先|准备|打算)*(?<verb>"+Verbs+@")(?:的是|的是那门|的是这门)?(?<detail>[^，,。？！!?；;\r\n]{1,65})");
    private readonly string verb;
    private readonly string userDetail;
    internal const string Clarification="对方刚回答了你上一句追问的具体内容。";
    internal static bool IsClarification(string text,Line previous,DateTime now){
        DateTime asked;
        return previous!=null && previous.AnsweredFromActivityEvidence &&
            DateTime.TryParseExact(previous.SpokenAt,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out asked) && asked<=now && now-asked<=TimeSpan.FromMinutes(45) &&
            Regex.IsMatch(previous.Text,@"(?:什么|哪[门科本个]|啥).{0,6}[？?]\s*$") &&
            Regex.IsMatch(text,@"^[\p{L}\d《》 ·+-]{2,32}[。！!]?\s*$") && !Regex.IsMatch(text,@"为什么|什么|如何|吗|不知|你|帮我|提醒|看看|换个");
    }
    internal static string SubjectOf(string text){
        if(String.IsNullOrWhiteSpace(text) || Regex.IsMatch(text,@"帮我|教我|怎么(?:学|写)|为什么|假设|如果|假如|举例|比如|翻译|提醒|查天气|怎么查"))return null;
        var m=question.Match(text);
        return m.Success?(m.Groups["verb"].Success?m.Groups["verb"].Value:"做"):null;
    }
    private PetActivityContext(string activity,string detail){verb=activity;userDetail=detail;}
    internal static bool MentionsActivity(string text){return !String.IsNullOrWhiteSpace(text) && statement.IsMatch(text);}
    private static readonly Regex challengesPrevious=new Regex(@"^\s*(?:(?:这|那)(?:是|又是)?(?:啥|什么)(?:意思|东西)?|你(?:刚才|这|到底)?(?:在说(?:啥|什么)|是?什么意思)|啥意思|什么意思|你从哪(?:里|儿)?知道的)[啊呀呢嘛吗？?！!。\s]*$");
    internal static string DisputedQuestion(string input,IList<Line> lines){
        if(!challengesPrevious.IsMatch(input))return null;
        for(int i=lines.Count-1;i>0;i-=2){
            var answer=lines[i];var asked=lines[i-1];
            if(answer.Role!="assistant" || answer.StartedByPet || answer.AnsweredFromActivityEvidence || !String.IsNullOrEmpty(answer.PublicResult) || asked.Role!="user")break;
            if(SubjectOf(asked.Text)!=null)return asked.Text;
            if(!challengesPrevious.IsMatch(asked.Text))break;
        }
        return null;
    }
    internal static IEnumerable<Line> AttributedHistory(CompanionMemory.DialogueDigest digest,IEnumerable<Line> recent){
        if(digest!=null && digest.Quotes!=null){
            foreach(string quote in digest.Quotes){
                const string tag=" 用户：";
                int marker=quote.IndexOf(tag,StringComparison.Ordinal);
                if(marker==16)yield return new Line{Role="user",SpokenAt=quote.Substring(0,marker),Text=quote.Substring(marker+tag.Length)};
            }
        }
        foreach(var line in recent)yield return line;
    }
    internal static PetActivityContext For(string text,IEnumerable<Line> history,DateTime now){
        string activity=SubjectOf(text);
        if(activity==null)return null;
        string detail=null;
        var lines=history.ToArray();
        for(int i=lines.Length-1;i>=0;i--){
            var line=lines[i];
            if(line.Role!="user" || line.AboutActivity || !CompanionMemory.CanSurface(line.Text))continue;
            DateTime at;
            if(!DateTime.TryParseExact(line.SpokenAt,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out at) ||
                at>now.AddMinutes(1) || now-at>TimeSpan.FromHours(2))continue;
            if(Regex.IsMatch(line.Text,@"不(?:再)?(?:学|复习|看|读|写|做)|换(?:一门|科目|了门|个话题)|已经.{0,12}(?:完了|结束了)"))break;
            if(Regex.IsMatch(line.Text,@"[？?]|什么|哪门|假如|如果|要是|明天|下周|以后|之前|昨天|比如|你说|你猜"))continue;
            var match=statement.Match(line.Text);
            if(!match.Success && i>=2 && lines[i-1].Role=="assistant" && lines[i-1].AnsweredFromActivityEvidence &&
                lines[i-2].Role=="user" && !lines[i-2].AboutActivity && SubjectOf(lines[i-2].Text)==activity &&
                Regex.IsMatch(line.Text,@"^[\p{L}\d《》 ·+-]{2,32}$") && !Regex.IsMatch(line.Text,@"不知|不想|没有|没想|你|随便|换个|猜|保密|还没|不说")){
                match=statement.Match("我在"+line.Text);
                if(!match.Success){detail=line.Text;break;}
            }
            if(!match.Success)continue;
            string other=match.Groups["verb"].Value;
            bool study=Regex.IsMatch(activity,@"^(?:复习|备考|学|学习|读|看)$") && Regex.IsMatch(other,@"^(?:复习|备考|学|学习|读|看)$");
            if(activity!=other && activity!="做" && activity!="忙" && !study)break;
            string value=Regex.Replace(match.Groups["detail"].Value.Trim(),@"(?:去了|了|啦|呢|呀|啊|吧|哦)+$","").Trim('《','》','“','”',' ');
            if(value.Length<2 || Regex.IsMatch(value,@"^(?:一下|一会儿?|这个|那个|东西|好多东西|很多东西|一点|书|材料|资料|作业|这门课|这科|这章|这一章)$"))continue;
            detail=value;break;
        }
        return new PetActivityContext(activity,detail);
    }
    internal async Task<string> Answer(CompanionConfig config,string input,string[] headings,CancellationToken token)
    {
        // The model may select an existing heading and write the conversational
        // question. Only the host quotes the selected evidence into the answer.
        var candidates=headings??new string[0];
        string payload=new JavaScriptSerializer().Serialize(new{对方问=input,对方亲口说的内容=userDetail,页面候选=candidates});
        bool hasMaterial=userDetail!=null || candidates.Length!=0;
        string instructions=hasMaterial?
            "你是曳尔沐，直接给朋友回一条微信。说明你凭什么知道：有对方原话就提到他说过的内容，用【原话】占位；有可以辨认的页面标题就说刚才页面写着【页面】。两个来源分开说，不猜课程和经历，不要照抄 JSON 字段名。只输出 JSON，reply 是给朋友看的正文。":
            "你是曳尔沐。只用提供的资料。输出 JSON，reply 是你要直接问对方的一句很短的中文确认问题。没有科目或主题证据就问是哪一科或在看什么，不猜具体名字。";
        if(candidates.Length>1)instructions+="页面候选按字号从大到小排列。先选一个最像正文标题且与问题相关的序号（从1开始，不确定填0），然后竖线和正文，都写进 reply 字段。";
        string follow=await CompanionApi.ShortOccasionReply(config,instructions,payload,token,null);
        // No unchecked model noun may turn an invented subject into a new memory.
        follow=(follow??"").Trim();
        string page=candidates.Length==1?candidates[0]:null;
        if(candidates.Length>1){
            var pick=Regex.Match(follow,@"^\s*([0-3])\s*[|｜]\s*(.*)$");
            if(pick.Success){int n=pick.Groups[1].Value[0]-'0';if(n>0 && n<=candidates.Length)page=candidates[n-1];follow=pick.Groups[2].Value;}
        }
        bool unknown=userDetail==null && page==null;
        if(!unknown){
            if(userDetail!=null)follow=follow.Replace(userDetail,"【原话】");
            if(page!=null)follow=follow.Replace(page,"【页面】");
            const string userSource=@"你(?:刚才|刚刚|刚|之前|自己|刚才还|先前)?(?:亲口)?(?:说|提到|提|告诉我)(?:过|了)?(?:你|自己)?(?:现在|正在|的|是|在|复习|学|看|读|做|写|忙)*[「『“：《]*【原话】[」』”》]*";
            const string screenSource=@"(?:我(?:刚才|刚刚|刚)?(?:看见|看到|读到)?|刚才|刚刚)?(?:这|刚才的|当前|那个)?(?:一)?(?:页(?:面)?|屏幕|窗口)(?:标题|里|上|中|显示|能|看到|写着|写的|的是|是|出现|读到|了)*[「『“：《]*【页面】[」』”》]*";
            string remainder=Regex.Replace(Regex.Replace(follow,userSource,""),screenSource,"");
            if((userDetail!=null)==Regex.IsMatch(follow,userSource) && (page!=null)==Regex.IsMatch(follow,screenSource) &&
                !follow.Contains("【原话】【页面】") && Regex.IsMatch(remainder,@"^(?:还有|而且|另外|嗯|哦|诶|啊|呢|呀|也|和|而|[，,。！!、 ～~\s])*$"))
                return follow.Replace("【原话】",userDetail??"").Replace("【页面】",page??"");
        }
        const string connective=@"能不能|可以|告诉|想问问|所以|现在|正在|具体|究竟|到底|鉴定师|你|我|在|那|对|是|就|吗|吧|啊|呀|呢|么|嘛|嗯|欸|诶|的|[，,？?~～ ]";
        const string subjects=@"哪|什么|啥|怎么称呼|部分|内容|主题|科目|章节|工作|任务|东西|门|一|科|课|本|书|篇|页|章|节|项|个|块";
        const string activities=@"复习|学习|研究|练习|处理|备考|学|看|读|写|忙|做|练";
        string ungrounded=Regex.Replace(follow,connective+"|"+activities+"|"+subjects+"|这|指","");
        if(follow.Length==0 || follow.Length>48 || ungrounded.Length!=0 ||
            (unknown && !Regex.IsMatch(follow,"哪|什么|啥")))follow=null;
        if(unknown)return follow??("我还没看出具体内容。你在"+verb+"什么呀？");
        var lines=new List<string>();
        if(userDetail!=null)lines.Add("你刚才提到的是「"+userDetail+"」。");
        if(page!=null)lines.Add("刚才获准窗口的页面上能读到「"+page+"」。");
        if(follow!=null)lines.Add(follow);
        return String.Join("",lines);
    }
}
