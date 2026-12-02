using System;
using System.Text;
using System.Text.RegularExpressions;

public sealed class PetRiddleState
{
    public string CardId {get;set;}
    public int Shown {get;set;}
    public int Difficulty {get;set;}
    public int NextDifficulty {get;set;}
    public int WrongGuesses {get;set;}
    public bool OfferedHelp {get;set;}
    public bool Finished {get;set;}
    public bool Solved {get;set;}
    public bool OptedOut {get;set;}
    public int LastTurnDay {get;set;}
    public int PausedUntilDay {get;set;}

    internal PetRiddleState Clone() {return (PetRiddleState)MemberwiseClone();}
}

internal static class PetRiddle
{
    private sealed class Card
    {
        internal readonly string Id, Title, Subtle, Middle, Giveaway, Aside;
        internal readonly string[] Aliases;
        internal Card(string id,string title,string aliases,string subtle,string middle,string giveaway,string aside)
        {
            Id=id;Title=title;Aliases=(title+"|"+aliases).Split('|');
            Subtle=subtle;Middle=middle;Giveaway=giveaway;Aside=aside;
        }
        internal string Hint(int difficulty,int index)
        {
            if(difficulty<0)return index==0?Giveaway:index==1?Middle:Subtle;
            if(difficulty>0)return index==0?Subtle:index==1?Middle:Giveaway;
            return index==0?Middle:index==1?Subtle:Giveaway;
        }
    }
    // The small deck is finite. Each entry contains a playable, checkable question.
    // Keep IDs stable when adding cards; existing journals refer to them.
    private static readonly Card[] Deck={
        new Card("pvz","植物大战僵尸","植大战僵尸|pvz|plants vs zombies|植物大战僵尸1",
            "实在守不住的时候，每排还有一台只能冲出去一次的小机器。",
            "后排那位忙着晒太阳，前排那位负责挨咬。",
            "院子里，有一排豌豆正朝戴路障帽的僵尸开火。",
            "我本来想写「脑子」。就两个字，太容易露馅了。"),
        new Card("portal","传送门","portal|portal 2|传送门2|传送门一|传送门二",
            "从高处往下掉，有时恰恰是为了能够到更高的地方。",
            "要把一只方块送到按钮上，自己和它都可以走墙上的近路。",
            "我在墙上开一道蓝门、一道橙门，东西从这一头进，另一头出。",
            "我最喜欢的就是那一下。人都掉下去了，路才刚刚打开。"),
        new Card("stardew","星露谷物语","星露谷|stardew valley|stardew",
            "听见雨声我反倒松了口气，今天早上能少干一件活。",
            "地里有收成，山里有矿。我以为换个地方生活会闲一点，结果比以前还忙。",
            "爷爷留下一座农场。我搬到鹈鹕镇，一开局就拿到了防风草种子。",
            "我大概真的会钓一整天鱼，回家才发现种子还揣着。"),
        new Card("tetris","俄罗斯方块","俄方|tetris|俄羅斯方塊",
            "我偏要把一条又窄又深的缝留着。它偶尔能帮我一口气翻盘。",
            "从上面掉下来的每一块，都刚好由四个小方格拼成。",
            "方块落到底，填满的一整行就会消失。最盼的是那根长条。",
            "等长条的那几秒，我已经在心里给它让了八次路。"),
        new Card("overcooked","胡闹厨房","煮糊了|overcooked|overcooked2|胡闹厨房2|分手厨房",
            "手上的活儿都干完了，却可能为了找一只干净盘子满屋乱跑。",
            "两个人合作，有时一道菜没多难，难的是把它交到对面那个人手上。",
            "厨师们照订单切、煮、装盘。锅一冒烟，厨房里总有人喊「灭火器呢！」",
            "我说我管盘子，你可别连锅也递给我呀。"),
        new Card("mines","扫雷","minesweeper|踩地雷|扫雷游戏",
            "一小块空白就能换来特别大的一片安心。",
            "格子里的数字是在数邻居，斜对角的也算。",
            "我一边翻格子一边插小旗，生怕下次点到埋着雷的那一格。",
            "我喜欢那种一格点下去，哗地空出一大片的动静。"),
        new Card("minecraft","我的世界","minecraft|mc|麦块|麥塊",
            "天快黑了，我有过直接在山壁里给自己挖个小单间的念头。",
            "地形可以一块一块挖走，再用挖出来的东西给自己盖间房。",
            "苦力怕一嘶嘶响，我就知道方块小屋可能又得补了。",
            "要我选，先盖门，再考虑这房子好不好看。"),
        new Card("pacman","吃豆人","小精灵|pacman|pac-man|吃豆小子",
            "有种东西一入口，追我的反而要掉头躲我。",
            "我在迷宫里走过的路会变干净，身后还有四个甩不掉的家伙。",
            "一张圆圆的黄嘴把小豆子吃了一路，吃到大力丸就可以反追幽灵。",
            "反追的时间一过去，我掉头比谁都快。"),
        new Card("snake","贪吃蛇","snake|貪食蛇|贪食蛇",
            "攒下来的东西越多，能转身的地方反倒越少。",
            "同一条窄路，我的头走过了，尾巴还得过一会儿才走完。",
            "这条蛇每吃一颗东西就长一截，掉头咬到自己就糟了。",
            "我试过认真给自己让路。最后还是让给了自己的尾巴。"),
        new Card("ace","逆转裁判","逆转裁判1|ace attorney|phoenix wright|逆轉裁判",
            "同一句话我反复听了三遍，抠出一个小地方以后，整件事都变了。",
            "证人说的这一句，和我手头那件证物，怎么看都对不上。",
            "成步堂往前一指，法庭上响起「异议！」",
            "这一题差点写成模仿题。喊出来就真的太好猜了。")
    };

