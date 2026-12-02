using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal sealed class FlashTariff
{
    internal const int MaximumOutput = 96;
    internal const int ContextWindow = 1048576;
    private const int MaxDocumentBytes = 131072;
    private const string PricingUrl = "https://api-docs.deepseek.com/zh-cn/quick_start/pricing.md";
    private const string SupportedRelease = "DeepSeek-V4.1-Flash-1017";
    private const string CheckFailed = "暂时无法核实 DeepSeek 官方 Flash 的人民币价格或用量边界。";
    private static readonly string[] PriceKinds = {"百万tokens输入 / （缓存命中）","百万tokens输入 / （缓存未命中）","百万tokens输出"};
    private static readonly string[] Periods = {"空闲时段","高峰时段"};
    private static readonly string[] OtherRows = {"BASE URL (OpenAI 格式)","BASE URL (Anthropic 格式)","思考模式","输出长度","功能","并发限制(3)"};
    private static readonly HttpClient Client = MakeClient();
    private readonly decimal inputRate;
    private readonly decimal outputRate;

    private FlashTariff(decimal input, decimal output)
    {
        inputRate = input;
        outputRate = output;
    }

    internal static bool Supports(string endpoint, string model)
    {
        return String.Equals(endpoint, "https://api.deepseek.com/chat/completions", StringComparison.Ordinal)
            && String.Equals(model, "deepseek-flash", StringComparison.Ordinal);
    }

    internal decimal MaximumYuan
    {
        get {return (ContextWindow * inputRate + MaximumOutput * outputRate) / 1000000m;}
    }

    internal bool TryCost(long input, long output, out decimal yuan)
    {
        yuan = 0m;
        if (input <= 0 || output < 0 || output > MaximumOutput || input > ContextWindow - output)
            return false;
        yuan = (input * inputRate + output * outputRate) / 1000000m;
        return true;
    }

    private static HttpClient MakeClient()
    {
        var handler = new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
            PreAuthenticate = false, Credentials = null, SslProtocols = System.Security.Authentication.SslProtocols.Tls12,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        return new HttpClient(handler) {MaxResponseContentBufferSize = MaxDocumentBytes};
    }

    internal static async Task<FlashTariff> FetchAsync(CancellationToken token)
    {
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
        using (var request = new HttpRequestMessage(HttpMethod.Get, PricingUrl))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(9));
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
            request.Headers.Accept.ParseAdd("text/markdown");
            try
            {
                using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseContentRead,
                                                             timeout.Token).ConfigureAwait(false))
                {
                    if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType == null ||
                        !String.Equals(response.Content.Headers.ContentType.MediaType, "text/markdown", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(CheckFailed);
                    byte[] bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (bytes.Length == 0 || bytes.Length > MaxDocumentBytes) throw new InvalidOperationException(CheckFailed);
                    return Parse(new UTF8Encoding(false,true).GetString(bytes));
                }
            }
            catch (OperationCanceledException) {token.ThrowIfCancellationRequested(); throw new InvalidOperationException(CheckFailed);}
            catch (HttpRequestException) {throw new InvalidOperationException(CheckFailed);}
            catch (DecoderFallbackException) {throw new InvalidOperationException(CheckFailed);}
        }
    }

    // Parse only the first-party Markdown model table. An unfamiliar release, dimension,
    // price row, period, currency or missing rate prevents a yuan estimate.
    internal static FlashTariff Parse(string document)
    {
        if (String.IsNullOrWhiteSpace(document) || document.Length > MaxDocumentBytes)
            throw new InvalidOperationException(CheckFailed);
        bool inSection = false, header = false, release = false, context = false;
        var rates = new decimal[3,2];
        foreach (string raw in document.Split('\n'))
        {
            string line = raw.Trim();
            if (line == "## 模型细节") {
                if (inSection) throw new InvalidOperationException(CheckFailed);
                inSection = true;
                continue;
            }
            if (!inSection) continue;
            if (line.StartsWith("## ", StringComparison.Ordinal)) break;
            if (!line.StartsWith("|", StringComparison.Ordinal)) continue;
            string[] cols = line.Trim('|').Split('|');
            if (cols.Length != 5) throw new InvalidOperationException(CheckFailed);
            for (int i = 0; i < cols.Length; i++) cols[i] = cols[i].Trim();
            if (cols[0] == "模型") {
                if (header || cols[3] != "deepseek-flash(1)" || cols[4] != "deepseek-v4-pro")
                    throw new InvalidOperationException(CheckFailed);
                header = true;
            } else if (cols[0] == "模型版本") {
                if (!header || release || cols[3] != SupportedRelease) throw new InvalidOperationException(CheckFailed);
                release = true;
            } else if (cols[0] == "上下文长度") {
                if (!header || context || cols[3] != "1M") throw new InvalidOperationException(CheckFailed);
                context = true;
            } else if (cols[0].StartsWith("价格",StringComparison.Ordinal)) {
                int type = Array.IndexOf(PriceKinds,cols[1]);
                int period = Array.IndexOf(Periods,cols[2]);
                decimal rate;
                if (!header || cols[0] != "价格(2)" || type < 0 || period < 0 || rates[type,period] != 0m ||
                    !Regex.IsMatch(cols[3], @"^[0-9]{1,6}(?:\.[0-9]{1,8})?元$") ||
                    !Decimal.TryParse(cols[3].Substring(0,cols[3].Length-1),NumberStyles.AllowDecimalPoint,
                                      CultureInfo.InvariantCulture,out rate) || rate <= 0m)
                    throw new InvalidOperationException(CheckFailed);
                rates[type,period] = rate;
            } else if (!Regex.IsMatch(cols[0], @"^-+$") && Array.IndexOf(OtherRows,cols[0]) < 0)
                throw new InvalidOperationException(CheckFailed);
        }
        if (!header || !release || !context) throw new InvalidOperationException(CheckFailed);
        foreach (decimal rate in rates) if (rate <= 0m) throw new InvalidOperationException(CheckFailed);
        decimal mostExpensiveInput = Math.Max(Math.Max(rates[0,0],rates[0,1]), Math.Max(rates[1,0],rates[1,1]));
        return new FlashTariff(mostExpensiveInput,Math.Max(rates[2,0],rates[2,1]));
    }
}
