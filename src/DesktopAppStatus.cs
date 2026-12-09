using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// Only read application identities. Never use titles, command lines or screen pixels here.
internal sealed partial class WorkWindows
{
    private static readonly string storeRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps")+Path.DirectorySeparatorChar;
    private static readonly Regex packagePath=new Regex(@"^(?<name>[^\\_]+)_\d+\.\d+\.\d+\.\d+_(?<suffix>[^\\]+)\\(?<exe>.+)$",RegexOptions.CultureInvariant);
    internal static string StatusIdentity(string path)
    {
        if(!path.StartsWith(storeRoot,StringComparison.OrdinalIgnoreCase))return path;
        var m=packagePath.Match(path.Substring(storeRoot.Length));
        // Preserve publisher, architecture, package name and the exact relative executable.
        return m.Success?storeRoot+m.Groups["name"].Value+"_*_"+m.Groups["suffix"].Value+"\\"+m.Groups["exe"].Value:path;
    }
    internal IEnumerable<string> AuthorizedAppNames()
    {
        return AllowedPaths.Select(p=>new WorkApp{Path=p}.Label).Distinct(StringComparer.OrdinalIgnoreCase);
    }
    internal DesktopAppReport ReadAppReport(string subject)
    {
        var permitted=AllowedPaths.ToArray();
        var identities=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(string path in permitted)identities[StatusIdentity(path)]=new WorkApp{Path=path}.Label;
        var running=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        IntPtr front=GetForegroundWindow();uint frontPid=0;
        if(front!=IntPtr.Zero)GetWindowThreadProcessId(front,out frontPid);
        string frontLabel=null;
        int session;using(var self=Process.GetCurrentProcess())session=self.SessionId;
        foreach(string exe in permitted.Select(Path.GetFileNameWithoutExtension).Distinct(StringComparer.OrdinalIgnoreCase)){
            Process[] candidates;
            try{candidates=Process.GetProcessesByName(exe);}
            catch(Win32Exception){return DesktopAppReport.Unavailable(subject);}
            catch(InvalidOperationException){return DesktopAppReport.Unavailable(subject);}
            foreach(var p in candidates){
                using(p)try{
                    if(p.SessionId!=session)continue;
                    string live=Exe((uint)p.Id),label;
                    if(live==null || !identities.TryGetValue(StatusIdentity(live),out label))continue;
                    running.Add(label);
                    if((uint)p.Id==frontPid)frontLabel=label;
                }catch(InvalidOperationException){/* The process has exited. */}
                catch(Win32Exception){/* No observation for inaccessible processes. */}
            }
        }
        return DesktopAppReport.From(subject,identities.Values,running,frontLabel,frontPid!=0);
    }
}