    private static int Day(DateTime local) {return (int)(local.Date.Ticks/TimeSpan.TicksPerDay);}
    private static int Index(PetRiddleState s)
    {
        return s==null?-1:Array.FindIndex(Deck,c=>c.Id==s.CardId);
    }
    private static string Clean(string text)
    {
        if(String.IsNullOrWhiteSpace(text))return "";
        var compact=new StringBuilder();
        foreach(char c in text.Trim().ToLowerInvariant())
            if(Char.IsLetterOrDigit(c))compact.Append(c);
        return compact.ToString();
    }
    private static bool Any(string value,params string[] terms) {return Array.IndexOf(terms,value)>=0;}
    private static bool AnswerIs(Card card,string candidate)
    {
        return Array.Exists(card.Aliases,a=>Clean(a)==candidate);
    }
    internal static bool SpoilsAnswer(PetRiddleState state,string opening)
    {
        int i=Index(state);
        if(i<0)return false;
        string text=Clean(opening);
        return Array.Exists(Deck[i].Aliases,a=>text.Contains(Clean(a)));
    }
    private static string Numbered(Card c,PetRiddleState s,int n)
    {
        return new[]{"第一条，","第二条，","第三条，"}[n]+c.Hint(s.Difficulty,n);
    }
    internal static string Recap(PetRiddleState state)
    {
        var lines=new StringBuilder();
        var card=Deck[Index(state)];
        int count=Math.Max(1,Math.Min(3,state.Shown));
        for(int n=0;n<count;n++) {
            if(n>0)lines.Append('\n');
            lines.Append(Numbered(card,state,n));
        }
        return lines.ToString();
    }
    internal static string Context(PetRiddleState state)
    {
        int i=Index(state);
        if(i<0)return state==null?"":state.OptedOut?"还没出第一题，主动邀约已暂停。":"还没出第一题，主动邀约已开启。";
        string stage=state.Finished?(state.Solved?"对方已经猜中":"已经揭晓"):"已经给到第"+state.Shown+"条线索";
        string difficulty=state.NextDifficulty>0?"下题会把最显眼的线索藏到最后。":
            state.NextDifficulty<0?"下题会先给最容易认出来的线索。":"";
        return "你在给对方出「三条线索猜游戏」，这道题"+stage+"。"+difficulty+
            (state.OptedOut?"对方希望你别主动邀他猜题。":state.PausedUntilDay>0?"对方说改天再玩。":"");
    }
    private static string Begin(PetRiddleState s,int i,int day)
    {
        string opening=i==0?"我写了道猜游戏的题。给你三条线索，看你能在第几条认出来。":
            s.NextDifficulty>0?"这回我把最好认的那条藏到最后了。试试？":
            s.NextDifficulty<0?"这回先给你最有画面的那条。我念了啊。":
            "我又挑了个游戏。为了藏住名字，第一句我换了个说法。";
        s.CardId=Deck[i].Id;s.Difficulty=s.NextDifficulty;s.Shown=1;s.WrongGuesses=0;
        s.Finished=false;s.Solved=false;s.OfferedHelp=false;s.LastTurnDay=day;s.PausedUntilDay=0;
        return opening+"\n"+Numbered(Deck[i],s,0);
    }
    internal static bool TryOffer(PetRiddleState saved,DateTime localNow,out PetRiddleState next,out string line)
    {
        next=null;line=null;
        int day=Day(localNow),i=Index(saved);
        if(saved!=null && (saved.OptedOut || day<saved.PausedUntilDay || day<=saved.LastTurnDay))return false;
        if(i>=0 && !saved.Finished && saved.PausedUntilDay==0)return false;
        if(i==Deck.Length-1 && saved.Finished)return false;
        next=saved==null?new PetRiddleState():saved.Clone();
        if(i>=0 && !next.Finished) {
            next.PausedUntilDay=0;next.LastTurnDay=day;
            line="那道猜游戏的题我还留着。上回给你的线索在这儿。\n"+Recap(next);
        } else line=Begin(next,i+1,day);
        return true;
    }
    private static readonly string[] GuessPrefixes={"这道题我猜是","这题我猜的是","这题我猜是","这题我猜","我的答案是","我的猜测是","我猜应该是","我猜会不会是","我猜是不是","我猜是","我猜","谜底是","答案是不是","答案是","这不就是","这不是","会不会是","是不是","是"};
    private static string Guess(string q,bool answering,Card c)
    {
        string prefix=Array.Find(GuessPrefixes,p=>q.StartsWith(p,StringComparison.Ordinal));
        string candidate=prefix==null?q:q.Substring(prefix.Length);
        candidate=Regex.Replace(candidate,@"(?:我?猜对了吗|我?猜对了没|对不对|对吗|对吧|没错吧|吧|吗|呢|呀|啊|啦)$","");
        if(candidate.Length==0 || candidate.Length>52)return null;
        if(AnswerIs(c,candidate))return candidate;
        bool marked=prefix!=null && prefix!="我猜" && (prefix.Contains("猜") || prefix.Contains("答案") || prefix.Contains("谜底"));
        if(marked && (answering || prefix.StartsWith("这题") || prefix.StartsWith("这道题")))return candidate;
        if(answering && Array.Exists(Deck,card=>AnswerIs(card,candidate)))return candidate;
        return null;
    }
    internal static bool TryReply(PetRiddleState saved,string input,bool answeringRiddle,DateTime localNow,out PetRiddleState next,out string line)
    {
        next=null;line=null;
        if(String.IsNullOrWhiteSpace(input) || input.Length>160)return false;
        string q=Clean(input);
        int i=Index(saved),day=Day(localNow);
        var s=saved==null?new PetRiddleState():saved.Clone();
        bool playing=i>=0 && !s.Finished;
        bool direct=answeringRiddle && i>=0;
        bool acceptsHelp=playing && direct && s.OfferedHelp && Any(q,"好","好的","好呀","好啊","行","要","来吧","给我吧");
        if(Any(q,"以后别再主动出题","以后别再主动出题了","以后别主动出题","以后别主动出题了","以后不要再主动出题","别再主动出题","别再主动出题了","不要主动给我出题","关闭主动猜谜","关闭主动猜题")) {
            s.OptedOut=true;s.PausedUntilDay=0;
            line="好，题本我收着。哪天你想猜了，再来翻。";
        } else if(Any(q,"恢复主动出题","恢复主动猜题","开启主动出题","可以再主动出题了","以后可以主动给我出题","你可以主动出题了")) {
            s.OptedOut=false;s.PausedUntilDay=day+1;
            line="行呀，下次我挑好题，就自己来找你。";
        } else if(i>=0 && (Any(q,"猜谜明天再说","这题明天再说","这道题明天再说","今天不猜了","今天不猜题了","今天先不猜题","猜游戏改天再玩") ||
                direct && Any(q,"明天再说","今天不玩","今天不玩了","今天先不玩","今天先不玩了","改天吧","今天先陪我坐会儿","今天先陪我坐会","先放一放","下次吧"))) {
            s.PausedUntilDay=day+1;
            line="嗯，先收起来。"+(playing?"你看到哪一条，我给你夹个签。":"下回再翻新的一页。");
        } else if(i>=0 && (Any(q,"这题太简单了","这题太简单","这道题太简单了","这题太容易了","下题难一点","下次出难一点","下一题难一点","猜谜难一点") ||
                direct && Any(q,"太简单了","太简单","太容易了","难一点","来点难的","一猜就中"))) {
            line=s.NextDifficulty==1?"记住啦，下题最显眼的那条放最后。":"被你看穿了。下一题我把最好认的那条压到最后，看你还抢不抢答。";s.NextDifficulty=1;
        } else if(i>=0 && (Any(q,"这题太难了","这题太难","这道题太难了","下题简单一点","下次出简单一点","下一题简单一点","猜谜简单一点") ||
                direct && Any(q,"太难了","太难","简单一点","容易一点"))) {
            line=s.NextDifficulty==-1?"嗯，下一题先给那个好认的。":"嗯，是我绕远了。下一题先给你最有辨识度的那条。";s.NextDifficulty=-1;
        } else if(Any(q,"从头猜游戏","重玩猜游戏","从头玩猜游戏")) {
            line=Begin(s,0,day);
        } else if(Any(q,"昨天那题呢","昨天那道题呢","昨天的题呢","上次那道题呢","上次那题呢","继续猜游戏","继续猜题","继续上次的猜谜","那道猜游戏的题呢","来猜游戏","玩猜游戏","三条线索猜游戏","给我出个猜游戏的题","给我出一道猜游戏的题") ||
                  Any(q,"再来一题","再出一题","换一道猜游戏的题","下一道猜游戏的题") ||
                  direct && !acceptsHelp && Any(q,"好呀","好啊","我试试","来吧","接着猜","继续","接着来","再来","换一题","下一题","换一道")) {
            bool moveOn=Any(q,"再来一题","再出一题","换一道猜游戏的题","下一道猜游戏的题","换一题","下一题","换一道");
            if(playing && !moveOn){s.PausedUntilDay=0;s.OfferedHelp=false;line="我那道猜游戏的题还摊着呢。给过你的线索都在这儿。\n"+Recap(s);}
            else if(i+1<Deck.Length)line=Begin(s,i+1,day);
            else line="我把这叠题翻了一遍，全让你见过了。想重玩的话，跟我说「从头猜游戏」。";
        } else if(playing && (Any(q,"再给一条线索","再给我一条线索","下一条线索","再来一条线索","给我个猜谜提示","猜游戏下一条","这题给个提示","给我第二条线索","给我第三条线索") ||
                acceptsHelp && s.Shown<3 || direct && Any(q,"再来一条","再给一条","来一条","来条线索","下一条","给个提示","提示","给我提示","给我个提示","想不出来","猜不到","第二条呢","第三条呢"))) {
            s.PausedUntilDay=0;s.OfferedHelp=false;
            if(s.Shown<3) {s.Shown=Math.Max(1,s.Shown)+1;line=Numbered(Deck[i],s,s.Shown-1);}
            else line="三条都在这儿了。想听谜底就说「揭晓」。\n"+Recap(s);
        } else if(playing && (Any(q,"公布答案","公布谜底","揭晓答案","揭晓谜底","猜游戏的答案是什么","这题的答案是什么","这题答案是什么","刚才那道题的答案","猜谜我认输") ||
                acceptsHelp || direct && Any(q,"揭晓","我认输","认输","投降","公布吧","谜底是什么","答案是什么","直接说答案"))) {
            s.PausedUntilDay=0;s.OfferedHelp=false;s.Finished=true;s.Solved=false;
            if(s.NextDifficulty==0)s.NextDifficulty=-1;
            line="谜底是《"+Deck[i].Title+"》。"+Deck[i].Aside;
        } else if(playing) {
            var feedback=Regex.Match(q,@"(?:这(?:道)?题)?(?:也?太(简单|容易|难)了?)(?:(?:下次|下题|下一题|下道题)(?:出)?(?:难|简单|容易)(?:一)?点)?$");
            string guess=Guess(feedback.Success?q.Substring(0,feedback.Index):q,direct,Deck[i]);
            if(guess==null)return false;
            s.PausedUntilDay=0;
            if(AnswerIs(Deck[i],guess)) {
                s.OfferedHelp=false;s.Solved=s.Finished=true;
                if(s.Shown==1 && s.WrongGuesses==0 && s.NextDifficulty==0)s.NextDifficulty=1;
                line=(s.Shown==1 && s.WrongGuesses==0?"一条就猜中了？":"对，就是它！")+"《"+Deck[i].Title+"》。"+Deck[i].Aside;
            } else {
                s.OfferedHelp=true;s.WrongGuesses=Math.Min(100,s.WrongGuesses+1);
                line=s.Shown<3?"我藏的不是这个。还要不要拆下一条？":"差一点。我藏的另有其名，要我揭晓吗？";
            }
            if(feedback.Success) {
                s.NextDifficulty=feedback.Groups[1].Value=="难"?-1:1;
                line+=s.NextDifficulty<0?"下一题我先给个好认的。":"下题我把最好认的那条藏到最后。";
            }
        } else return false;
        s.LastTurnDay=day;
        if(playing && !s.OptedOut && s.PausedUntilDay>0 && s.PausedUntilDay<=day)s.PausedUntilDay=0;
        next=s;return true;
    }
}
