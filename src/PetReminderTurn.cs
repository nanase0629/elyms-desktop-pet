using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed partial class CompanionCoach
{
    private PetReminderWindow reminderWindow;
    private bool reminding;
    private long nextReminderPoll;
    private Func<DateTime> reminderUtc=()=>DateTime.UtcNow;
    internal bool RemindersVisible {get{return reminderWindow!=null && reminderWindow.Visible && reminderWindow.WindowState!=FormWindowState.Minimized;}}
    internal ToolStripMenuItem ReminderMenu(){return new ToolStripMenuItem("定时提醒…",null,delegate {ShowReminders();});}
    internal void ShowReminders(){
            if(reminderWindow==null || reminderWindow.IsDisposed)reminderWindow=new PetReminderWindow(skills.Reminders);
            if(reminderWindow.WindowState==FormWindowState.Minimized)reminderWindow.WindowState=FormWindowState.Normal;
            reminderWindow.Show();reminderWindow.Activate();
    }
    private bool TryDueReminder(long now){
        if(now<nextReminderPoll || request!=null || !commentsEnabled || now<deferConversationUntil ||
            (bubbleText!=null && now<bubbleUntil) || (ChatDisplayed && chat.HasDraft))return false;
        nextReminderPoll=now+1000;
        var due=skills.Reminders.Due(reminderUtc());
        if(due.Length==0)return false;
        DeliverReminder(due);
        return true;
    }
    private async void DeliverReminder(PetReminders.Entry[] batch){
        var mine=new CancellationTokenSource();reflection=mine;reminding=true;
        reflectionDispatched=reflectionStale=false;
        Func<bool> current=()=>!disposed && !reflectionStale && !mine.IsCancellationRequested && commentsEnabled &&
            displayHost!=IntPtr.Zero && request==null && !(ChatDisplayed && chat.HasDraft) && skills.Reminders.Current(batch);
        try{
            string line=null,rejected=null;
            if(config.Ready && (config.LocalMode || batch.All(e=>!CompanionMemory.ContainsSensitiveData(e.Subject)))){
                try{
                    var tariff=await OptionalTariff(mine.Token);
                    for(int i=0;i<(config.LocalMode?3:2) && current();i++){
                        string ticket,reason;Action<long,long> account;
                        if(!BeginAutomatic(tariff,out ticket,out account,out reason))break;
                        reflectionDispatched=true;
                        string candidate=await CompanionApi.WriteReminderStyled(config,batch,rejected,mine.Token,account,i,memory.VoiceGuidance());
                        if(PetReminders.Suitable(batch,candidate) && !PetForecast.HasClaim(batch.Aggregate(candidate,(rest,e)=>rest.Replace(e.Subject,"")))){line=candidate;break;}
                        rejected=candidate??"";
                    }
                }catch(OperationCanceledException){if(!current())return;}
                catch(System.Net.Http.HttpRequestException){}
                catch(TimeoutException){}
                catch(InvalidOperationException){}
                catch(System.IO.IOException){}
            }
            if(!current() || !skills.Reminders.Complete(batch,reminderUtc(),line))return;
            if(line==null){
                string notice="定时提醒 · "+String.Join("，",batch.Select(e=>e.Subject));
                Notice(notice);SetBubble(notice,displayHost,true,true);return;
            }
            var spoken=PublishThought(line);
            spoken.IsAfterthought=true;
            if(!memory.CommitDialogue(spoken))Notice(memory.Error);
        }catch(OperationCanceledException){}
        catch(Exception ex){
            nextReminderPoll=clock.ElapsedMilliseconds+60000;
            if(!disposed && !reflectionStale)Notice("定时提醒未完成："+ex.Message);
        }finally{
            reflection=null;reminding=false;mine.Dispose();
        }
    }
}

