using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// The --mcp-stdio entry point shares no pet settings, journal, screen data or API key.
internal sealed class PetSkillsServer
{
    const int MaxLine=65536;
    static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
    static readonly CultureInfo Chinese=CultureInfo.GetCultureInfo("zh-CN");
    static readonly string[] Versions={"2025-11-25","2025-06-18","2025-03-26","2024-11-05"};
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=131072,RecursionLimit=32};
    readonly Func<Uri,string> download;
    readonly Func<DateTimeOffset> utcNow;
    bool negotiated,ready;

    internal PetSkillsServer(Func<Uri,string> download,Func<DateTimeOffset> utcNow)
    {
        this.download=download;
        this.utcNow=utcNow;
    }

    internal static int Run()
    {
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        using(var http=new HttpClient(WeatherTransport()))
        using(var input=new StreamReader(Console.OpenStandardInput(),new UTF8Encoding(false,true),true,4096))
        using(var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true,NewLine="\n"}) {
            http.Timeout=TimeSpan.FromSeconds(8);
            http.MaxResponseContentBufferSize=131072;
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Elyms-Pet-Weather/1.0");
            var server=new PetSkillsServer(uri=>http.GetStringAsync(uri).GetAwaiter().GetResult(),()=>DateTimeOffset.UtcNow);
            try {server.Serve(input,output);return 0;}
            catch(IOException){return 1;}
            catch(DecoderFallbackException){return 1;}
        }
    }
    internal static int Main(){return Run();}
    static HttpClientHandler WeatherTransport()
    {
        var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,
            AutomaticDecompression=DecompressionMethods.GZip,UseDefaultCredentials=false};
        // .NET Framework's default proxy reads WinINet. Respect an explicitly
        // configured HTTPS_PROXY as well, as the desktop's other CLI tools do.
        string setting=Environment.GetEnvironmentVariable("HTTPS_PROXY")??Environment.GetEnvironmentVariable("ALL_PROXY");
        Uri address;
        if(Uri.TryCreate(setting,UriKind.Absolute,out address) && address.Scheme=="http") {
            var proxy=new WebProxy(new UriBuilder(address){UserName="",Password=""}.Uri);
            if(!String.IsNullOrEmpty(address.UserInfo)) {
                var credentials=address.UserInfo.Split(new[]{':'},2);
                proxy.Credentials=new NetworkCredential(Uri.UnescapeDataString(credentials[0]),
                    credentials.Length==2?Uri.UnescapeDataString(credentials[1]):"");
            }
            proxy.BypassList=(Environment.GetEnvironmentVariable("NO_PROXY")??"").Split(',')
                .Select(rule=>rule.Trim().TrimStart('.')).Where(rule=>rule.Length>0)
                .Select(rule=>rule=="*"?".*":@"^https?://(?:[^/]+\.)?"+Regex.Escape(rule)+@"(?::\d+)?$").ToArray();
            handler.Proxy=proxy;
        }
        return handler;
    }

    sealed class RpcFault:Exception
    {
        internal readonly int Code;
        internal RpcFault(int code,string message):base(message){Code=code;}
    }
    sealed class ToolFault:Exception
    {
        internal ToolFault(string message):base(message){}
    }
    static object Error(object id,int code,string message)
    {
        return new {jsonrpc="2.0",id=id,error=new {code=code,message=message}};
    }
    static object Value(IDictionary<string,object> map,string key)
    {
        object value;return map!=null && map.TryGetValue(key,out value)?value:null;
    }
    internal void Serve(TextReader input,TextWriter output)
    {
        var line=new StringBuilder();
        for(;;) {
            int ch;
            line.Clear();
            bool oversized=false;
            while((ch=input.Read())>=0 && ch!='\n') {
                if(line.Length==MaxLine)oversized=true;
                else line.Append((char)ch);
            }
            if(ch<0 && line.Length==0)return;
            object response=oversized?Error(null,-32700,"Message too large"):Dispatch(line.ToString());
            if(response!=null){output.WriteLine(json.Serialize(response));output.Flush();}
            if(ch<0)return;
        }
    }
    object Dispatch(string line)
    {
        object decoded;
        try {decoded=json.DeserializeObject(line);}
        catch(ArgumentException){return Error(null,-32700,"Invalid JSON");}
        catch(InvalidOperationException){return Error(null,-32700,"Invalid JSON");}
        var request=decoded as IDictionary<string,object>;
        object id=Value(request,"id");
        string method=Value(request,"method") as string;
        if(request==null || (Value(request,"jsonrpc") as string)!="2.0" || String.IsNullOrEmpty(method))
            return Error(null,-32600,"Invalid request");
        if(!request.ContainsKey("id")) {
            if(method=="notifications/initialized" && negotiated)ready=true;
            return null;
        }
        if(!(id is string) && !(id is int) && !(id is long))return Error(null,-32600,"Invalid request ID");
        try {
            var parameters=Value(request,"params") as IDictionary<string,object>;
            if(request.ContainsKey("params") && parameters==null)throw new RpcFault(-32602,"Expected params object");
            object result;
            switch(method) {
                case "initialize":
                    if(negotiated)throw new RpcFault(-32600,"Already initialized");
                    string version=Value(parameters,"protocolVersion") as string;
                    if(String.IsNullOrWhiteSpace(version))throw new RpcFault(-32602,"Expected protocolVersion");
                    negotiated=true;
                    result=new {protocolVersion=Versions.Contains(version)?version:Versions[0],
                        capabilities=new {tools=new {listChanged=false}},serverInfo=new {name="elyms-skills",version="1.0.0"}};
                    break;
                case "ping": result=new Dictionary<string,object>();break;
                case "tools/list":
                    if(!ready)throw new RpcFault(-32002,"Awaiting initialization");
                    if(Value(parameters,"cursor")!=null)throw new RpcFault(-32602,"Invalid cursor");
                    result=new {tools=Tools()};break;
                case "tools/call":
                    if(!ready)throw new RpcFault(-32002,"Awaiting initialization");
                    result=Call(parameters);break;
                default:throw new RpcFault(-32601,"Method not found");
            }
            return new {jsonrpc="2.0",id=id,result=result};
        } catch(RpcFault e){return Error(id,e.Code,e.Message);}
    }
    internal static object[] Tools()
    {
        return new object[]{
            new {name="get_time",description="查询当地日期、星期及准确时间。timezone 默认本机，也接受城市名及常见 IANA 时区标识。",
                inputSchema=new {type="object",properties=new {timezone=new {type="string",maxLength=100}},additionalProperties=false}},
            new {name="get_weather",description="通过 Open-Meteo 查询指定城市今天或明天的天气。city 使用用户所指城市的中英文地名。",
                inputSchema=new {type="object",properties=new {city=new {type="string",minLength=1,maxLength=80},
                    day=new {type="string",@enum=new[]{"today","tomorrow","今天","明天","今日","明日"}}},required=new[]{"city"},additionalProperties=false}}
        };
    }
    static string Argument(IDictionary<string,object> args,string key,string fallback,int max)
    {
        if(!args.ContainsKey(key))return fallback;
        string value=args[key] as string;
        if(String.IsNullOrWhiteSpace(value) || value.Length>max || value.Any(Char.IsControl))
            throw new ToolFault(key+" 参数必须是简短文本。");
        return value.Trim();
    }
    static object ToolResult(string text,bool failed)
    {
        return new {content=new[]{new {type="text",text=text}},isError=failed};
    }
    object Call(IDictionary<string,object> parameters)
    {
        string name=Value(parameters,"name") as string;
        if(name!="get_time" && name!="get_weather")throw new RpcFault(-32602,"Unknown tool");
        var args=new Dictionary<string,object>();
        if(parameters.ContainsKey("arguments")) {
            args=parameters["arguments"] as Dictionary<string,object>;
            if(args==null)throw new RpcFault(-32602,"Expected arguments object");
        }
        try {
            if(args.Keys.Except(name=="get_time"?new[]{"timezone"}:new[]{"city","day"}).Any())
                throw new ToolFault("有未支持的参数，请按工具列出的参数重试。");
            if(name=="get_time")return ToolResult(Time(Argument(args,"timezone","local",100)),false);
            string city=Argument(args,"city","",80),day=Argument(args,"day","today",12);
            bool tomorrow=day=="tomorrow" || day=="明天" || day=="明日";
            if(!tomorrow && day!="today" && day!="今天" && day!="今日")throw new ToolFault("可查询今天或明天的预报。");
            return ToolResult(Weather(city,tomorrow),false);
        } catch(ToolFault e){return ToolResult(e.Message,true);}
          catch(HttpRequestException){return ToolResult("暂时连不上 Open-Meteo，未取得天气数据。",true);}
          catch(InvalidDataException){return ToolResult("天气服务返回的数据无法解码，请稍后再试。",true);}
          catch(IOException){return ToolResult("天气连接中断，稍后可以再查。",true);}
          catch(TaskCanceledException){return ToolResult("Open-Meteo 查询超时，稍后可以再查。",true);}
    }
    static readonly Dictionary<string,string> Zones=BuildZones();
    static Dictionary<string,string> BuildZones()
    {
        var zones=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        string[][] groups={
            new[]{"UTC","GMT","Etc/UTC","协调世界时"},new[]{"China Standard Time","Asia/Shanghai","Asia/Hong_Kong","Asia/Macau","中国","北京","上海","香港","澳门","北京时间"},
            new[]{"Taipei Standard Time","Asia/Taipei","台北","臺北"},new[]{"Tokyo Standard Time","Asia/Tokyo","东京","日本"},
            new[]{"Korea Standard Time","Asia/Seoul","首尔"},new[]{"Singapore Standard Time","Asia/Singapore","新加坡"},
            new[]{"India Standard Time","Asia/Kolkata","新德里","印度"},new[]{"GMT Standard Time","Europe/London","伦敦","英国"},
            new[]{"Romance Standard Time","Europe/Paris","巴黎"},new[]{"W. Europe Standard Time","Europe/Berlin","柏林"},
            new[]{"Eastern Standard Time","America/New_York","America/Toronto","纽约","多伦多"},
            new[]{"Central Standard Time","America/Chicago","芝加哥"},new[]{"Mountain Standard Time","America/Denver","丹佛"},
            new[]{"Pacific Standard Time","America/Los_Angeles","America/Vancouver","洛杉矶","旧金山","温哥华"},
            new[]{"AUS Eastern Standard Time","Australia/Sydney","悉尼"},new[]{"New Zealand Standard Time","Pacific/Auckland","奥克兰"}
        };
        foreach(var group in groups)foreach(var label in group)zones[label]=group[0];
        return zones;
    }
    string Time(string name)
    {
        TimeZoneInfo zone;
        bool local=String.Equals(name,"local",StringComparison.OrdinalIgnoreCase) || name=="本地" || name=="当地";
        if(local)zone=TimeZoneInfo.Local;
        else {
            string windowsName;
            if(!Zones.TryGetValue(name,out windowsName))windowsName=name;
            try {zone=TimeZoneInfo.FindSystemTimeZoneById(windowsName);}
            catch(TimeZoneNotFoundException){throw new ToolFault("未找到这个时区，请指定城市或时区，例如“北京”、“纽约”或 UTC。");}
            catch(InvalidTimeZoneException){throw new ToolFault("系统无法读取这个时区。");}
        }
        DateTimeOffset time=TimeZoneInfo.ConvertTime(utcNow(),zone);
        string label=local?"本地":name;
        if(!label.EndsWith("时间",StringComparison.Ordinal))label+="时间";
        return label+"为 "+time.ToString("yyyy年M月d日 dddd HH:mm:ss",Chinese)+"（UTC"+time.ToString("zzz",Invariant)+"）。";
    }
    Dictionary<string,object> ReadWeatherJson(string url)
    {
        string source=download(new Uri(url));
        try {
            var result=json.DeserializeObject(source) as Dictionary<string,object>;
            if(result!=null && !result.ContainsKey("error"))return result;
        } catch(ArgumentException){} catch(InvalidOperationException){}
        throw new ToolFault("Open-Meteo 返回的数据无法读取，请稍后再试。");
    }
    static bool Number(object value,out double parsed)
    {
        parsed=0;
        return value!=null && !(value is string) && Double.TryParse(Convert.ToString(value,Invariant),NumberStyles.Float,Invariant,out parsed)
            && !Double.IsInfinity(parsed) && !Double.IsNaN(parsed);
    }
    static object At(IDictionary<string,object> row,string key,int index)
    {
        var list=Value(row,key) as IList;
        return list!=null && index>=0 && index<list.Count?list[index]:null;
    }
    static string Condition(object raw)
    {
        double code;
        if(!Number(raw,out code) || code!=Math.Truncate(code))return null;
        switch((int)code) {
            case 0:return "晴";case 1:return "大致晴朗";case 2:return "局部多云";case 3:return "阴";
            case 45:return "有雾";case 48:return "雾凇";case 51:case 53:case 55:return "毛毛雨";
            case 56:case 57:case 66:case 67:return "冻雨";case 61:return "小雨";case 63:return "中雨";case 65:return "大雨";
            case 71:return "小雪";case 73:return "中雪";case 75:return "大雪";case 77:return "雪粒";
            case 80:case 81:case 82:return "阵雨";case 85:case 86:return "阵雪";case 95:case 97:return "雷雨";
            case 96:case 99:return "雷雨伴冰雹";default:return null;
        }
    }
    string Weather(string city,bool tomorrow)
    {
        if(String.IsNullOrEmpty(city) || !city.Any(Char.IsLetter) || !Regex.IsMatch(city,@"^[\p{L}\p{M}\p{Nd}\p{Zs}\-.'’,，]+$") ||
            Regex.IsMatch(city,@"^(?:这里|这儿|我这里|我这儿|当地|本地|附近|所在城市|当前城市|我所在的城市|今天|明天|here|local)$",RegexOptions.IgnoreCase))
            throw new ToolFault("想查哪个城市？请给出城市名，例如“香港”。");
        city=city.Replace('，',',');
        string province=null;
        var qualified=Regex.Match(city,@"^(?<province>[\u3400-\u9fff]{2,8})省\s*(?<city>[\u3400-\u9fff]{2,24})$");
        if(qualified.Success) {
            province=qualified.Groups["province"].Value;
            city=qualified.Groups["city"].Value;
        }
        city=Regex.Replace(city,@"(?<=[\u3400-\u9fff])市(?=,|$)","");
        var geo=ReadWeatherJson("https://geocoding-api.open-meteo.com/v1/search?count=8&language=zh&format=json&name="+Uri.EscapeDataString(city));
        var candidates=Value(geo,"results") as IList;
        if(candidates==null || candidates.Count==0)throw new ToolFault("没有找到这个城市。试试常用城市名，或用逗号附上省州或国家。");
        // Keep the provider's match ranking, skipping mountains, stations and administrative areas.
        var place=candidates.OfType<IDictionary<string,object>>()
            .FirstOrDefault(p=>((Value(p,"feature_code") as string)??"").StartsWith("PPL",StringComparison.Ordinal)
                && (province==null || String.Equals(((Value(p,"admin1") as string)??"").TrimEnd('省'),province,StringComparison.Ordinal)));
        if(place==null && province!=null)throw new ToolFault("在"+province+"省没有找到匹配的"+city+"，请核对省市名。");
        if(place==null)throw new ToolFault("没有找到对应的城市。请提供附近的市镇名。");
        double lat,lon;
        if(!Number(Value(place,"latitude"),out lat) || !Number(Value(place,"longitude"),out lon) || Math.Abs(lat)>90 || Math.Abs(lon)>180)
            throw new ToolFault("天气服务没有返回有效城市坐标。");
        var data=ReadWeatherJson("https://api.open-meteo.com/v1/forecast?latitude="+lat.ToString("0.#####",Invariant)+
            "&longitude="+lon.ToString("0.#####",Invariant)+"&timezone=auto&forecast_days=2&temperature_unit=celsius&current=temperature_2m,weather_code"+
            "&daily=temperature_2m_min,temperature_2m_max,weather_code,precipitation_probability_max");
        var daily=Value(data,"daily") as IDictionary<string,object>;
        var days=Value(daily,"time") as IList;
        double offset;
        if(!Number(Value(data,"utc_offset_seconds"),out offset) || Math.Abs(offset)>14*3600)
            throw new ToolFault("天气服务没有返回当地时区，无法核对预报日期。");
        var local=utcNow().UtcDateTime.AddSeconds(offset);
        string requested=local.Date.AddDays(tomorrow?1:0).ToString("yyyy-MM-dd",Invariant);
        int index=days==null?-1:days.IndexOf(requested);
        double low,high,rain;
        if(index<0 || !Number(At(daily,"temperature_2m_min",index),out low) || !Number(At(daily,"temperature_2m_max",index),out high) || low>high)
            throw new ToolFault("尚未取得当地 "+requested+" 的完整预报。");
        string label=String.Join(" · ",new[]{Value(place,"country") as string,Value(place,"admin1") as string,Value(place,"name") as string}
            .Where(s=>!String.IsNullOrWhiteSpace(s)).Distinct());
        string condition=Condition(At(daily,"weather_code",index));
        string report=(label.Length==0?city:label)+" "+(tomorrow?"明天":"今天")+"（"+requested+"）"+(condition??"预报")+
            "，"+low.ToString("0.#",Invariant)+"～"+high.ToString("0.#",Invariant)+" °C";
        if(Number(At(daily,"precipitation_probability_max",index),out rain) && rain>=0 && rain<=100)
            report+="，全天最高降水概率 "+rain.ToString("0",Invariant)+"%";
        if(!tomorrow) {
            var current=Value(data,"current") as IDictionary<string,object>;
            DateTime sample;
            double temp;
            if(DateTime.TryParseExact(Value(current,"time") as string,"yyyy-MM-dd'T'HH:mm",Invariant,DateTimeStyles.None,out sample)
                && sample.Date==local.Date && Math.Abs((sample-local).TotalMinutes)<=90 && Number(Value(current,"temperature_2m"),out temp))
                report+="。当地 "+sample.ToString("HH:mm",Invariant)+" 约 "+temp.ToString("0.#",Invariant)+" °C";
        }
        return report+"。数据来自 Open-Meteo。";
    }
}
