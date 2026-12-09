using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Line=CompanionMemory.DialogueLine;

// Two conversational turns need very little evidence: taking leave, and asking
// what the last *published* reply meant. Give the writer just that evidence.
internal sealed class PetConversationReply
{
    private static readonly Regex clarification=new Regex(@"^[\s？?]*(?:啊|嗯|不是|等等|等一下)?[，,\s]*(?:你(?:刚才|刚刚|这|到底)?(?:在说(?:啥|什么)|说的?(?:啥|什么)(?:意思)?|是?什么意思)|(?:刚才|刚刚|你说的)?那句(?:话)?(?:是)?什么意思|啥意思|什么意思|没听懂你(?:刚才)?在说什么)[啊呀呢嘛吗\s。？！?!…]*$");
    private static readonly Regex leave=new Regex(@"^(?:(?:嗯|行|好|好了|好啦|那|好吧|嗯嗯)[，,\s]*)*(?:我(?:这就|这会儿|现在|得|要|该|打算|准备)?(?:先去|先|回去|去|接着|继续)|先去)(?<activity>[^，,。；;！!？?\r\n]{1,36})(?:了|啦|咯|去也)[啊呀哈噢哦~～。！!\s]*$");
    private static readonly Regex request=new Regex(@"[?？]|提醒|定时|闹钟|记住|记一下|记得|能否|能不能|可以吗|麻烦|请你|帮我|帮忙|替我|陪我|教我|问你|想问|跟你|你觉得|怎么|哪[里个]|多久|要不要|晚上|明天|后天|下周|过会|待会|等会|分钟后");
    private static readonly Regex eventClaim=new Regex(@"(?:系统|后台|屏幕).{0,9}(?:通知|提示|弹出)|(?:接到|收到|发布|有个|有一[个项]).{0,5}(?:任务|委托|通知)|你(?:以前|上次|之前|明明).{0,9}(?:说|提过|讲过)|(?:我们|咱俩|咱们)(?:上次|之前|以前).{0,8}(?:聊过|讨论|去过|说过)");
    private string direction,material;
    private bool shortReply,explainingSendoff,unsupportedClaim;
    private string misheardActivity;
    private static readonly Regex ownsMistake=new Regex(@"错|答偏|跑题|串|误会|岔|扯远|有误|搞混|弄混|会错意|口误|回复偏|误发|说偏");
    internal bool AboutActivity {get;private set;}
    internal static PetConversationReply For(string input,IList<Line> lines)
    {
        var json=new JavaScriptSerializer();
        if(clarification.IsMatch(input)){
            var last=lines.LastOrDefault();
            if(last==null || last.Role!="assistant")return new PetConversationReply{
                direction="你手头没有上一句的原话。简短地请朋友指出想问的是哪一句。",material=input};
            var user=lines.Count>=2 && lines[lines.Count-2].Role=="user" && !last.StartedByPet?lines[lines.Count-2]:null;
            bool privateTurn=last.AboutActivity;
            bool apps=last.DesktopAppSubject!=null;
            bool departing=user!=null && Leaving(user.Text);
            string prior=user==null || (user.AboutActivity && !departing) || !CompanionMemory.CanSurface(user.Text)?"":user.Text;
            string line=privateTurn?"":PetDialogueContext.Excerpt(last.Text,1000);
            string guide;
            if(apps && departing)guide="你把对方说要去忙误解成了要查电脑。直接跟他认错。说清楚你现在听懂了他要去做什么，用他自己的词。别解释程序列表。";
            else if(apps)guide="你上一句在报告已获授权的应用是否运行。用通俗的话解释上一句在讲什么。此刻没有重新查询。";
            else if(privateTurn)guide="你上一句说的是当时的桌面观察。说明这是你刚才谈到的内容；具体细节未提供，别猜。";
            else if(String.IsNullOrEmpty(last.PublicResult) && eventClaim.IsMatch(line) &&
                !lines.Any(x=>x.Role=="user" && !x.AboutActivity && CompanionMemory.Related(x.Text,line))){
                guide="上一句提到的往事或消息没有得到证实。坦承你没有根据，不要让朋友替你解释。按朋友自己说过的话接；这次不要再讲故事。";
                line="";
            }else if(departing)guide="用另一种说法解释你上一句想表达的意思。朋友正要去忙；如果你在给他打气，就说明你是想让他安心去做那件事。只发一句陈述句，以句号收尾。";
            else guide="朋友没听懂你的上一句。把你刚才实际想表达的意思用更直白的话说出来。如果上一句答偏了，就承认并回到朋友原话。";
            bool encouragement=departing && !privateTurn && Regex.IsMatch(line,"加油|打气|顺利|安心|能行|支持你|看好你");
            bool unsupported=!privateTurn && line.Length==0 && !String.IsNullOrWhiteSpace(last.Text);
            string material=json.Serialize(new{朋友上句=prior,你刚才实际说的话=line,朋友现在说=input});
            if(encouragement)material="你说「"+line+"」是回复对方的「"+prior+"」。对方没听懂。这句话表达的是你在给收信人鼓劲。重新说一遍给对方听。";
            if(unsupported)material="原意：我刚才扯远了。我没有依据说那件事发生过，那句是我说错了。\n把这些意思写成第一人称的一两句短信。";
            return new PetConversationReply{AboutActivity=privateTurn,direction=guide,
                misheardActivity=apps && departing && prior.Length>0?leave.Match(user.Text).Groups["activity"].Value:null,
                explainingSendoff=encouragement,unsupportedClaim=unsupported,material=material};
        }
        if(!Leaving(input))return null;
        return new PetConversationReply{shortReply=true,direction="朋友告诉你现在要去忙自己的事，想暂时结束对话。以曳尔沐的口吻，像在门口送朋友一样，直接应一声、给他一点鼓励，让他安心去忙。一句简短的口语即可。",
            material=json.Serialize(new{朋友现在说=input})};
    }
    private static bool Leaving(string input){return !request.IsMatch(input) && leave.IsMatch(input);}
    internal async Task<string> Write(CompanionConfig cfg,CancellationToken token)
    {
        string instruction="你是曳尔沐，和熟悉的鉴定师说中文。"+direction+
            "给收信人直接回微信。用我称自己、用你称对方。只根据下面的真实对话作答，不加新设定、往事、地点、任务或系统消息。不要写旁白。用 JSON 的 reply 字段输出正文。";
        string prompt=material;
        if(explainingSendoff)instruction="你是曳尔沐，在微信里直接对朋友说话。用自然的一句话解释自己上句的用意。称自己为我，称对方为你。只输出 JSON，reply 是正文。";
        if(unsupportedClaim)instruction="改写一条你要亲自发给对方的微信。你叫曳尔沐。事实全部给出，用你自己的口语说清楚。用我指自己、用你称呼收信人。把责任放在自己身上，不能让对方替你做事。只输出 JSON，reply 是正文。";
        if(misheardActivity!=null){
            instruction="先想清楚谁做什么，再写一条简短的微信。收信人是正在"+misheardActivity+"的人，说错话的人是你。用 JSON 回复，reply 是短信。";
            prompt="你之前发错了消息，对方觉得莫名其妙。亲口承认自己刚刚答跑题了；祝对方"+misheardActivity+"顺利。一两句即可。";
        }
        for(int attempt=0;attempt<2;attempt++){
            string answer=await CompanionApi.ShortOccasionReply(cfg,instruction,prompt,token,null);
            if(!String.IsNullOrWhiteSpace(answer) &&
                (!shortReply || (answer.Length<=65 && !Regex.IsMatch(answer,@"[？?]|要不要|要不然|不如我们|上次你"))) &&
                (!explainingSendoff || !Regex.IsMatch(answer,@"[？?]|鼓励他|让他")) &&
                (!unsupportedClaim || (answer.Contains("我") && !Regex.IsMatch(answer,@"我没说啥|我没说什么|你又忘|别再听"))) &&
                (misheardActivity==null || (CompanionMemory.Related(answer,misheardActivity) && ownsMistake.IsMatch(answer) &&
                    !Regex.IsMatch(answer,@"你(?:让|叫|帮|替)我|想让你帮我"))) &&
                !(eventClaim.IsMatch(answer) && !eventClaim.IsMatch(material)))return answer.Trim();
            instruction+="重新写：只说眼前这句话的意思，用一句简单的中文收住。";
            if(misheardActivity!=null)instruction+="明确提到对方说的「"+misheardActivity+"」，承认上一条答跑题了。";
        }
        throw new System.IO.InvalidDataException("模型连续两次答偏了，这一条没有发出。");
    }
}
