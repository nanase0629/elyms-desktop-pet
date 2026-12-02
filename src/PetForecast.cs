using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed class PetForecast
{
    internal string City,Fact;
    internal DateTime Day;
    private static readonly Regex WeatherWords=new Regex(@"降[雨雪温水]|下(?:大|小|中|阵|暴)?[雨雪]|[飘积暴阵大中小]雪|雪(?:天|花|粒|景)|有雪|多云|阴天|晴(?:天|朗|间)|雷雨|暴雨|阵雨|小雨|大雨|中雨|冰雹|结冰|霜冻|雨夹雪|飘雨|放晴|转[晴阴]|有雨|气温|降水|摄氏|零下|[零一二三四五六七八九十\d]+\s*(?:°\s*[CF]|度[冷热]?)|天气预报|天气.{0,6}(?:冷|热|凉|暖|晴|阴)|(?:今天|明天|后天|周末|今晚|明早|外面|屋外|窗外|这边).{0,8}(?:很冷|很热|会冷|会热|有雾|刮风|凉快|变冷|变热|是晴|是阴)|rain(?:ing|y)?\b|snow(?:ing|fall|y)?\b|forecast\b",RegexOptions.IgnoreCase);
    internal static bool HasClaim(string line){return !String.IsNullOrWhiteSpace(line) && WeatherWords.IsMatch(line);}
    internal static string ExplicitDay(string input){
        bool tomorrow=Regex.IsMatch(input,"明天|明日|明早|明晚"),today=Regex.IsMatch(input,"今天|今日|今晚");
        return tomorrow==today?null:tomorrow?"tomorrow":"today";
    }
    internal bool MatchesDay(DateTime now,string requested){
        bool tomorrow=Fact.Contains("明天（");
        return Day==now.Date.AddDays(tomorrow?1:0) && (requested==null || requested==(tomorrow?"tomorrow":"today"));
    }
    internal static PetForecast Read(string city,string requested,string report){
        if(String.IsNullOrWhiteSpace(report))return null;
        var m=Regex.Match(report,@"^(?<place>[^\r\n（）]{1,140})\s+(?<when>今天|明天)（(?<date>\d{4}-\d\d-\d\d)）(?<rest>[^。\r\n]+)");
        DateTime day;
        if(!m.Success || !DateTime.TryParseExact(m.Groups["date"].Value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day) ||
            !m.Groups["rest"].Value.Contains("°C") || !report.Contains("Open-Meteo"))return null;
        bool tomorrow=requested=="tomorrow" || requested=="明天";
        if(m.Groups["when"].Value!=(tomorrow?"明天":"今天"))return null;
        string name=PetUserProfile.Place(city);
        int province=name.IndexOf('省');if(province>=0)name=name.Substring(province+1);
        if(name.Length==0 || (Regex.IsMatch(name,@"^[\u3400-\u9fff]+$") && !m.Groups["place"].Value.Contains(name)))return null;
        return new PetForecast{City=city,Day=day,Fact=m.Value.Trim()+"。"};
    }
    internal static bool Grounded(string line,PetForecast[] actual,PetUserProfile profile,DateTime now,bool unsolicited){
        if(!HasClaim(line))return true;
        foreach(var item in actual){
            if(unsolicited && (profile.City.Length==0 || !profile.SameCity(item.City)))continue;
            string fact=item.Fact.TrimEnd('。');
            if(!item.MatchesDay(now,null) || !line.StartsWith(fact,StringComparison.Ordinal))continue;
            string rest=line.Substring(fact.Length);
            if((rest.Length==0 || "。！？.!? ".Contains(rest[0])) && !HasClaim(rest))return true;
        }
        return false;
    }
    internal static bool AskingForecast(string input){
        if(Regex.IsMatch(input,@"写(?:首|一首|个|一段|诗)|小说|歌词|童话|游戏(?:里|中)|比喻|虚构"))return false;
        return Regex.IsMatch(input,@"天气|气温|预报|会.{0,3}[雨雪]|下(?:雨|雪)|降温|有雨|带伞|多少度|(?:今天|明天|今晚|明早).{0,10}(?:穿什么|穿啥|晒衣服|晾衣服)");
    }
    internal static bool AsksLocalForecast(string input){
        if(!AskingForecast(input))return false;
        return Regex.IsMatch(input,@"我这[里儿边]|我的位置|我住的地方|本地|这[里儿边]的?天气") ||
            Regex.IsMatch(input,@"^(?:帮我|请问|查查|查一下|看看|那|请|你知道|我想知道|省内|[，,\s])*(?:今天|明天|今晚|明早)?的?(?:天气|气温|会下雨|会下雪|要带伞)(?:预报|会|如何|怎么样|怎样|多少度|呢|吗|[？?。！!\s])*$");
    }
    internal static bool NeutralCityQuestion(string reply){
        return Regex.IsMatch(reply,@"哪(?:个|座|一座|一个|里|儿)|具体.{0,4}(?:城市|地点|位置)|什么城市") &&
            !Regex.IsMatch(reply,@"还是|比如|例如|是不是在|是指|要查.{1,8}吗");
    }
}
