using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static class WeixinChecks
{
    private static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    private static void Check(bool pass,string message){if(!pass)throw new Exception(message);}
    private static object Message(string id,string owner,string group,int type,string text)
    {
        return new {message_id=id,from_user_id=owner,to_user_id="bot",group_id=group,message_type=type,
            item_list=new[]{new {type=1,text_item=new {text=text}}},context_token="test-context"};
    }
    private sealed class Server : HttpMessageHandler
    {
        internal int Sends,Polls;
        internal string SentId,Cursor,Text;
        internal string Incoming="你好";
        internal bool Reject;
        internal int RejectAt;
        internal readonly List<string> Delivered=new List<string>();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Check(request.Headers.Authorization.Parameter=="fixture-token","incorrect authorization");
            var data=Json.Deserialize<Dictionary<string,object>>(await request.Content.ReadAsStringAsync());
            string path=request.RequestUri.AbsolutePath;
            if(path.EndsWith("/sendmessage")){
                var msg=(Dictionary<string,object>)data["msg"];
                SentId=WeixinApi.Field(msg,"client_id");
                Check(WeixinApi.Field(msg,"context_token")=="test-context" && WeixinApi.Field(msg,"to_user_id")=="owner","reply target");
                Text=WeixinApi.Field((Dictionary<string,object>)WeixinApi.Items(msg,"item_list").Single()["text_item"],"text");
                Interlocked.Increment(ref Sends);
                if(Reject || Sends==RejectAt)return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                Delivered.Add(Text);
                return Result(new {ret=0});
            }
            Check(path.EndsWith("/getupdates"),"unexpected route");
            Cursor=WeixinApi.Field(data,"get_updates_buf");
            if(Interlocked.Increment(ref Polls)>1)await Task.Delay(Timeout.Infinite,token);
            return Result(new {get_updates_buf="cursor-1",msgs=new[]{Message("1","owner","",1,Incoming),Message("1","owner","",1,Incoming),
                Message("2","other","",1,"private"),Message("3","owner","group",1,"group"),Message("4","owner","",2,"echo")}});
        }
        private static HttpResponseMessage Result(object body){return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Json.Serialize(body))};}
    }
    private static async Task Until(Func<bool> condition,int seconds=5)
    {
        for(int i=0;i<seconds*40 && !condition();i++)await Task.Delay(25);
        Check(condition(),"timed out waiting for channel");
    }
    private static async Task Fixture()
    {
        string folder=Path.Combine(Path.GetTempPath(),"elyms-weixin-check-"+Guid.NewGuid().ToString("N"));
        int generated=0;
        Func<string,CancellationToken,Task<string>> reply=(s,t)=>{Check(s=="你好","private owner filter");Interlocked.Increment(ref generated);return Task.FromResult("fixture-answer");};
        var first=new Server{Reject=true};var second=new Server();
        try{
            using(var channel=new WeixinChannel(folder,reply,new WeixinApi(first))){
                var session=WeixinChannel.Confirmed(new Dictionary<string,object>{{"bot_token","fixture-token"},{"ilink_user_id","owner"},{"ilink_bot_id","bot"}},WeixinApi.Origin);
                channel.Bind(session);try{await Until(()=>first.Sends==1);}catch{Console.WriteLine("First: "+channel.Status+" polls="+first.Polls+" generated="+generated);throw;}
                Check(channel.Bound && generated==1,"binding or reply missing");
                var stored=Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(folder,"weixin-session-v1.bin")));
                Check(!stored.Contains("fixture-token") && !stored.Contains("fixture-answer"),"plaintext on disk");
            }
            using(var restored=new WeixinChannel(folder,reply,new WeixinApi(second))){
                try{await Until(()=>second.Polls>=2);}catch{Console.WriteLine("Restore: "+restored.Status+" polls="+second.Polls+" sends="+second.Sends);throw;}Check(second.Sends==1 && generated==1,"replayed update regenerated a reply");
                Check(first.SentId==second.SentId && second.Text=="fixture-answer" && second.Cursor=="cursor-1","cursor or pending reply lost");
                restored.Unbind();Check(!restored.Bound && !File.Exists(Path.Combine(folder,"weixin-session-v1.bin")),"unbind");
            }
            using(var unbound=new WeixinChannel(folder,reply,new WeixinApi(new Server())))Check(!unbound.Bound,"unexpected reconnect");
            string longReply=new string('长',999)+"🌟"+new string('文',1500);
            var interrupted=new Server{RejectAt=2};var resumed=new Server();
            int longTurns=0;
            Func<string,CancellationToken,Task<string>> longTurn=(s,t)=>{longTurns++;return Task.FromResult(longReply);};
            using(var channel=new WeixinChannel(folder,longTurn,new WeixinApi(interrupted))){
                channel.Bind(WeixinChannel.Confirmed(new Dictionary<string,object>{{"bot_token","fixture-token"},{"ilink_user_id","owner"},{"ilink_bot_id","bot"}},WeixinApi.Origin));
                await Until(()=>interrupted.Sends==2);
            }
            using(var channel=new WeixinChannel(folder,longTurn,new WeixinApi(resumed))){
                await Until(()=>resumed.Polls>=2);
                Check(longTurns==1 && resumed.Sends==2 && interrupted.SentId.EndsWith("-999") &&
                    String.Concat(interrupted.Delivered.Concat(resumed.Delivered))==longReply,"multipart receipt or restart checkpoint");
                channel.Unbind();
            }
            try{WeixinApi.Endpoint("https://weixin.qq.com.example.org");throw new Exception("untrusted redirect accepted");}catch(InvalidOperationException){}
            var rows=await WeixinWindow.Matrix("https://example.org/weixin-fixture",CancellationToken.None);
            Check(rows.Length>=21 && rows[0].StartsWith("1111111"),"QR matrix");
            Console.WriteLine("PASS: owner-only text, grouped and echoed messages ignored, cursor, encrypted store, retry after restart, stable reply ID, multipart Unicode receipt, deduplication, unlink, redirect validation, QR rendering");
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
    private static async Task Probe()
    {
        using(var api=new WeixinApi()){
            var issued=await api.Call(WeixinApi.Origin,"get_bot_qrcode?bot_type=3",new {local_token_list=new string[0]},null,CancellationToken.None);
            string code=WeixinApi.Field(issued,"qrcode");
            Check(code.Length>0,"No QR session issued.");
            var rows=await WeixinWindow.Matrix(WeixinApi.Field(issued,"qrcode_img_content"),CancellationToken.None);
            Console.WriteLine("Tencent issued a QR session, rendered locally: "+rows.Length+" modules.");
            var state=await api.Call(WeixinApi.Origin,"get_qrcode_status?qrcode="+Uri.EscapeDataString(code),null,null,CancellationToken.None);
            Check(WeixinApi.Field(state,"status")=="wait","Unscanned status was not wait.");
            Console.WriteLine("Tencent QR poll returned wait (no account bound).");
        }
    }
    private static async Task ChatFixture()
    {
        // Exercise the real desktop and WeChat turn paths with a loopback-only model.
        var portProbe=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);portProbe.Start();
        int port=((IPEndPoint)portProbe.LocalEndpoint).Port;portProbe.Stop();
        string root="http://127.0.0.1:"+port+"/";
        string folder=Path.Combine(Path.GetTempPath(),"elyms-chat-check-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var requests=new List<string>();
        using(var http=new HttpListener()){
            http.Prefixes.Add(root);http.Start();
            var server=Task.Run(async delegate{
                string[] replies={"我选紫色的灯罩。","我会把灯放在窗台。","窗台那盏灯是紫色的。",
                    "我正在试新地图，刚刚把密码都重设了。","我这台机子还没联网呢。","","我看得到所有文件。","刚刚改了你的密码。",
                    "还没有委托。","到时候喊你。","","每二十分钟喝水。","手记回执到了。","选区里是一颗星。","那颗星在左边。","把它叫作紫藤吧。","紫藤放窗台。"};
                for(int i=0;i<replies.Length;i++){
                    var call=await http.GetContextAsync();
                    string body;using(var reader=new StreamReader(call.Request.InputStream,Encoding.UTF8))body=await reader.ReadToEndAsync();
                    requests.Add(body);
                    string payload=i==5?Json.Serialize(new{lookups=new[]{new{name="get_desktop_apps",arguments=new{app="Codex"}}}}):
                        i==10?Json.Serialize(new{lookups=new[]{new{name="list_reminders",arguments=new{}}}}):
                        i==8 || i==9 || (i>=12 && i<=14)?replies[i]:Json.Serialize(new {reply=replies[i]});
                    var bytes=Encoding.UTF8.GetBytes(Json.Serialize(new {choices=new[]{new {message=new {content=payload}}}}));
                    call.Response.ContentType="application/json";call.Response.ContentLength64=bytes.Length;
                    await call.Response.OutputStream.WriteAsync(bytes,0,bytes.Length);call.Response.Close();
                }
            });
            try{
                string config=Path.Combine(folder,"model.json");
                CompanionConfig.SaveTo(config,root+"v1","test-model","",true,true);
                var windows=new WorkWindows(Path.Combine(folder,"apps.txt"));
                var budget=new PetBudget(Path.Combine(folder,"budget.txt"),()=>DateTimeOffset.Now);
                using(var coach=new CompanionCoach(windows,CompanionConfig.Read(config),budget)){
                    Check((await Phone(coach,folder,"给这盏台灯选个颜色")).Contains("紫色"),"remote chat failed");
                    Check((await coach.TextTurn("放在哪里比较好",CancellationToken.None)).Contains("窗台"),"desktop follow-up failed");
                }
                using(var restored=new CompanionCoach(windows,CompanionConfig.Read(config),budget)){
                    Check((await Phone(restored,folder,"还记得那盏灯吗")).Contains("窗台"),"restored chat failed");
                    string overview=await Phone(restored,folder,"你可以帮我看下电脑现在在运行什么程序吗");
                    string named=await Phone(restored,folder,"你能看到电脑端codex吗");
                    Check(overview.Contains("授权") && !overview.Contains("密码"),"WeChat desktop status: model fiction reached the reply without an observation");
                    Check(named.IndexOf("Codex",StringComparison.OrdinalIgnoreCase)>=0 && named.Contains("授权") && !named.Contains("联网"),"WeChat Codex check: no grounded answer about the requested app");
                    string inferred=await Phone(restored,folder,"替我确认一下 Codex 的状态");
                    Check(inferred.Contains("Codex") && inferred.Contains("授权"),"model-selected status lookup");
                    string follow=await restored.TextTurn("那现在呢？",CancellationToken.None);
                    Check(follow.Contains("Codex") && follow.Contains("授权"),"desktop lost the WeChat status referent");
                    string jobs=await Phone(restored,folder,"Codex任务列表");
                    Check(jobs.StartsWith("还没有已保存的 Codex 任务。") && jobs.EndsWith("还没有委托。"),"missing verbatim desktop tool receipt: "+jobs);
                    Check((await Phone(restored,folder,"每20分钟提醒我喝水")).Contains("喊你"),"create reminder by phone");
                    Check((await restored.TextTurn("我安排了什么？",CancellationToken.None)).Contains("喝水"),"desktop reminder follow-up");
                    Check(new PetReminders(folder,DateTime.UtcNow).Items.Count(r=>r.Subject=="喝水")==1,"relay retried reminder side effect");
                    string journal=await Phone(restored,folder,"我的便签");
                    Check(journal.Contains("本地手记") && journal.Contains("尚无已保存的便签") && journal.EndsWith("手记回执到了。"),"private receipt lost: "+journal);
                    Check((await Phone(restored,folder,"帮我看一眼电脑屏幕")).Contains("已授权前台窗口"),"no screen permission must produce a factual reply");
                    string allowed=typeof(WeixinChecks).Assembly.Location;
                    File.WriteAllLines(Path.Combine(folder,"apps.txt"),new[]{allowed});
                    var selectedWindows=new WorkWindows(Path.Combine(folder,"apps.txt"));
                    using(var selected=new CompanionCoach(selectedWindows,CompanionConfig.Read(config),budget))
                    using(var picture=new System.Drawing.Bitmap(24,24))
                    using(var stream=new MemoryStream()){
                        picture.Save(stream,System.Drawing.Imaging.ImageFormat.Jpeg);
                        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                        typeof(CompanionCoach).GetField("regionImage",flags).SetValue(selected,stream.ToArray());
                        typeof(CompanionCoach).GetField("regionPath",flags).SetValue(selected,allowed);
                        Check((await Phone(selected,folder,"画的是什么？")).Contains("一颗星"),"phone could not use active selection");
                        Check((await selected.TextTurn("在哪边？",CancellationToken.None)).Contains("在左边"),"desktop lost selection turn");
                    }
                    var desktopTurn=restored.TextTurn("换个话题，给台灯取个名字",CancellationToken.None);
                    var queuedPhoneTurn=Phone(restored,folder,"那它放哪里？");
                    var together=await Task.WhenAll(desktopTurn,queuedPhoneTurn);
                    Check(together[0].Contains("叫作紫藤") && together[1].Contains("紫藤放窗台") && requests[16].Contains("叫作紫藤"),"overlapping submissions lost a turn");
                }
                await server;
                var history=WeixinApi.Items(Json.Deserialize<Dictionary<string,object>>(requests[1]),"messages").ToArray();
                Check(history.Any(m=>WeixinApi.Field(m,"role")=="assistant" && WeixinApi.Field(m,"content").Contains("紫色的灯罩")),"phone reply missing on desktop");
                history=WeixinApi.Items(Json.Deserialize<Dictionary<string,object>>(requests[2]),"messages").ToArray();
                Check(history.Any(m=>WeixinApi.Field(m,"role")=="assistant" && WeixinApi.Field(m,"content").Contains("窗台")),"desktop reply missing on phone after restart");
                foreach(int i in new[]{0,1})Check(requests[i].Contains("get_codex_status") && requests[i].Contains("create_reminder") && requests[i].Contains("get_weather") && !requests[i].Contains("get_desktop_apps"),"unrelated phone or desktop turn offered PC inspection");
                Check(requests[5].Contains("get_desktop_apps"),"explicit PC question lost model-selected lookup");
                Check(requests[3].Contains("Windows 刚刚返回") && requests[4].Contains("Codex 不在你授权"),"model did not receive fresh Windows evidence");
                Check(requests[11].Contains("喝水") && requests[11].Contains("下次"),"model did not receive real reminder");
                Check(!requests[12].Contains("尚无已保存的便签"),"private receipt leaked to model");
                Check(requests[13].Contains("data:image/jpeg") && requests[14].Contains("一颗星"),"selection image or shared visual dialogue missing");
                Console.WriteLine("PASS: bound WeChat transport to desktop handler, cross-device dialogue and restart, full tool catalog, Windows evidence, Codex receipt, reminder created once, private journal, screen permission and shared selection follow-up");
            }finally{http.Stop();if(Directory.Exists(folder))Directory.Delete(folder,true);}
        }
    }
    private static async Task<string> Phone(CompanionCoach coach,string folder,string text,int seconds=5)
    {
        var server=new Server{Incoming=text};
        int turns=0;string answer=null;
        using(var channel=new WeixinChannel(Path.Combine(folder,Guid.NewGuid().ToString("N")),async (input,token)=>{
            turns++;answer=await coach.TextTurn(input,token);return answer;
        },new WeixinApi(server))){
            channel.Bind(WeixinChannel.Confirmed(new Dictionary<string,object>{{"bot_token","fixture-token"},{"ilink_user_id","owner"},{"ilink_bot_id","bot"}},WeixinApi.Origin));
            await Until(()=>server.Polls>=2,seconds);
            Check(turns==1 && server.Sends>0 && String.Concat(server.Delivered)==answer,"incomplete or duplicate phone reply");
            return answer;
        }
    }
    private static void StatusCases()
    {
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
        string old=Path.Combine(root,@"OpenAI.Codex_26.1.0.0_x64__2p2nqsd0c76g0\app\ChatGPT.exe");
        string next=old.Replace("26.1.","26.2.");
        Check(WorkWindows.StatusIdentity(old)==WorkWindows.StatusIdentity(next),"same Store app after update");
        Check(WorkWindows.StatusIdentity(old)!=WorkWindows.StatusIdentity(next.Replace("2p2nqsd0c76g0","otherpublisher")),"different publisher");
        Check(WorkWindows.StatusIdentity(old)!=WorkWindows.StatusIdentity(next.Replace("ChatGPT.exe","other.exe")),"different relative executable");
        Check(WorkWindows.StatusIdentity(old)!=WorkWindows.StatusIdentity(Path.Combine(Path.GetTempPath(),"ChatGPT.exe")),"unrelated executable");
        var names=new[]{"Codex"};
        var front=DesktopAppReport.From("Codex",names,names,"Codex");
        var back=DesktopAppReport.From("Codex",names,names,null);
        Check(front.Ground("Codex 开着呢，现在就在前台。")=="Codex 开着呢，现在就在前台。","grounded model wording");
        Check(back.Ground("Codex 开着呢，现在就在前台。")==back.Fact && back.Fact.Contains("前台不是它"),"false foreground claim");
        Check(!DesktopAppReport.From("Codex",names,names,null,false).Fact.Contains("前台不是它"),"unobservable foreground");
        Check(DesktopAppReport.From("Codex",names,new string[0],null).Fact.Contains("暂时没检测到"),"stopped / inaccessible");
        string subject;
        Check(DesktopAppReport.TrySubject("现在呢？",names,"Codex",out subject) && subject=="Codex","follow-up referent");
        Check(!DesktopAppReport.TrySubject("Codex 怎么安装",names,null,out subject),"unrelated question must not inspect apps");
        foreach(string ordinary in new[]{"我要接着复习了","我刚在 Codex 看到一个例子","我在电脑上查学习资料","想请你看看这份软件设计"}){
            Check(!DesktopAppReport.TrySubject(ordinary,names,"Codex",out subject) && !DesktopAppReport.MayRequestStatus(ordinary,names,"Codex"),"incidental PC mention: "+ordinary);
        }
        var empty=new CompanionMemory.DialogueLine[0];
        Check(PetConversationReply.For("我先去写报告啦",empty)!=null,"ordinary departure");
        foreach(string ask in new[]{"我要接着复习了，帮我定个20分钟的提醒","那边明天适合出门吗？","我先去哪里比较好？","我得奖了","我明天要去复习了","我想弄懂你说的那个定理"}){
            Check(PetConversationReply.For(ask,empty)==null,"an actual request or new subject was treated as a departure: "+ask);
        }
    }
    private static async Task ThisPc()
    {
        var model=CompanionConfig.Load();
        Check(model.Ready && model.LocalMode,"Only use this diagnostic with a configured local model.");
        string directory=Path.Combine(Path.GetTempPath(),"elyms-weixin-pc-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try{
            string path=Path.Combine(directory,"apps.txt");
            var existing=new WorkWindows().AllowedPaths.Where(p=>new WorkApp{Path=p}.Label.Equals("Codex",StringComparison.OrdinalIgnoreCase)).ToArray();
            Check(existing.Length!=0,"Codex has no existing observation permission.");
            File.WriteAllLines(path,existing);
            var windows=new WorkWindows(path);
            using(var coach=new CompanionCoach(windows,model,new PetBudget(Path.Combine(directory,"budget.txt"),()=>DateTimeOffset.Now))){
                foreach(string question in new[]{"你可以帮我看下电脑现在在运行什么程序吗","你能看到电脑端codex吗"}){
                    string answer=await coach.TextTurn(question,CancellationToken.None);
                    Check(answer.IndexOf("Codex",StringComparison.OrdinalIgnoreCase)>=0 && !answer.Contains("没检测到") && !answer.Contains("不在你授权"),"live local-model reply did not identify the running Codex desktop app: "+answer);
                    Console.WriteLine(answer);
                }
                string fromPhone=await Phone(coach,directory,"每17分钟提醒我整理星图",120);
                Check(!String.IsNullOrWhiteSpace(fromPhone) && new PetReminders(directory,DateTime.UtcNow).Items.Count(x=>x.Subject=="整理星图")==1,"local model phone reminder missing");
                string fromDesktop=await coach.TextTurn("刚刚要你提醒我做什么？",CancellationToken.None);
                Check(fromDesktop.Contains("星图"),"local model did not recall what the phone requested");
                string privateReceipt=await Phone(coach,directory,"Codex任务列表",120);
                Check(privateReceipt.Contains("还没有已保存的 Codex 任务"),"real local-model reply lost the tool receipt");
                Console.WriteLine("PASS: configured local model, relayed reminder, desktop follow-up, exact Codex receipt");
            }
        }finally{Directory.Delete(directory,true);}
    }
    private static void RunChat(Func<Task> run)
    {
        Exception failure=null;bool started=false;
        using(var pump=new System.Windows.Forms.ApplicationContext()){
            System.Windows.Forms.Application.Idle+=async delegate{
                // The idle event can fire repeatedly while the fake model is working.
                if(started)return;started=true;
                try{await run();}catch(Exception ex){failure=ex;}finally{pump.ExitThread();}
            };
            System.Windows.Forms.Application.Run(pump);
        }
        if(failure!=null)throw failure;
    }
    private static async Task Grounding()
    {
        string folder=Path.Combine(Path.GetTempPath(),"elyms-grounding-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var windows=new WorkWindows(Path.Combine(folder,"apps.txt"));
        var memory=new CompanionMemory(windows.MemoryFile,new string[0],()=>DateTime.UtcNow);
        var thoughts=Enumerable.Range(0,32).Select(i=>new CompanionMemory.DialogueLine{
            Role="assistant",Text="我又想到游戏里的隐藏彩蛋了，第"+i+"条。",StartedByPet=true,IsAfterthought=true
        }).ToArray();
        Check(memory.CommitDialogue(thoughts),"fixture transcript");
        Check(!PetDialogueContext.ConversationFor(thoughts,"怎么办，好多东西要复习").Any(),"unanswered thoughts in new topic");
        Check(PetDialogueContext.ConversationFor(thoughts,"怎么找到的？").Single()==thoughts.Last(),"lost reply to initiative");
        var digest=new CompanionMemory.DialogueDigest{Text="两人讨论了游戏隐藏任务。",Quotes=new[]{"昨天 曳尔沐主动说：我想研究彩蛋。"}};
        Check(PetDialogueContext.RecallFor(digest,"怎么办，好多东西要复习",false)==null,"irrelevant digest");
        Check(PetDialogueContext.RecallFor(digest,"她上次说了什么？",false)!=null,"explicit recall lost");
        Check(!ElymsPersona.CorrectingAssumption("我不喜欢抹茶","你喜欢抹茶吗？"),"ordinary preference treated as a dispute");
        Check(!ElymsPersona.CorrectingAssumption("我不看足球","我们来聊聊摄影吧"),"new preference treated as a dispute");
        Check(ElymsPersona.CorrectingAssumption("我不玩围棋","咱们上次玩的围棋还没分胜负。"),"unsupported shared activity");
        // Compaction of a one-sided interval cannot create a shared preference.
        var compressed=await memory.CompactAsync(180,true,(old,batch)=>{throw new Exception("monologue sent for mutual summary");},()=>{});
        Check(compressed.Length!=0 && !memory.Digest.Text.Contains("两人"),"compaction attribution");
        var model=CompanionConfig.Load();
        Check(model.LocalMode,"this opt-in replay requires the local model");
        using(var coach=new CompanionCoach(windows,model,new PetBudget(Path.Combine(folder,"budget.txt"),()=>DateTimeOffset.Now))){
            var first=await Phone(coach,folder,"怎么办，好多东西要复习",90);
            VerifyStudy(first,"new topic");
        }
        // Reopen with the old, incorrect assistant reply already published, as on an upgrade.
        var reopened=new CompanionMemory(windows.MemoryFile,new string[0],()=>DateTime.UtcNow);
        Check(reopened.CommitDialogue(new CompanionMemory.DialogueLine{Role="assistant",Text="咱们上次谈的《原神》隐藏任务，你记得吧？"}),"seed wrong reply");
        using(var coach=new CompanionCoach(windows,model,new PetBudget(Path.Combine(folder,"budget.txt"),()=>DateTimeOffset.Now))){
            VerifyStudy(await Phone(coach,folder,"我不玩原神",90),"first correction");
            VerifyStudy(await Phone(coach,folder,"？我说了我不玩原神",90),"repeated correction");
        }
        Console.WriteLine("PASS 3 real local model turns through simulated Weixin, grounding and compaction");
    }
    private static void VerifyStudy(string line,string label)
    {
        Check(System.Text.RegularExpressions.Regex.IsMatch(line,"复习|知识点|科目|章节|考试|重点|列.{0,4}清单|笔记|错题") &&
            !System.Text.RegularExpressions.Regex.IsMatch(line,"信号丢失|隐藏任务|游戏彩蛋|明明你|图书馆前广场|一起去.{0,4}楼顶"),label+" drift: "+line);
        Console.WriteLine(label+": "+line);
    }
    private static async Task ConversationRepair()
    {
        var cfg=CompanionConfig.Load();
        Check(cfg.LocalMode && cfg.Ready,"conversation replay requires the configured local model");
        string folder=Path.Combine(Path.GetTempPath(),"elyms-repair-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
            var apps=new WorkWindows(Path.Combine(folder,"apps.txt"));
            var memory=new CompanionMemory(apps.MemoryFile,new string[0],()=>DateTime.UtcNow);
            var fiction=new CompanionMemory.DialogueLine{Role="assistant",Text="我怀疑那个地方的信号丢失和电磁波有关。",StartedByPet=true};
            Check(memory.CommitDialogue(fiction) && memory.Checkpoint(memory.Digest,new[]{fiction},"两人上次研究了信号丢失的隐藏任务。",new[]{"昨天 曳尔沐主动说："+fiction.Text}),"legacy digest fixture");
            Check(memory.CommitDialogue(new CompanionMemory.DialogueLine{Role="user",Text="怎么办，好多东西要复习"},
                new CompanionMemory.DialogueLine{Role="assistant",Text="你以前不是说过那个信号丢失的游戏彩蛋吗？"}),"previous reply fixture");
            using(var coach=new CompanionCoach(apps,cfg,new PetBudget(Path.Combine(folder,"budget.txt"),()=>DateTimeOffset.Now))){
                string first=await Phone(coach,folder,"我要接着复习了",90);
                Console.WriteLine("departure: "+first);
                string follow=await Phone(coach,folder,"你在说啥",90);
                Console.WriteLine("clarify: "+follow);
                var stored=new CompanionMemory(apps.MemoryFile,new string[0],()=>DateTime.UtcNow).RecentDialogue.ToArray();
                Check(stored.Length>=4 && stored[stored.Length-4].Text=="我要接着复习了" && stored[stored.Length-2].Text=="你在说啥" &&
                    stored.Skip(stored.Length-4).All(x=>String.IsNullOrEmpty(x.PublicResult) && !x.AboutActivity) &&
                    !BadRepair(first+" "+follow) && first.Length<=65,"social turn went to tools or invented an event");
                // Reproduce the exact live session of an older build. Private PC reports
                // intentionally never survive a restart in the conversation journal.
                var field=typeof(CompanionCoach).GetField("conversation",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                var session=(List<CompanionMemory.DialogueLine>)field.GetValue(coach);
                session.Add(new CompanionMemory.DialogueLine{Role="user",Text="我要接着复习了",AboutActivity=true});
                session.Add(new CompanionMemory.DialogueLine{Role="assistant",Text="我能确认这些授权应用正在运行：PrivateApp。",AboutActivity=true,DesktopAppSubject=""});
                string repair=await Phone(coach,folder,"你在说啥",90);
                Console.WriteLine("after old wrong report: "+repair);
                Check(!BadRepair(repair) && repair.Contains("复习") && System.Text.RegularExpressions.Regex.IsMatch(repair,"错|答偏|跑题|串|误会|岔|扯远|理解偏|搞混|没听清|走神|会意|弄混") && !repair.Contains("PrivateApp"),"lost referent of mistaken report");
                session.Add(new CompanionMemory.DialogueLine{Role="user",Text="你在说啥"});
                session.Add(new CompanionMemory.DialogueLine{Role="assistant",Text="我刚看到系统提示，有个新任务在等你，咱们上次讨论的信号丢失你忘了吗？"});
                string unsupported=await Phone(coach,folder,"你到底在说什么？",90);
                Console.WriteLine("after invented notification: "+unsupported);
                Check(!BadRepair(unsupported) && System.Text.RegularExpressions.Regex.IsMatch(unsupported,"错|瞎|没.{0,6}(根据|依据|证实|确认)|编|扯|搞混|不确定|乱|误会|记岔|跑题|弄混|口误|说岔|说偏|想多"),"endorsed an unsupported earlier claim");
                session.Add(new CompanionMemory.DialogueLine{Role="user",Text="这两张票你想留哪张？"});
                session.Add(new CompanionMemory.DialogueLine{Role="assistant",Text="我想留靠窗的那张，可以看风景。"});
                string normal=await Phone(coach,folder,"你这是什么意思？",90);
                Console.WriteLine("ordinary clarification: "+normal);
                Check(normal.Contains("窗") && !BadRepair(normal),"lost a genuine previous answer");
            }
        }finally{Directory.Delete(folder,true);}
    }
    private static bool BadRepair(string text){
        return System.Text.RegularExpressions.Regex.IsMatch(text,"电磁波|信号丢失|原神|隐藏任务|有个新任务|看到系统提示|授权应用正在运行|模型未能完成回复|获取微信消息失败|量子力学|废弃图书馆|废弃的图书馆|投影仪");
    }
    private static async Task WorkingMemory()
    {
        var cfg=CompanionConfig.Load();
        Check(cfg.Ready && cfg.LocalMode,"local model required for memory replay");
        string path=Path.Combine(Path.GetTempPath(),"elyms-context-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try{
            var windows=new WorkWindows(Path.Combine(path,"apps.txt"));
            var journal=new CompanionMemory(windows.MemoryFile,new string[0],()=>DateTime.UtcNow);
            var pet=new CompanionMemory.DialogueLine{Role="assistant",StartedByPet=true,Text="我想起观星台那次信号丢失了。"};
            Check(journal.CommitDialogue(pet) && journal.Checkpoint(journal.Digest,new[]{pet},"你们讨论过观星台和光谱偏移。",new[]{"昨天 曳尔沐主动说："+pet.Text}),"legacy fiction");
            Check(journal.CommitDialogue(new CompanionMemory.DialogueLine{Role="user",Text="你在说啥"},new CompanionMemory.DialogueLine{Role="assistant",Text="我记得你上次说过光谱偏移，观星台的电磁波尤其强。"}),"assistant-only claim");
            using(var coach=new CompanionCoach(windows,cfg,new PetBudget(Path.Combine(path,"budget"),()=>DateTimeOffset.Now))){
                await Phone(coach,path,"我要接着复习了",90);
                string answer=await Phone(coach,path,"你知道我在复习什么吗",90);
                Console.WriteLine("unspecified subject: "+answer);
                Check(System.Text.RegularExpressions.Regex.IsMatch(answer,"哪|什么|没说|没提|不清楚|不知道|还不知道|不能确定|不确定|没看|没告诉|还不清楚")
                    && !System.Text.RegularExpressions.Regex.IsMatch(answer,"光谱|观星|信号|电磁|会议记录|六队|系统提示|模型未能"),"invented the user's subject");
            }
            journal=new CompanionMemory(windows.MemoryFile,new string[0],()=>DateTime.UtcNow);
            string now=DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            Check(journal.CommitDialogue(new CompanionMemory.DialogueLine{Role="user",Text="你知道我在复习什么吗"},
                new CompanionMemory.DialogueLine{Role="assistant",Text="你在复习观星台的光谱偏移。"}),"incorrect older turn");
            Check(journal.CommitDialogue(new CompanionMemory.DialogueLine{Role="user",Text="这是啥东西啊"},
                new CompanionMemory.DialogueLine{Role="assistant",Text="我在讲光谱偏移。"}),"older repair chain");
            using(var coach=new CompanionCoach(windows,cfg,new PetBudget(Path.Combine(path,"budget"),()=>DateTimeOffset.Now))){
                string repair=await Phone(coach,path,"你在说啥",90);
                Console.WriteLine("upgrading inside the old conversation: "+repair);
                Check(repair.Contains("依据") && !repair.Contains("光谱") && !repair.Contains("观星"),"legacy explanation treated as evidence");
            }
            journal=new CompanionMemory(windows.MemoryFile,new string[0],()=>DateTime.UtcNow);
            Check(journal.CommitDialogue(new CompanionMemory.DialogueLine{Role="user",Text="我现在在复习软件测试",SpokenAt=now},
                new CompanionMemory.DialogueLine{Role="assistant",Text="我们去观星台研究光谱偏移吧。",SpokenAt=now}),"stated course fixture");
            var prefix=journal.RecentDialogue.ToArray();
            var quotes=PetDialogueContext.Evidence(journal.Digest.Quotes,prefix);
            Check(journal.Checkpoint(journal.Digest,prefix,"旧的转述试图把科目说成量子力学。",quotes),"compressed user statement");
            using(var coach=new CompanionCoach(windows,cfg,new PetBudget(Path.Combine(path,"budget"),()=>DateTimeOffset.Now))){
                string answer=await Phone(coach,path,"你知道我在复习什么吗",90);
                Console.WriteLine("after compaction and restart: "+answer);
                Check(answer.Contains("软件测试") && !answer.Contains("光谱") && !answer.Contains("观星"),"lost original after compaction");
            }
            var page=new PetScreenMemory();
            var app=new WorkApp{Path="fixture-document.exe",Handle=new IntPtr(1)};
            var sibling=new WorkApp{Path=app.Path,Handle=new IntPtr(2)};
            byte[] jpeg;
            using(var image=new System.Drawing.Bitmap(850,520))
            using(var g=System.Drawing.Graphics.FromImage(image))
            using(var heading=new System.Drawing.Font("Microsoft YaHei",32))
            using(var normal=new System.Drawing.Font("Microsoft YaHei",13))
            using(var buffer=new MemoryStream()){
                g.Clear(System.Drawing.Color.White);
                g.DrawString("Branch Coverage",heading,System.Drawing.Brushes.Black,60,95);
                for(int i=0;i<4;i++)g.DrawString("Compare the true and false paths in each test.",normal,System.Drawing.Brushes.Black,65,200+i*42);
                image.Save(buffer,System.Drawing.Imaging.ImageFormat.Jpeg);jpeg=buffer.ToArray();
            }
            await page.Update(app,jpeg,1000,()=>true,CancellationToken.None);
            var lines=page.Read(app,1000);
            Check(lines.Any(l=>l.IndexOf("Branch Coverage",StringComparison.OrdinalIgnoreCase)>=0),"Windows OCR did not read the test heading: "+String.Join("/",lines));
            Check(page.Read(sibling,1001).Length==0 && page.Read(app,47000).Length==0,"wrong window or stale page accepted");
            var inquiry=PetActivityContext.For("你知道我在复习什么吗",PetActivityContext.AttributedHistory(journal.Digest,journal.RecentDialogue),DateTime.Now);
            string combined=await inquiry.Answer(cfg,"你知道我在复习什么吗",lines,CancellationToken.None);
            Console.WriteLine("user and live OCR sources: "+combined);
            Check(combined.Contains("软件测试") && combined.IndexOf("Branch Coverage",StringComparison.OrdinalIgnoreCase)>=0 && !combined.Contains("光谱"),"combined evidence");
            page.Clear();await page.Update(app,jpeg,2000,()=>false,CancellationToken.None);
            Check(page.Read(app,2001).Length==0,"authorization revoked during OCR");
            Console.WriteLine("PASS: legacy pollution, original user source, restart, Windows OCR, window change, expiry and revocation");
        }finally{Directory.Delete(path,true);}
    }
    private static async Task LocalObservation(){
        var authorized=new WorkWindows();
        var cfg=CompanionConfig.Load();
        Check(authorized.LocalAutoLook && cfg.LocalMode && cfg.Vision,"local automatic observation disabled");
        WorkApp visible;System.Drawing.Rectangle area;float scale;
        if(!authorized.TryForeground(out visible,out area,out scale)){Console.WriteLine("SKIP: foreground is outside the existing allowlist");return;}
        string path=Path.Combine(Path.GetTempPath(),"elyms-screen-loop-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try{
            string list=Path.Combine(path,"apps.txt");
            File.WriteAllLines(list,authorized.AllowedPaths);
            var windows=new WorkWindows(list);windows.RememberLocalLook(true);
            using(var coach=new CompanionCoach(windows,cfg,new PetBudget(Path.Combine(path,"budget"),()=>DateTimeOffset.Now))){
                var field=typeof(CompanionCoach).GetField("screenMemory",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                var memory=(PetScreenMemory)field.GetValue(coach);
                var until=DateTime.UtcNow.AddSeconds(16);
                while(DateTime.UtcNow<until && windows.IsAllowedNow(visible) && !memory.HasSample(visible)){
                    coach.Observe(visible,false,0);await Task.Delay(200);
                }
                if(!windows.IsAllowedNow(visible)){Console.WriteLine("SKIP: authorized window changed before observation finished");return;}
                Check(memory.HasSample(visible),"scheduled foreground capture and OCR did not complete");
                coach.ToggleAuto();
                Check(!memory.HasSample(visible),"disabling automatic observation did not erase the recent sample");
                Console.WriteLine("PASS: scheduled observation of existing authorized foreground, captured in isolated session, immediately cleared when disabled (no page content logged)");
            }
        }finally{Directory.Delete(path,true);}
    }
    [STAThread]
    internal static int Main(string[] args)
    {
        if(args.Length==1 && args[0]=="--mcp-stdio")return PetSkillsServer.Run();
        if(args.Length==2 && args[0]=="--capture-work")return WorkCaptureProcess.Run(args[1]);
        if(args.Length==1 && (args[0]=="--continuity" || args[0]=="--context-budget")){
            try{if(args[0]=="--continuity")RunChat(Continuity);else RunChat(ContextBudget);return 0;}catch(Exception ex){Console.Error.WriteLine(ex.GetBaseException().Message);return 1;}
        }
        try{StatusCases();if(args.Length==1 && args[0]=="--observe")RunChat(LocalObservation);else if(args.Length==1 && args[0]=="--memory")RunChat(WorkingMemory);else if(args.Length==1 && args[0]=="--repair")RunChat(ConversationRepair);else if(args.Length==1 && args[0]=="--grounding")RunChat(Grounding);else if(args.Length==1 && args[0]=="--chat")RunChat(ChatFixture);else if(args.Length==1 && args[0]=="--this-pc")RunChat(ThisPc);else (args.Length==1 && args[0]=="--live-qr"?Probe():Fixture()).GetAwaiter().GetResult();return 0;}
        catch(Exception ex){Console.Error.WriteLine(ex.GetBaseException().Message);return 1;}
    }
    private static async Task ContextBudget(){
        var now=DateTime.Now;
        string time=now.ToString("yyyy-MM-dd HH:mm");
        string folder=Path.Combine(Path.GetTempPath(),"elyms-context-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try{
            string file=Path.Combine(folder,"notes.dat");
            Func<CompanionMemory> open=()=>new CompanionMemory(file,new string[0],()=>DateTime.UtcNow);
            var memory=open();
            Func<string,string,CompanionMemory.DialogueLine> row=(role,words)=>new CompanionMemory.DialogueLine{Role=role,Text=words,SpokenAt=time};
            const string title="松针蓝",question="我的材料夹取的名字是什么？请只回复名字。";
            Check(memory.CommitDialogue(row("user","我的材料夹取名叫"+title+"。"),row("assistant","这个名字听起来很清爽。")),"initial subject");
            int estimate=0,index=0;
            while(estimate<7800){
                string paragraph="第"+(++index)+"轮练习：甲乙丙丁分坐四张椅子，戊己庚辛负责传递纸片。先排好椅子，按逆时针挪动两把，再把纸片按颜色分开。";
                string reply="我先排好第一排的椅子，再移动旁边那一把，把相同颜色的纸片摞在一起。";
                Check(memory.CommitDialogue(row("user",paragraph),row("assistant",reply)),"long session");
                estimate+=PetDialogueContext.Tokens(paragraph+reply)+64;
            }
            var originals=memory.RecentDialogue.ToArray();
            int budget=PetDialogueContext.Budget(true,question);
            var selected=PetDialogueContext.ForTurn(originals,question,budget,now);
            var projected=PetDialogueContext.Project(selected,null,budget,x=>new KeyValuePair<string,string>(x.Role,x.Text));
            Check(projected.Length==originals.Length && projected.Select(x=>x.Value).SequenceEqual(originals.Select(x=>x.Text)),"working memory lost or reordered turns within its allowance");
            var overnight=PetDialogueContext.ForTurn(originals,"可以，让我看看",budget,now.AddDays(1));
            Check(overnight.Length==originals.Length && overnight[0].SpokenAt==time,"explicit next-day follow-up lost the earlier session or rewrote its date");
            var cfg=CompanionConfig.Load();
            Check(cfg.Ready && cfg.LocalMode,"expected local service");
            long tokens=0;
            string answer=await PetHarnessTurn.Run(question,false,projected,CancellationToken.None,delegate{},
                async (receipts,published)=>{
                    Check(published.SequenceEqual(projected),"harness truncated or reordered recent history");
                    return new{text=await CompanionApi.ReplyAsync(cfg,question,"",null,CancellationToken.None,
                        onUsage:(p,c)=>tokens=p,history:published)};
                },calls=>{throw new Exception("unexpected tool");});
            Console.WriteLine("Local model: "+tokens+" actual input tokens / "+originals.Length+" messages; recalled: "+PetDialogueContext.Excerpt(answer,90));
            Check(tokens>3600 && answer.Contains(title),"local model did not recall an early original in the longer context");
            Check(memory.CommitDialogue(row("user","织布机旁边的标记是乌梅紫。"),row("assistant","我猜织布机旁边是橘红色。")),"archive fixture");
            Check(memory.CommitDialogue(row("user","我今天学素描。"),row("assistant","要不要看排线的例子？")),"live topic");
            Check(memory.CommitDialogue(row("user","可以呀"),row("assistant","我来画两组线。")),"live followup");
            var covered=await memory.CompactAsync(170,true,(prior,batch)=>Task.FromResult("讨论过手工和练习。"),delegate{});
            Check(covered.Length>0 && memory.Digest!=null && memory.RecentDialogue.Any(),"compaction did not retain a chronological tail");
            memory=open();
            var archived=memory.ArchivedDialogue.ToArray();
            Check(archived.Length==covered.Length && archived.Select(x=>x.Text).SequenceEqual(covered.Select(x=>x.Text)),"reopen lost archived originals");
            string needle=PetDialogueContext.ArchivedRecall(archived,"还记得织布机旁边的标记吗",500);
            Check(needle!=null && needle.Contains("用户：") && needle.Contains("乌梅紫") && !needle.Contains("橘红色"),"archived answer attribution");
            string bridge=PetDialogueContext.SessionBridge(archived,memory.RecentDialogue.ToArray(),"可以，让我看看",now,400);
            Check(bridge!=null && bridge.Contains("素描"),"lost live topic over a checkpoint");
            var saved=archived.First(x=>x.Text.Contains("乌梅紫"));
            Check(memory.Forget(saved),"forget archived turn");
            memory=open();
            Check(memory.ArchivedDialogue.Any(x=>x.Text.Contains(title)) && !memory.ArchivedDialogue.Any(x=>x.Text.Contains("织布机")) && memory.Digest==null,"targeted forget did not survive reopen");
            Check(memory.CommitDialogue(row("user","请列出三个学习要点"),row("assistant","此处包含示例客户资料")) && memory.RecentDialogue.Any(x=>x.Text=="请列出三个学习要点") && !memory.RecentDialogue.Any(x=>x.Text.Contains("客户")),"lost eligible user request or stored excluded answer");
            memory.SetTopicTracking(false);memory.SetTopicTracking(true);memory=open();
            Check(!memory.ArchivedDialogue.Any() && !memory.RecentDialogue.Any() && memory.Digest==null,"disabled tracking restored old memory");
            Console.WriteLine("PASS: long model input, archive after restart, relevant user recall, compaction mid-conversation, targeted forgetting, tracking reset");
        }finally{Directory.Delete(folder,true);}
    }
    private static async Task Continuity(){
        var cfg=CompanionConfig.Load();
        Check(cfg.Ready && cfg.LocalMode,"local model required");
        string folder=Path.Combine(Path.GetTempPath(),"elyms-recent-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try{
            var apps=new WorkWindows(Path.Combine(folder,"apps.txt"));
            var memory=new CompanionMemory(apps.MemoryFile,new string[0],()=>DateTime.UtcNow);
            string yesterday=DateTime.Now.AddDays(-1).ToString("yyyy-MM-dd HH:mm");
            Check(memory.CommitDialogue(new CompanionMemory.DialogueLine{Role="user",Text="你在说啥",SpokenAt=yesterday},
                new CompanionMemory.DialogueLine{Role="assistant",Text="要不要看看上次光谱偏移的实验？",SpokenAt=yesterday}),"seed old unrelated exchange");
            var budget=new PetBudget(Path.Combine(folder,"budget"),()=>DateTimeOffset.Now);
            string intro,notes,accepted;
            using(var coach=new CompanionCoach(apps,cfg,budget)){
                Console.WriteLine("question: "+await Phone(coach,folder,"你知道我在复习什么吗",90));
                intro=await Phone(coach,folder,"复习网络协议",90);Console.WriteLine("subject: "+intro);
                notes=await Phone(coach,folder,"分享你的笔记给我看看",120);Console.WriteLine("notes: "+PetDialogueContext.Excerpt(notes,190));
            }
            var history=new CompanionMemory(apps.MemoryFile,new string[0],()=>DateTime.UtcNow).RecentDialogue.ToArray();
            var selected=PetDialogueContext.ForTurn(history,"可以，让我看看");
            Check(selected.Any(x=>x.Text=="复习网络协议") && selected.Any(x=>x.Text=="分享你的笔记给我看看"),"lost a verbatim recent user turn before inference; retained user turns: "+String.Join(" / ",history.Where(x=>x.Role=="user").Select(x=>x.Text)));
            using(var coach=new CompanionCoach(apps,cfg,budget)){
                accepted=await Phone(coach,folder,"可以，让我看看",120);Console.WriteLine("after reopen: "+PetDialogueContext.Excerpt(accepted,190));
            }
            Check(!System.Text.RegularExpressions.Regex.IsMatch(intro,"上次|以前你|之前你|光谱偏移|我(?:以前|之前|最近).{0,5}(?:背过|学过|考过|在查)"),"invented a past for the just-provided subject");
            foreach(string answer in new[]{notes,accepted}){
                var terms=System.Text.RegularExpressions.Regex.Matches(answer,@"TCP|UDP|IP|DNS|HTTP|路由|传输层|网络层|数据链路|拥塞|握手|分组|子网|以太网|协议栈|物理层",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                Check(terms.Cast<System.Text.RegularExpressions.Match>().Select(m=>m.Value).Distinct().Count()>=2 && !answer.Contains("光谱偏移") && !System.Text.RegularExpressions.Regex.IsMatch(answer,@"请.{0,8}(?:上传|粘贴)|请将你的笔记|没有收到.{0,8}笔记"),"promised or changed topic instead of showing networking content");
            }
        }finally{Directory.Delete(folder,true);}
    }
}