public static partial class CompanionApi
{
    internal static Task<string> WriteReminder(CompanionConfig cfg,PetReminders.Entry[] due,string rejected,
        CancellationToken token,Action<long,long> usage,int attempt){return WriteReminderStyled(cfg,due,rejected,token,usage,attempt,"");}
    internal static async Task<string> WriteReminderStyled(CompanionConfig cfg,PetReminders.Entry[] due,string rejected,
        CancellationToken token,Action<long,long> usage,int attempt,string voice)
    {
        string[] recent=due.SelectMany(e=>e.Recent).Distinct().ToArray();
        string[] approaches={"用短句直接邀请他。","可以是一个很轻的小提议，用问句收尾。","从你希望他做的那个动作起头。","用一句有点俏皮的建议。","像是在商量一次小小的暂停。","说得干脆一点。"};
        int turn=due.Max(e=>e.Used.Length)+attempt;
        const string system=ElymsPersona.Identity+"你和鉴定师很熟，说话亲近、有自己的主意。你只知道约好的提醒到点了。直接请他做这件事，一两句就收住。不编你刚做了什么、身边的地点或对方身体状况。只写台词。";
        var json=new JavaScriptSerializer();
        string anchors=String.Join("和",due.Select(e=>"「"+(e.Subject=="休息一下眼睛"?new[]{"眼睛","看看远处","望向窗外","闭眼歇一会"}[turn%4]:
            e.Subject=="站起来走一走"?(turn%2==0?"起身走走":"走几步"):e.Subject)+"」"));
        string content=(recent.Length==0?"":"以前这样说过："+String.Join(" / ",recent)+"。避免重复。\n")+
            (String.IsNullOrWhiteSpace(rejected)?"":"换掉刚才这句："+rejected+"。\n")+
            "把「"+String.Join("，",due.Select(e=>e.Subject))+"」改写成现在对我说的一句提醒。句子里用到"+anchors+"。"+approaches[turn%approaches.Length];
        if(attempt>0)content="现在提醒我"+String.Join("，还要",due.Select(e=>e.Subject))+"。你在喊对方去做这件事。请写一句给对方的简短提醒，原样用到"+anchors+"。"+
            (recent.Length==0?"":"不要照抄上次的「"+recent[0]+"」。")+
            (attempt==2?"用简短邀请的口吻，一句话包含所有事项。":"");
        content+=voice;
        bool structured=cfg.LocalMode && attempt!=1;
        var body=new Dictionary<string,object>{{"model",cfg.Model},{"stream",false},{"messages",new[]{
            new{role="system",content=system+(structured?"输出 JSON，reply 写一句中文台词。":"只给一两句中文台词。")},new{role="user",content=content}}}};
        var dest=new Uri(cfg.Endpoint);
        body[dest.Host=="api.openai.com"?"max_completion_tokens":"max_tokens"]=384;
        if(cfg.LocalMode)body["elyms_visible_text"]=true;
        if(structured){
            body["response_format"]=new{type="json_object"};body["elyms_reply_object"]=true;
        }
        if(cfg.OfficialEndpoint && cfg.Model=="deepseek-flash")body["thinking"]=new{type="disabled"};
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
            timeout.CancelAfter(TimeSpan.FromSeconds(cfg.LocalMode?40:25));
            try{
                string line=await PostReply(cfg,dest,json.Serialize(body),timeout.Token,usage).ConfigureAwait(false);
                if(structured){
                    Dictionary<string,object> fields;
                    try{fields=json.Deserialize<Dictionary<string,object>>(line);}catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}
                    object value;line=fields!=null && fields.TryGetValue("reply",out value)?value as string:null;
                }
                if(!String.IsNullOrWhiteSpace(line))line=System.Text.RegularExpressions.Regex.Replace(line.Trim(),@"^曳尔沐\s*[：:]\s*","");
                if(String.IsNullOrWhiteSpace(line))return null;
                line=line.Trim().Trim('“','”','"');
                if(!due.Any(e=>e.Subject.Contains("（") || e.Subject.Contains("(")))
                    line=System.Text.RegularExpressions.Regex.Replace(line,@"[（(][^（）()\r\n]{1,24}[）)]\s*$","").Trim();
                line=System.Text.RegularExpressions.Regex.Replace(line,@"^\*[^*\r\n]{1,30}\*\s*","").Trim();
                var opener=System.Text.RegularExpressions.Regex.Match(line,@"^(?:来|嘿|哎|嗯|喂|好啦|好呀)[呀哟啊啦～~]*[，,！!]\s*");
                if(opener.Success && recent.Any(old=>old.StartsWith(opener.Value.TrimEnd(),StringComparison.Ordinal)))
                    line=line.Substring(opener.Length);
                return line;
            }catch(OperationCanceledException){token.ThrowIfCancellationRequested();throw new TimeoutException("提醒生成超时。");}
        }
    }
}
