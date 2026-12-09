using System;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed partial class CompanionCoach
{
    private readonly FonsMeter fonsMeter=new FonsMeter();
    private long nextFonsPulse;
    private bool fonsLocked;
    private PetFonsWindow fonsWindow;
    internal CompanionMemory WardrobeLedger{get{return memory;}}
    internal event Action ShopRequested;
    internal event Func<bool> IncomingCall;
    internal void RefreshSkin(){chat.PixelSkin=(memory.WornGear & PetGear.Pixel)!=0;chat.Invalidate(true);lastBubbleVersion=null;}
    internal event Action<long> FonsEarned {add{memory.FonsEarned+=value;}remove{memory.FonsEarned-=value;}}
    private bool FonsObserving {get{return memory!=null && memory.FonsOn && automatic && commentsEnabled && !fonsLocked && !regionSelecting && regionImage==null && clock.ElapsedMilliseconds>=feedbackQuietUntil;}}
    private void FonsSession(object sender,SessionSwitchEventArgs e)
    {
        if(e.Reason!=SessionSwitchReason.SessionLock && e.Reason!=SessionSwitchReason.SessionUnlock &&
           e.Reason!=SessionSwitchReason.ConsoleDisconnect && e.Reason!=SessionSwitchReason.ConsoleConnect &&
           e.Reason!=SessionSwitchReason.RemoteDisconnect && e.Reason!=SessionSwitchReason.RemoteConnect)return;
        bool locked=e.Reason==SessionSwitchReason.SessionLock || e.Reason==SessionSwitchReason.ConsoleDisconnect || e.Reason==SessionSwitchReason.RemoteDisconnect;
        ui.Post(_=>{if(!disposed){fonsLocked=locked;if(locked)ClearPage();fonsMeter.Break();}},null);
    }
    private void FonsPower(object sender,PowerModeChangedEventArgs e)
    {
        if(e.Mode!=PowerModes.StatusChange)ui.Post(_=>{if(!disposed)fonsMeter.Break();},null);
    }
    private string FonsStatus()
    {
        if(!memory.CanEdit)return memory.Error;
        if(!memory.FonsOn)return "自动累计已暂停";
        if(!config.Ready || !config.Vision)return "等待支持看屏的视觉模型";
        if(windows.Count==0)return "请在「屏幕观察」选择允许观察的应用";
        if(!automatic)return "等待开启主动看屏";
        if(!commentsEnabled || clock.ElapsedMilliseconds<feedbackQuietUntil)return "安静期间，自动看屏与累计暂停";
        return "自动累计已开启 · 仅根据已授权窗口的画面判断";
    }
    internal void OpenFons()
    {
        if(fonsWindow==null || fonsWindow.IsDisposed){
            fonsWindow=new PetFonsWindow(memory,FonsStatus,delegate{
                fonsMeter.Break();
                if(!memory.SetFonsOn(!memory.FonsOn))Notice(memory.Error);
            },delegate{if(ShopRequested!=null)ShopRequested();});
        }
        PetDialogTheme.RevealUtility(fonsWindow);
    }
    private bool TryFonsTurn(string input,out string receipt)
    {
        receipt=null;
        string words=input.Trim().TrimEnd('。','！','!','？','?','呀','啊','吧');
        var offered=memory.CurrentCommission;
        var last=conversation.Count==0?null:conversation[conversation.Count-1];
        if(offered!=null && offered.Status=="可接取" && last!=null && last.StartedByPet && last.Text.StartsWith(offered.Line,StringComparison.Ordinal) &&
            Regex.IsMatch(words,@"^(?:好|好呀|好啊|行|可以|接了|我接|我接了|接下了|这次算了|先不了|不接)$"))
            receipt=memory.ChangeFonsCommission(!Regex.IsMatch(words,"算了|不了|不接"));
        else if(Regex.IsMatch(words,@"^(?:那就|我要|我来|帮我|我)?(?:接下|接取|接受|接了|接|放弃|拒绝|放下)(?:(?:这个|这张|这项|今天的|你的|那个|本次|这次的)?(?:方斯|养成|伊波恩)?委托)$"))
            receipt=memory.ChangeFonsCommission(!Regex.IsMatch(words,"放弃|拒绝|放下"));
        else if(Regex.IsMatch(words,@"(?:多少|几枚|余额|钱包|小金库|账本|收入|赚了|攒了).{0,8}方斯|方斯.{0,8}(?:多少|余额|收入|进度|钱包)|^(?:打开|看看|查看)?(?:我的|今天的)?(?:方斯|小金库|方斯钱包|养成委托|方斯委托)$|今天.{0,8}(?:学了|学习了|工作了|创作了|规划了|有效时间|做了有意义的事).{0,5}(?:多久|多长|几分钟|多少)|(?:方斯|养成)委托.{0,6}(?:进度|完成|什么)"))
        {
            var today=memory.FonsToday;
            if(words.Contains("余额") || words.Contains("还剩") || (words.Contains("多少方斯") && !words.Contains("今天") && !words.Contains("赚")))
                receipt="小金库余额 "+memory.Wallet.Balance+" 方斯。";
            else if(words.Contains("今天") && (words.Contains("赚") || words.Contains("收入")) && !words.Contains("多久"))
                receipt="今天入账 "+today.Earned+" 方斯。";
            else{
                string kind=words.Contains("学")?"学习":CompanionMemory.FonsKinds.FirstOrDefault(words.Contains);
                if(kind!=null && words.Contains("今天") && Regex.IsMatch(words,"多久|多长|几分钟|多少")){
                    long ms;today.Time.TryGetValue(kind,out ms);receipt="今天已确认"+kind+" "+CompanionMemory.FonsDuration(ms)+"。";
                }else receipt=memory.FonsReport()+"\n"+FonsStatus();
            }
        }
        return receipt!=null;
    }
    private static bool FonsReplyMatches(string line,string facts)
    {
        if(String.IsNullOrWhiteSpace(line) || line.Length>200)return false;
        var values=Regex.Matches(facts,@"\d+").Cast<Match>().Select(m=>m.Value).Distinct().ToArray();
        var reported=Regex.Matches(line,@"\d+").Cast<Match>().Select(m=>m.Value).Distinct().ToArray();
        if(reported.Except(values).Any())return false;
        if(facts.StartsWith("已接取"))return line.Contains("接") && !Regex.IsMatch(line,"完成|获得|到手|到账|入账|结算|赚到|领取");
        if(facts.StartsWith("已放下"))return line.Contains("放下") || line.Contains("取消") || line.Contains("放弃");
        return values.Length>0 && !values.Except(reported).Any();
    }
}
