using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class WeixinMessage
{
    public string Key,Text,Context,ClientId,Answer;
    public bool Started;
    public int SentCharacters;
}
internal sealed class WeixinSession
{
    public string Token,Owner,Bot,Origin,Cursor;
    public List<WeixinMessage> Inbox=new List<WeixinMessage>();
    public List<string> Seen=new List<string>();
}
internal enum WeixinLinkState { Unbound, Connecting, Online, Replying, Retrying, Attention }
internal sealed class WeixinChannel : IDisposable
{
    private readonly WeixinApi api;
    private readonly string file;
    private readonly Func<string,CancellationToken,Task<string>> reply;
    private CancellationTokenSource listening;
    private WeixinSession session;
    internal event Action Changed;
    internal bool Bound {get{return session!=null;}}
    internal string Status {get;private set;}
    internal WeixinLinkState State {get;private set;}
    internal WeixinChannel(string folder,Func<string,CancellationToken,Task<string>> handler,WeixinApi api)
    {
        file=Path.Combine(folder,"weixin-session-v1.bin");this.api=api;reply=handler;
        Status="尚未绑定";
        if(!File.Exists(file))return;
        try{
            byte[] plain=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
            try{session=Serializer().Deserialize<WeixinSession>(Encoding.UTF8.GetString(plain));}
            finally{Array.Clear(plain,0,plain.Length);}
            Validate(session);
            Start();
        }catch(Exception){session=null;SetStatus(WeixinLinkState.Attention,"无法读取本机绑定记录，请重新扫码。");}
    }
    private static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=8*1024*1024};}
    private static void Validate(WeixinSession s)
    {
        if(s==null || String.IsNullOrEmpty(s.Token) || String.IsNullOrEmpty(s.Bot) || String.IsNullOrEmpty(s.Owner) ||
            s.Inbox==null || s.Seen==null)throw new InvalidDataException("微信未返回完整的本人绑定信息。");
        s.Origin=WeixinApi.Endpoint(s.Origin);
    }
    internal static WeixinSession Confirmed(IDictionary<string,object> data,string origin)
    {
        var address=WeixinApi.Field(data,"baseurl");
        var s=new WeixinSession{Token=WeixinApi.Field(data,"bot_token"),Owner=WeixinApi.Field(data,"ilink_user_id"),
            Bot=WeixinApi.Field(data,"ilink_bot_id"),Origin=address.Length==0?origin:address,Cursor=""};
        Validate(s);return s;
    }
    private void Save(WeixinSession s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        byte[] clear=Encoding.UTF8.GetBytes(Serializer().Serialize(s));
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(temp,ProtectedData.Protect(clear,null,DataProtectionScope.CurrentUser));
            if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
        }finally{Array.Clear(clear,0,clear.Length);if(File.Exists(temp))File.Delete(temp);}
    }
    internal void Bind(WeixinSession next)
    {
        Validate(next);Save(next);Cancel();session=next;Start();
    }
    internal void Unbind()
    {
        if(File.Exists(file))File.Delete(file);
        Cancel();session=null;SetStatus(WeixinLinkState.Unbound,"已解除本机绑定");
    }
    private void Cancel(){if(listening!=null){var old=listening;listening=null;old.Cancel();}}
    private void SetStatus(WeixinLinkState state,string text){
        if(State==state && Status==text)return;
        State=state;Status=text;if(Changed!=null)Changed();
    }
    private async void Start()
    {
        var mine=new CancellationTokenSource();listening=mine;
        try{await Listen(session,mine.Token);}
        catch(OperationCanceledException){}
        catch(Exception ex){if(!mine.IsCancellationRequested)SetStatus(WeixinLinkState.Attention,"本机连接记录无法保存，已暂停接收。请检查磁盘并重启桌宠。 ("+ex.GetType().Name+" / "+ex.HResult.ToString("X8")+")");}
        finally{if(listening==mine)listening=null;mine.Dispose();}
    }
    internal static void AcceptBatch(WeixinSession s,Dictionary<string,object> batch)
    {
        var keys=new HashSet<string>(s.Seen.Concat(s.Inbox.Select(x=>x.Key)),StringComparer.Ordinal);
        foreach(var msg in WeixinApi.Items(batch,"msgs")){
            if(WeixinApi.Field(msg,"message_type")!="1" || WeixinApi.Field(msg,"from_user_id")!=s.Owner ||
                WeixinApi.Field(msg,"group_id").Length!=0 || WeixinApi.Field(msg,"message_state")=="1")continue;
            string to=WeixinApi.Field(msg,"to_user_id");
            if(to!="" && to!=s.Bot)continue;
            var context=WeixinApi.Field(msg,"context_token");
            if(context=="")continue;
            var parts=WeixinApi.Items(msg,"item_list").ToArray();
            var lines=new List<string>();
            foreach(var item in parts){
                object value;
                if(WeixinApi.Field(item,"type")=="1" && item.TryGetValue("text_item",out value)){
                    string line=WeixinApi.Field(value as IDictionary<string,object>,"text");
                    if(!String.IsNullOrWhiteSpace(line))lines.Add(line);
                }
            }
            string text=String.Join("\n",lines).Trim();
            string key=WeixinApi.Field(msg,"message_id");
            if(key=="" || key=="0")key=WeixinApi.Field(msg,"client_id");
            if(key=="")key=WeixinApi.Field(msg,"seq");
            if(key=="" || key=="0"){
                string raw=context+"\n"+WeixinApi.Field(msg,"create_time_ms")+"\n"+Serializer().Serialize(parts);
                using(var sha=SHA256.Create())key=Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(raw)));
            }
            if(!keys.Add(key))continue;
            s.Inbox.Add(new WeixinMessage{Key=key,Context=context,Text=text.Length<=12000?text:"",
                ClientId="elyms-"+Guid.NewGuid().ToString("N"),
                Answer=text.Length==0?"目前微信入口支持文字，可以发一句话给我。":text.Length>12000?"这条消息有些长，请拆成几段发给我。":null});
        }
        string cursor=WeixinApi.Field(batch,"get_updates_buf");
        if(cursor.Length!=0)s.Cursor=cursor;
    }
    private async Task Listen(WeixinSession s,CancellationToken token)
    {
        int retrySeconds=2;
        SetStatus(WeixinLinkState.Connecting,"正在连接微信…");
        while(true){
            token.ThrowIfCancellationRequested();
            int delay;
            try{
                if(s.Inbox.Count==0){
                    var batch=await api.Call(s.Origin,"getupdates",new {get_updates_buf=s.Cursor??"",base_info=WeixinApi.ClientInfo},s.Token,token);
                    token.ThrowIfCancellationRequested();
                    var old=s.Cursor;AcceptBatch(s,batch);
                    if(old!=s.Cursor || s.Inbox.Count>0)Save(s);
                    SetStatus(WeixinLinkState.Online,"已连接 · 可在微信发文字");
                    if(s.Inbox.Count==0)await Task.Delay(600,token);
                }
                while(s.Inbox.Count!=0){
                    var m=s.Inbox[0];
                    if(m.Answer==null){
                        if(m.Started)m.Answer="桌宠在上一条回复完成前中断了，请把那句话再发给我。";
                        else{
                            m.Started=true;Save(s);
                            SetStatus(WeixinLinkState.Replying,"已收到消息 · 正在回复");
                            try{m.Answer=await reply(m.Text,token);}
                            catch(OperationCanceledException){token.ThrowIfCancellationRequested();m.Answer="本次回复已中断，请再试一次。";}
                            catch(Exception){m.Answer="模型暂时没有完成这次回复，请稍后再试。";}
                            token.ThrowIfCancellationRequested();
                            if(String.IsNullOrWhiteSpace(m.Answer))m.Answer="这次没有收到模型正文，请再试一次。";
                        }
                        m.Text=null;Save(s);
                    }
                    // A long tool receipt may span multiple WeChat texts. Resume at the first
                    // unacknowledged part using the same client ID, without running the tool again.
                    while(m.SentCharacters<m.Answer.Length){
                        int offset=m.SentCharacters;
                        int count=Math.Min(1000,m.Answer.Length-offset);
                        if(offset+count<m.Answer.Length && Char.IsHighSurrogate(m.Answer[offset+count-1]))count--;
                        string part=m.Answer.Substring(offset,count);
                        string id=offset==0?m.ClientId:m.ClientId+"-"+offset.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        await api.Call(s.Origin,"sendmessage",new {msg=new {from_user_id="",to_user_id=s.Owner,
                            client_id=id,message_type=2,message_state=2,context_token=m.Context,
                            item_list=new[]{new {type=1,text_item=new {text=part}}}},base_info=WeixinApi.ClientInfo},s.Token,token);
                        token.ThrowIfCancellationRequested();
                        m.SentCharacters+=count;
                        if(m.SentCharacters<m.Answer.Length)Save(s);
                    }
                    s.Inbox.RemoveAt(0);s.Seen.Add(m.Key);
                    if(s.Seen.Count>512)s.Seen.RemoveAt(0);
                    Save(s);SetStatus(WeixinLinkState.Online,"已连接 · 可在微信发文字");
                }
                retrySeconds=2;continue;
            }catch(WeixinAccessException ex){SetStatus(WeixinLinkState.Attention,ex.Message);delay=3600;}
            catch(IOException){throw;}
            catch(UnauthorizedAccessException){throw;}
            catch(CryptographicException){throw;}
            catch(Exception ex){
                token.ThrowIfCancellationRequested();
                SetStatus(WeixinLinkState.Retrying,"微信连接中断，"+retrySeconds+" 秒后重试。"+(ex is InvalidOperationException?ex.Message:""));
                delay=retrySeconds;retrySeconds=Math.Min(60,retrySeconds*2);
            }
            await Task.Delay(TimeSpan.FromSeconds(delay),token);
        }
    }
    public void Dispose(){Cancel();api.Dispose();}
}
