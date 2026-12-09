using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class WeixinApi : IDisposable
{
    internal const string Origin="https://ilinkai.weixin.qq.com";
    internal static readonly object ClientInfo=new {channel_version="3.0.0/elyms-5.16.0",bot_agent="Elyms/5.16.0"};
    private readonly HttpClient client;
    internal WeixinApi(HttpMessageHandler handler=null)
    {
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        client=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false}){
            Timeout=TimeSpan.FromSeconds(85),MaxResponseContentBufferSize=4*1024*1024};
    }
    internal static string Endpoint(string address)
    {
        Uri uri;
        if(!Uri.TryCreate(address,UriKind.Absolute,out uri) || uri.Scheme!="https" || !uri.IsDefaultPort ||
            uri.UserInfo!="" || uri.AbsolutePath!="/" || uri.Query!="" || uri.Fragment!="" ||
            !(uri.Host.EndsWith(".weixin.qq.com",StringComparison.OrdinalIgnoreCase) ||
              uri.Host.EndsWith(".wechat.com",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("微信返回了无法验证的服务地址。");
        return uri.GetLeftPart(UriPartial.Authority);
    }
    internal static string Field(IDictionary<string,object> obj,string name)
    {
        object value;
        return obj!=null && obj.TryGetValue(name,out value)?Convert.ToString(value,CultureInfo.InvariantCulture):"";
    }
    internal static IEnumerable<IDictionary<string,object>> Items(IDictionary<string,object> obj,string name)
    {
        object value;
        var list=obj.TryGetValue(name,out value)?value as IList:null;
        return list==null?Enumerable.Empty<IDictionary<string,object>>():list.OfType<IDictionary<string,object>>();
    }
    internal async Task<Dictionary<string,object>> Call(string origin,string route,object body,string bearer,CancellationToken token)
    {
        var json=new JavaScriptSerializer{MaxJsonLength=4*1024*1024};
        using(var req=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,Endpoint(origin)+"/ilink/bot/"+route)){
            req.Headers.Add("iLink-App-Id","bot");
            req.Headers.Add("iLink-App-ClientVersion","196608");
            if(body!=null){
                var random=new byte[4];
                using(var rng=RandomNumberGenerator.Create())rng.GetBytes(random);
                string uin=BitConverter.ToUInt32(random,0).ToString(CultureInfo.InvariantCulture);
                req.Headers.Add("X-WECHAT-UIN",Convert.ToBase64String(Encoding.ASCII.GetBytes(uin)));
                req.Headers.Add("AuthorizationType","ilink_bot_token");
                req.Content=new StringContent(json.Serialize(body),Encoding.UTF8,"application/json");
            }
            if(bearer!=null)req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
            using(var response=await client.SendAsync(req,token)){
                if(response.StatusCode==HttpStatusCode.Unauthorized || response.StatusCode==HttpStatusCode.Forbidden)
                    throw new WeixinAccessException("微信拒绝了本次连接，请检查账号授权或重新绑定。");
                if(!response.IsSuccessStatusCode)throw new HttpRequestException("微信服务返回 HTTP "+(int)response.StatusCode+"。");
                var data=json.Deserialize<Dictionary<string,object>>(await response.Content.ReadAsStringAsync());
                if(data==null)throw new FormatException("微信服务的回复为空。");
                string ret=Field(data,"ret"),error=Field(data,"errcode");
                if(ret=="-14" || error=="-14")throw new WeixinAccessException("微信会话暂时失效，一小时后自动重试，也可重新绑定。");
                if((ret!="" && ret!="0") || (error!="" && error!="0"))
                    throw new InvalidOperationException("微信服务未接受请求（"+ret+"/"+error+"）。");
                return data;
            }
        }
    }
    public void Dispose(){client.Dispose();}
}
internal sealed class WeixinAccessException : Exception
{
    internal WeixinAccessException(string text):base(text){}
}
