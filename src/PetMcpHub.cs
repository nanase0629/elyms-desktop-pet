using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class PetMcpHub : IDisposable
{
    internal readonly PetReminders Reminders;
    internal readonly PetUserProfile Profile;
    private readonly string configPath,agentFolder,appPath;
    private readonly Dictionary<string,PetMcpClient> clients=new Dictionary<string,PetMcpClient>(StringComparer.Ordinal);
    private PetMcpSettings settings;
    private string configError;
    private PetAgentJobs jobs;
    private readonly Action<string> completed;
    internal PetMcpHub(string folder,Action<string> completed)
    {
        Profile=new PetUserProfile(folder);
        Reminders=new PetReminders(folder,DateTime.UtcNow);
        configPath=Path.Combine(folder,"mcp.json");agentFolder=Path.Combine(folder,"agent-jobs");
        appPath=typeof(PetMcpHub).Assembly.Location;this.completed=completed;
        try{settings=PetMcpSettings.Parse(ReadConfig());}
        catch(Exception){settings=PetMcpSettings.Parse(PetMcpSettings.Empty);configError="MCP 配置没有加载，请到「MCP 与 Codex」检查配置。";}
    }
    private string ReadConfig()
    {
        if(!File.Exists(configPath))return PetMcpSettings.Empty;
        if(new FileInfo(configPath).Length>262144)throw new InvalidDataException();
        return File.ReadAllText(configPath,Encoding.UTF8);
    }
    private void Save(string text)
    {
        var parsed=PetMcpSettings.Parse(text);
        PetMcpSettings.Write(configPath,text);settings=parsed;configError=null;
        foreach(var client in clients.Values)client.Dispose();
        clients.Clear();contextCatalog.Clear();
    }
    private PetAgentJobs Jobs()
    {
        if(jobs==null){jobs=new PetAgentJobs(agentFolder);jobs.Finished+=completed;}
        return jobs;
    }
    internal string PublicJobReceipt(string report)
    {
        var match=Regex.Match(report??"",@"^(?:(?:Codex )?任务 |已委派给 Codex，编号 )([a-f0-9]{10})(?: |：|。)");
        return match.Success?Jobs().PublicStatus(match.Groups[1].Value):null;
    }
    private string ChooseFolder(IWin32Window owner)
    {
        if(configError!=null)return configError;
        using(var f=new FolderBrowserDialog{Description="选择 Codex 任务的工作目录",ShowNewFolderButton=false,SelectedPath=settings.workspace??""}) {
            if(f.ShowDialog(owner)!=DialogResult.OK)return "已取消选择工作目录。";
            var parsed=PetMcpSettings.Parse(ReadConfig());parsed.workspace=f.SelectedPath;
            Save(PetMcpSettings.Json.Serialize(parsed));return "Codex 工作目录已设为 "+f.SelectedPath;
        }
    }
    internal ToolStripMenuItem Menu(IWin32Window owner,Action<string> submit,Action<string> notice,bool sections=false)
    {
        var menu=new ToolStripMenuItem("MCP 与 Codex");
        if(sections)PetMoreMenuStyle.Section(menu,"MCP 技能");
        menu.DropDownItems.Add("查看可用技能",null,delegate {submit("列出MCP工具");});
        menu.DropDownItems.Add("配置 MCP 服务…",null,delegate {
            try{string text=PetMcpSettings.Edit(owner,ReadConfig());if(text!=null){Save(text);notice("MCP 服务配置已生效。");}}
            catch(Exception ex){notice("未能保存 MCP 配置。"+ex.Message);}
        });
        if(sections)PetMoreMenuStyle.Section(menu,"Codex 任务");
        menu.DropDownItems.Add("选择 Codex 工作目录…",null,delegate {try {notice(ChooseFolder(owner));}catch(Exception ex){notice("工作目录未更改。"+ex.Message);}});
        menu.DropDownItems.Add("查看最近的 Codex 任务",null,delegate {submit("Codex任务列表");});
        return menu;
    }
    private PetMcpClient Client(string name)
    {
        PetMcpClient client;
        if(clients.TryGetValue(name,out client))return client;
        if(name=="desk") {
            var network=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string key in new[]{"HTTPS_PROXY","ALL_PROXY","NO_PROXY"}) {
                string value=Environment.GetEnvironmentVariable(key);
                if(!String.IsNullOrWhiteSpace(value))network[key]=value;
            }
            client=new PetMcpClient(appPath,new[]{"--mcp-stdio"},Path.GetDirectoryName(appPath),new[]{"get_time","get_weather"},network,35,true);
        }
        else {
            PetMcpServer server;
            if(configError!=null)throw new InvalidOperationException(configError);
            if(!settings.mcpServers.TryGetValue(name,out server))throw new InvalidOperationException("没有启用名为 "+name+" 的 MCP 服务。");
            client=new PetMcpClient(server.command,server.args,server.cwd??Path.GetDirectoryName(appPath),server.allowedTools,server.env);
        }
        clients.Add(name,client);return client;
    }
    private async Task<string> Catalog(CancellationToken ct)
    {
        var lines=new List<string>();
        foreach(string name in new[]{"desk"}.Concat(settings.mcpServers.Keys).ToArray()) {
            try {var names=await Client(name).ListAsync(ct);lines.Add(name+"　"+(names.Length==0?"没有已启用且可用的工具":String.Join("、",names)));}
            catch(Exception ex){ct.ThrowIfCancellationRequested();lines.Add(name+"　"+ex.Message);}
        }
        if(configError!=null)lines.Add(configError);
        return String.Join("\n",lines)+"\n\n试试「香港明天天气怎么样」「伦敦现在几点」或「让 Codex 给我写一份桌宠测试清单」。";
    }
    private async Task<string> Named(string server,string name,string args,CancellationToken ct)
    {
        Dictionary<string,object> input;
        try{input=PetMcpSettings.Json.Deserialize<Dictionary<string,object>>(args);}
        catch(Exception){throw new InvalidOperationException("参数请写成 JSON 对象，例如 {\"city\":\"香港\"}。");}
        if(input==null)throw new InvalidOperationException("工具参数需要是 JSON 对象。");
        return await Client(server).CallAsync(name,input,ct);
    }
    private async Task<string> Natural(string instruction,CompanionConfig model,string onlyServer,CancellationToken ct)
    {
        if(!model.Ready)return "按名称调用可以直接使用。比如「调用 desk/get_time {}」。自然语言选择扩展工具需要先配置聊天模型。";
        if(configError!=null)throw new InvalidOperationException(configError);
        var descriptions=new List<Dictionary<string,object>>();var owners=new List<string>();
        foreach(string owner in onlyServer!=null?new[]{onlyServer}:new[]{"desk"}.Concat(settings.mcpServers.Keys).ToArray()) {
            Dictionary<string,object>[] available;
            try {available=await Client(owner).DescribeAsync(ct);}
            catch(Exception){ct.ThrowIfCancellationRequested();if(onlyServer!=null)throw;continue;}
            foreach(var original in available) {
                var item=new Dictionary<string,object>(original);object description;
                item["description"]=owner+"/"+item["name"]+"　"+(item.TryGetValue("description",out description)?description:"");
                descriptions.Add(item);owners.Add(owner);
            }
        }
        if(descriptions.Count==0)return "还没有可用的 MCP 工具。";
        var selected=await CompanionApi.ChooseMcpTool(model,instruction,descriptions,ct);
        string server=owners[selected.Key],name=(string)descriptions[selected.Key]["name"];
        string result=await Client(server).CallAsync(name,selected.Value,ct);
        return server+"/"+name+"\n"+result;
    }
    private static readonly Regex NamedTool=new Regex(@"^(?:调用|运行工具|/mcp\s+)[\s：:]*(?<s>[A-Za-z0-9_-]+)/(?<n>[A-Za-z0-9_.-]+)(?:\s*(?<args>\{[\s\S]*\}))?$",RegexOptions.IgnoreCase);
    private static readonly Regex AgentQuery=new Regex(@"^(?:查看|查询|看看|查一下|查|取回|获取|取消|停止)?\s*(?:最近的?)?\s*(?:Codex|agent)\s*(?:的)?\s*(?:任务)?\s*(?<what>进度|状态|结果|列表|取消|停止)?\s*[#：:]?\s*(?<id>[a-f0-9]{10})?$",RegexOptions.IgnoreCase);
    private static readonly Regex AgentStart=new Regex(@"^(?:请(?:你)?\s*)?(?:帮我\s*)?(?:(?:让|叫|交给|派给)\s*(?:Codex|agent)\s*(?:帮我)?\s*|(?:新建|创建|启动)\s*(?:一个|个)?\s*Codex\s*任务\s*|(?:/agent\s+|Codex\s*任务\s*[：:]))[：:\s]*(?<task>[\s\S]+)$",RegexOptions.IgnoreCase);
    private static string TrimChat(string value){return value.Trim().TrimEnd('。','？','?','！','!').TrimEnd();}
    private static readonly Regex Polite=new Regex(@"^(?:(?:曳尔沐|麻烦你|请问|请你|请|帮我|给我|能不能|能否|你知道|查询(?:一下)?|查一?下|看看|告诉我|查查|查)[\s，,]*)+");
    internal static bool RequestsToolCatalog(string text)
    {
        string plain=Polite.Replace(TrimChat(text),"").Trim();
        return Regex.IsMatch(plain,@"^(?:用|使用)(?:一下)?\s*(?:MCP\s*)?(?:技能|工具)[\s：:]*\S",RegexOptions.IgnoreCase);
    }
    internal Func<CancellationToken,Task<string>> Route(string raw,CompanionConfig model,IWin32Window owner,out bool rememberPublicReply)
    {
        string q=TrimChat(raw);
        rememberPublicReply=false;
        if(Regex.IsMatch(q,@"^(?:列出|查看|有哪些|看看)?\s*(?:MCP\s*工具|可用技能|工具列表|MCP\s*技能)(?:列表|有哪些)?$",RegexOptions.IgnoreCase))
            return Catalog;
        var named=NamedTool.Match(raw.Trim());
        if(named.Success){
            string server=named.Groups["s"].Value,tool=named.Groups["n"].Value;
            rememberPublicReply=server=="desk" && (tool=="get_time" || tool=="get_weather") && !CompanionMemory.ContainsSensitiveData(raw);
            return ct=>Named(server,tool,named.Groups["args"].Success?named.Groups["args"].Value:"{}",ct);
        }
        if(Regex.IsMatch(q,@"^(?:选择|设置|更换)\s*Codex\s*(?:任务)?工作目录$",RegexOptions.IgnoreCase))
            return ct=>Task.FromResult(ChooseFolder(owner));
        string agentText=q;
        if(jobs!=null && Regex.IsMatch(q,@"^(?:查看|看看|查询|查一下|查|获取|取回)?(?:任务)?(?:进度|结果|状态)(?:呢)?$"))
            agentText="Codex任务"+Regex.Match(q,@"进度|结果|状态").Value;
        var agent=AgentQuery.Match(agentText);
        if(agent.Success && (agent.Groups["what"].Success || Regex.IsMatch(q,@"任务|取消|停止"))) {
            string id=agent.Groups["id"].Success?agent.Groups["id"].Value:null,action=agent.Groups["what"].Value;
            return ct=>Task.FromResult(Regex.IsMatch(q,@"^取消|^停止") || action=="取消" || action=="停止"?Jobs().Cancel(id):
                action=="列表"?Jobs().Recent():action=="结果" || q.StartsWith("取回")?Jobs().Result(id):Jobs().Status(id));
        }
        var start=AgentStart.Match(raw.Trim());
        if(start.Success) {
            string task=start.Groups["task"].Value.Trim();
            return ct=>{
                if(configError!=null)return Task.FromResult(configError);
                if(String.IsNullOrWhiteSpace(settings.workspace)){ChooseFolder(owner);if(String.IsNullOrWhiteSpace(settings.workspace))return Task.FromResult("选好工作目录后，我就可以把任务交给 Codex。");}
                return Task.FromResult(Jobs().Start(settings.workspace,task));
            };
        }
        string plain=Polite.Replace(q,"").Trim();
        var namedNatural=Regex.Match(plain,@"^(?:用|使用)\s*([a-zA-Z0-9_-]{1,40})\s*[：:\s]\s*(.+)$");
        if(namedNatural.Success && settings.mcpServers.ContainsKey(namedNatural.Groups[1].Value))
            return ct=>Natural(namedNatural.Groups[2].Value,model,namedNatural.Groups[1].Value,ct);
        return null;
    }
    public void Dispose()
    {
        foreach(var client in clients.Values)client.Dispose();clients.Clear();
        if(jobs!=null){jobs.Finished-=completed;jobs.Dispose();}
    }
}