internal sealed class DesktopAppReport
{
    private static readonly Regex overview=new Regex(@"(?:运行|开着|打开着?|在用|使用|前台|后台).{0,7}(?:哪些|什么|哪个|啥).{0,4}(?:应用|软件|程序|窗口|进程)|(?:什么|哪些|哪个|啥).{0,5}(?:应用|软件|程序|窗口|进程).{0,8}(?:开着|运行|打开|在用|前台)|(?:前台|当前活动)窗口.{0,4}(?:是啥|是什么|是哪个)|(?:电脑|桌面).{0,6}(?:都开了啥|开了什么|开了哪些)");
    private static readonly Regex namedState=new Regex(@"(?:能|可以|能不能|有没有|是否|能否)?(?:看[到见]|看得[到见])|(?:在|还在|正在|有没有|是否|有没).{0,4}(?:运行|打开|开着|启动|前台|后台)|(?:开着|运行着|运行中|打开了?|启动了?|还在|在前台|在后台)(?:吗|没|了没|没有|么|嘛|呢|[？?])",RegexOptions.IgnoreCase);
    private static readonly Regex follow=new Regex(@"^(?:(?:那|所以|那么)?(?:现在|这会儿|此刻|它)(?:呢|哪|吗|还在吗|还开着吗)?|再(?:帮我)?(?:查查|看一眼|看下|查一遍))[？?。！!\s]*$");
    private static readonly Regex informational=new Regex(@"如果|假如|假设|怎么(?:样)?(?:安装|使用|打开|启动|运行)|如何|教程|是什么意思|是什么软件|是什么程序|为什么");
    private static readonly Regex askStatus=new Regex(@"[？?]|(?:吗|没|没有|么|呢)[。！!\s]*$|(?:帮我|请你|请|替我|你能|你可以|能不能|想知道|能否|有没有|是否|确认|检查|查一下|查查|看看|看下|看一下)");
    // Allow the model to resolve loosely phrased requests about this PC. A stale
    // report or a tool call proposed by the model cannot grant access on its own.
    internal static bool MayRequestStatus(string text,IEnumerable<string> allowed,string previous)
    {
        if(informational.IsMatch(text))return false;
        bool pc=Regex.IsMatch(text,@"(?:电脑|桌面|前台|后台|程序|进程|应用|软件|窗口)") ||
            allowed.Concat(new[]{"Codex"}).Any(n=>!String.IsNullOrWhiteSpace(n) && text.IndexOf(n,StringComparison.OrdinalIgnoreCase)>=0);
        bool status=Regex.IsMatch(text,@"状态|在不在|在跑|开着|在运行|跑着|启动|开没开|前台|后台|进程|在用什么|打开了什么|开了啥");
        return askStatus.IsMatch(text) && ((pc && status) ||
            (previous!=null && Regex.IsMatch(text,@"它|那个(?:编辑器|应用|软件|窗口|程序)") && namedState.IsMatch(text)));
    }
    internal static bool TrySubject(string text,IEnumerable<string> allowed,string previous,out string subject)
    {
        subject=null;
        if(informational.IsMatch(text))return false;
        var names=allowed.Concat(new[]{"Codex"}).Where(n=>!String.IsNullOrWhiteSpace(n))
            .OrderByDescending(n=>n.Length).ToArray();
        string named=names.FirstOrDefault(n=>text.IndexOf(n,StringComparison.OrdinalIgnoreCase)>=0);
        if(named!=null && askStatus.IsMatch(text) && (namedState.IsMatch(text) || (previous!=null && Regex.IsMatch(text,@"呢[？?。！!\s]*$")))){
            subject=named;return true;
        }
        if(overview.IsMatch(text)){subject="";return true;}
        if(previous!=null && follow.IsMatch(text.Trim())){subject=previous;return true;}
        return false;
    }
    internal string Subject {get;private set;}
    internal string Fact {get;private set;}
    internal string Alternative {get;private set;}
    private string supportedWording;
    internal string Evidence {get{return "Windows 刚刚返回的应用状态。请用自然的中文告诉鉴定师实际结果，只说已核实的应用与前台状态。没有读取窗口内容，也没有执行电脑操作。\n"+Fact;}}
    internal static DesktopAppReport Unavailable(string subject)
    {
        return new DesktopAppReport{Subject=subject??"",Fact="Windows 这次没有返回可核对的程序状态，我暂时确认不了。"};
    }
    internal static DesktopAppReport From(string subject,IEnumerable<string> allowed,IEnumerable<string> running,string foreground,bool knownFront=true)
    {
        var names=allowed.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var open=running.OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
        string app=names.FirstOrDefault(n=>String.Equals(n,subject,StringComparison.OrdinalIgnoreCase));
        var report=new DesktopAppReport{Subject=app??subject??""};
        if(!String.IsNullOrEmpty(subject)){
            string label=app??subject;
            if(app==null){
                report.Fact=label+" 不在你授权观察的应用里，我没法确认它现在有没有开。";
                report.Alternative="要查 "+label+"，得先在桌宠的「允许观察的应用」里勾选它。";
            }else if(!open.Contains(app,StringComparer.OrdinalIgnoreCase)){
                report.Fact="刚查了，暂时没检测到 "+app+" 在运行。";
                report.Alternative="在你授权的应用里，我这次没查到正在运行的 "+app+"。";
            }else if(String.Equals(app,foreground,StringComparison.OrdinalIgnoreCase)){
                report.Fact=app+" 正在运行，现在就在前台。这次只查了应用状态。";
                report.Alternative="看到了，"+app+" 开着，当前的前台窗口就是它。我这次没读窗口里的内容。";
                report.supportedWording=RunningWording(app,@"(?:(?:现在|目前|当前)?(?:就)?在前台|是(?:当前|现在)的前台窗口)");
            }else if(!knownFront){
                report.Fact=app+" 正在运行，这次没能确认前台窗口。";
            }else{
                report.Fact=app+" 正在运行，当前前台不是它。这次只查了应用状态。";
                report.Alternative="你电脑上的 "+app+" 开着。现在它不在前台，我这次没读窗口里的内容。";
                report.supportedWording=RunningWording(app,@"(?:(?:现在|目前|当前)?不在前台|(?:现在|目前|当前)?在后台)");
            }
        }else if(names.Length==0){
            report.Fact="你还没授权我观察任何应用，我查不到电脑上正在运行哪些程序。";
            report.Alternative="我能查你授权的应用。现在列表是空的，可以在桌宠的「允许观察的应用」里勾选。";
        }else if(open.Length==0){
            report.Fact="我刚查了，暂时没检测到已授权的应用在运行。";
            report.Alternative="这次没查到正在运行的授权应用。其他程序我看不到。";
        }else{
            string list=String.Join("、",open);
            string focus=foreground==null?"当前前台没有可确认的授权应用。":"当前在前台的是 "+foreground+"。";
            report.Fact="我能确认这些授权应用正在运行："+list+"。"+focus;
            report.Alternative="在你允许我查看的应用里，"+list+" 开着。"+focus;
        }
        return report;
    }
    // Accept ordinary model wording for confirmed states, but no additional machine claims.
    private static string RunningWording(string app,string focus)
    {
        return @"^(?:(?:嗯|看到了|查到了|能看到|看得到)[，,！!。 ]*)?(?:你电脑上的\s*)?"+Regex.Escape(app)+
            @"\s*(?:确实|现在|目前)?(?:正在运行|在运行|开着|已经打开|还开着)(?:呢|啦|了|哦)?(?:[，,。；; ]+(?:它)?"+focus+
            @")?[。！!~～\s]*$";
    }
    internal string Ground(string candidate)
    {
        string line=(candidate??"").Trim();
        if(line==Alternative || (line.Length<=180 && supportedWording!=null && Regex.IsMatch(line,supportedWording,RegexOptions.IgnoreCase)))return line;
        return Fact;
    }
}
