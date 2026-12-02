using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

// One trusted stdio child per configured server. Requests share that process and
// are serialized; a broken connection is never replayed, especially after tools/call.
internal sealed class PetMcpClient : IDisposable
{
    private const string Modern="2026-07-28", Legacy="2025-11-25";
    private const int FrameLimit=2*1024*1024;
    private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    private readonly string executable,workingDirectory;
    private readonly string[] commandArguments;
    private readonly Dictionary<string,string> environment;
    private readonly string[] credentials;
    private readonly HashSet<string> allowed;
    private readonly int timeoutSeconds;
    private readonly bool showToolErrors;
    private readonly object sync=new object();
    private readonly SemaphoreSlim queue=new SemaphoreSlim(1,1);
    private readonly CancellationTokenSource lifetime=new CancellationTokenSource();
    private readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=FrameLimit,RecursionLimit=64};
    private Wire wire;
    private bool disposed;

    internal PetMcpClient(string executable,string[] arguments,string workingDirectory,IEnumerable<string> allowedTools,
        IDictionary<string,string> environment=null,int timeoutSeconds=120,bool showToolErrors=false)
    {
        if(String.IsNullOrWhiteSpace(executable))throw new ArgumentException("请设置 MCP 服务的可执行文件。");
        if(timeoutSeconds<=0 || timeoutSeconds>86400)throw new ArgumentOutOfRangeException("timeoutSeconds");
        this.executable=executable;this.workingDirectory=workingDirectory;
        commandArguments=arguments==null?new string[0]:(string[])arguments.Clone();
        this.environment=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var secrets=new HashSet<string>(StringComparer.Ordinal);
        if(environment!=null)foreach(var entry in environment) {
            if(String.IsNullOrWhiteSpace(entry.Key) || entry.Key.IndexOfAny(new[]{'=','\0'})>=0 || entry.Value==null)
                throw new ArgumentException("MCP 环境变量设置无效。");
            var reference=Regex.Match(entry.Value,@"^\$\{env:([A-Za-z_][A-Za-z0-9_]*)\}\z");
            string source=reference.Success?reference.Groups[1].Value:entry.Key;
            string value=reference.Success?Environment.GetEnvironmentVariable(source):entry.Value;
            if(value==null)throw new InvalidOperationException("MCP 引用的本机环境变量尚未设置。");
            this.environment[entry.Key]=value;
            if(value.Length!=0 && Regex.IsMatch(entry.Key+" "+source,@"TOKEN|KEY|SECRET|PASSWORD|PASSWD|CREDENTIAL|AUTH|COOKIE",RegexOptions.IgnoreCase))secrets.Add(value);
        }
        credentials=secrets.OrderByDescending(s=>s.Length).ToArray();
        this.allowed=new HashSet<string>(allowedTools??new string[0],StringComparer.Ordinal);
        this.timeoutSeconds=timeoutSeconds;this.showToolErrors=showToolErrors;
    }

    internal async Task<string[]> ListAsync(CancellationToken token)
    {
        var tools=await DescribeAsync(token).ConfigureAwait(false);
        return tools.Select(t=>(string)t["name"]).ToArray();
    }
    internal Task<Dictionary<string,object>[]> DescribeAsync(CancellationToken token)
    {
        return Run((w,ct)=>ListTools(w,ct),token);
    }
    internal Task<string> CallAsync(string tool,IDictionary<string,object> arguments,CancellationToken token)
    {
        if(!allowed.Contains(tool))throw new InvalidOperationException("这个 MCP 工具没有启用。");
        return Run((w,ct)=>{
            if(!ListTools(w,ct).Any(t=>String.Equals((string)t["name"],tool,StringComparison.Ordinal)))
                throw new ToolFailure("服务当前没有提供这个工具。");
            var result=Request(w,"tools/call",new Dictionary<string,object>{{"name",tool},{"arguments",arguments??new Dictionary<string,object>()}},ct);
            object error=Get(result,"isError");
            var blocks=Get(result,"content") as IList;
            if(error is bool && (bool)error) {
                string message="这个工具未能完成请求。请检查参数或服务设置。";
                if(showToolErrors && blocks!=null)foreach(var entry in blocks) {
                    var item=entry as Dictionary<string,object>;
                    var text=Get(item,"text") as string;
                    if((Get(item,"type") as string)!="text" || String.IsNullOrWhiteSpace(text))continue;
                    message=Regex.Replace(Scrub(text.Trim()),@"[\p{C}\p{Zl}\p{Zp}]+"," ");
                    if(message.Length>200)message=message.Substring(0,Char.IsHighSurrogate(message[199])?199:200);
                    break;
                }
                throw new ToolFailure(message);
            }
            var lines=new List<string>();
            if(blocks!=null)foreach(object block in blocks) {
                var item=block as Dictionary<string,object>;
                string text=Get(item,"text") as string;
                if((Get(item,"type") as string)=="text" && !String.IsNullOrWhiteSpace(text))lines.Add(text);
            }
            if(lines.Count!=0)return Scrub(String.Join("\n",lines));
            if(result.ContainsKey("structuredContent"))return json.Serialize(ScrubSchema(result["structuredContent"]));
            if(blocks==null)throw InvalidResponse();
            return blocks.Count==0?"工具执行完成。":"工具返回了非文本内容。";
        },token);
    }

    private async Task<T> Run<T>(Func<Wire,CancellationToken,T> action,CancellationToken token)
    {
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime.Token)) {
            deadline.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            bool entered=false;
            try {
                await queue.WaitAsync(deadline.Token).ConfigureAwait(false);entered=true;
                return await Task.Run(()=>{
                    Wire w;
                    lock(sync) {
                        deadline.Token.ThrowIfCancellationRequested();
                        if(disposed)throw new ObjectDisposedException("PetMcpClient");
                        if(wire!=null && wire.Exited){wire.Close(false);wire=null;}
                        if(wire==null)wire=new Wire(StartInfo());
                        w=wire;
                    }
                    // Killing this particular child also releases a blocked stdin write.
                    using(deadline.Token.Register(()=>w.Close(true))) {
                        try {
                            if(!w.Ready)Negotiate(w,deadline.Token);
                            var value=action(w,deadline.Token);
                            deadline.Token.ThrowIfCancellationRequested();return value;
                        }
                        catch(ToolFailure){throw;}
                        catch(RpcError ex){throw new ToolFailure("MCP 服务拒绝了请求（"+ex.Code+"）。");}
                        catch {
                            lock(sync) {if(wire==w)wire=null;}
                            w.Close(deadline.IsCancellationRequested);
                            throw;
                        }
                    }
                },deadline.Token).ConfigureAwait(false);
            }
            catch(Exception ex) {
                token.ThrowIfCancellationRequested();
                if(disposed || lifetime.IsCancellationRequested)throw new OperationCanceledException(lifetime.Token);
                if(deadline.IsCancellationRequested)throw new TimeoutException("MCP 服务响应超时，已关闭本次连接。");
                if(ex is ToolFailure || ex is SetupFailure)throw;
                if(ex is Win32Exception || ex is FileNotFoundException || ex is DirectoryNotFoundException)
                    throw new InvalidOperationException("未能启动 MCP 服务，请检查可执行文件和工作目录。");
                throw new InvalidOperationException("MCP 连接已中断或服务返回了无效消息。");
            }
            finally {if(entered)queue.Release();}
        }
    }

    private void Negotiate(Wire w,CancellationToken token)
    {
        Dictionary<string,object> discovery=null;
        w.Modern=true;
        try {discovery=Request(w,"server/discover",new Dictionary<string,object>(),token,2200);}
        catch(ProbeTimeout){}
        catch(RpcError ex){
            if(ex.Code==-32022)throw new SetupFailure("这个 MCP 服务要求不同的协议版本。");
        }
        if(discovery!=null && Get(discovery,"supportedVersions") is IList) {
            var versions=(IList)discovery["supportedVersions"];
            if(!versions.Cast<object>().Any(v=>Object.Equals(v,Modern)))throw new SetupFailure("MCP 协议版本不兼容。");
            w.SupportsTools=Get(Get(discovery,"capabilities") as Dictionary<string,object>,"tools")!=null;
        } else {
            w.Modern=false;
            var init=Request(w,"initialize",new Dictionary<string,object>{{"protocolVersion",Legacy},
                {"clientInfo",Identity()},{"capabilities",new Dictionary<string,object>()}},token);
            string version=Get(init,"protocolVersion") as string;
            if(version!=Legacy && version!="2025-06-18" && version!="2025-03-26" && version!="2024-11-05")
                throw new SetupFailure("MCP 协议版本不兼容。");
            w.SupportsTools=Get(Get(init,"capabilities") as Dictionary<string,object>,"tools")!=null;
            w.Send(json.Serialize(new {jsonrpc="2.0",method="notifications/initialized"}));
        }
        w.Ready=true;
    }
    private Dictionary<string,object>[] ListTools(Wire w,CancellationToken token)
    {
        if(!w.SupportsTools)return new Dictionary<string,object>[0];
        var tools=new List<Dictionary<string,object>>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var cursors=new HashSet<string>(StringComparer.Ordinal);
        var args=new Dictionary<string,object>();
        do {
            var result=Request(w,"tools/list",args,token);
            var page=Get(result,"tools") as IList;
            if(page==null)throw InvalidResponse();
            foreach(object entry in page) {
                var tool=entry as Dictionary<string,object>;
                string name=Get(tool,"name") as string;
                if(!allowed.Contains(name) || !seen.Add(name))continue;
                var schema=Get(tool,"inputSchema") as Dictionary<string,object>;
                if(schema==null || (Get(schema,"type") as string)!="object")continue;
                tools.Add(new Dictionary<string,object>{{"name",name},{"description",Scrub(Get(tool,"description") as string??"")},
                    {"inputSchema",credentials.Length==0?schema:ScrubSchema(schema)}});
            }
            var cursor=Get(result,"nextCursor") as string;
            if(String.IsNullOrEmpty(cursor))break;
            if(cursors.Count>=128 || !cursors.Add(cursor))throw InvalidResponse();
            args["cursor"]=cursor;
        } while(true);
        return tools.ToArray();
    }
    private static object Identity(){return new {name="elyms-desktop-pet",version=typeof(PetMcpClient).Assembly.GetName().Version.ToString()};}
    private Dictionary<string,object> Request(Wire w,string method,Dictionary<string,object> args,CancellationToken token,int probeMs=-1)
    {
        token.ThrowIfCancellationRequested();
        if(w.Modern)args["_meta"]=new Dictionary<string,object>{{"io.modelcontextprotocol/protocolVersion",Modern},
            {"io.modelcontextprotocol/clientInfo",Identity()},{"io.modelcontextprotocol/clientCapabilities",new Dictionary<string,object>()}};
        int id=++w.Sequence;
        var elapsed=Stopwatch.StartNew();
        w.Pending=id;
        w.Send(json.Serialize(new {jsonrpc="2.0",id=id,method=method,@params=args}));
        for(;;) {
            int wait=probeMs<0?Timeout.Infinite:Math.Max(0,probeMs-(int)elapsed.ElapsedMilliseconds);
            string line=w.Next(wait,token);
            if(line==null) {w.Pending=0;throw new ProbeTimeout();}
            var packet=json.DeserializeObject(line) as Dictionary<string,object>;
            if((Get(packet,"jsonrpc") as string)!="2.0")throw InvalidResponse();
            object incomingId=Get(packet,"id");
            var reverse=Get(packet,"method") as string;
            if(reverse!=null){
                if(incomingId!=null && !w.Modern) {
                    if(reverse=="ping")w.Send(json.Serialize(new {jsonrpc="2.0",id=incomingId,result=new Dictionary<string,object>()}));
                    else w.Send(json.Serialize(new {jsonrpc="2.0",id=incomingId,error=new {code=-32601,message="Method not supported"}}));
                }
                continue;
            }
            if(!Object.Equals(incomingId,id))continue; // A legacy server can answer the probe after initialization starts.
            w.Pending=0;
            var error=Get(packet,"error") as Dictionary<string,object>;
            if(error!=null){var code=Get(error,"code");throw new RpcError(code is int?(int)code:-32603);}
            var result=Get(packet,"result") as Dictionary<string,object>;
            if(result==null)throw InvalidResponse();
            if(w.Modern && Get(result,"resultType")!=null && !Object.Equals(Get(result,"resultType"),"complete"))
                throw new ToolFailure("该工具需要额外的交互或异步任务支持。");
            return result;
        }
    }
    private static object Get(Dictionary<string,object> map,string key){object v;return map!=null && map.TryGetValue(key,out v)?v:null;}
    private string Scrub(string text)
    {
        foreach(var secret in credentials)text=text.Replace(secret,"〔凭据已隐藏〕");
        return text;
    }
    private object ScrubSchema(object value)
    {
        var obj=value as Dictionary<string,object>;
        if(obj!=null) {
            var result=new Dictionary<string,object>();
            foreach(var item in obj)result[Scrub(item.Key)]=ScrubSchema(item.Value);
            return result;
        }
        var items=value as IList;
        if(items!=null)return items.Cast<object>().Select(ScrubSchema).ToArray();
        return value is string?Scrub((string)value):value;
    }
    private sealed class ProbeTimeout:Exception{}
    private sealed class RpcError:Exception{internal readonly int Code;internal RpcError(int code){Code=code;}}
    private sealed class ToolFailure:InvalidOperationException{internal ToolFailure(string msg):base(msg){}}
    private sealed class SetupFailure:InvalidOperationException{internal SetupFailure(string msg):base(msg){}}
    private static InvalidDataException InvalidResponse(){return new InvalidDataException("MCP 服务发来了无效的协议消息。");}

    private ProcessStartInfo StartInfo()
    {
        var info=new ProcessStartInfo(executable,String.Join(" ",commandArguments.Select(Quote))) {
            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        if(!String.IsNullOrWhiteSpace(workingDirectory))info.WorkingDirectory=workingDirectory;
        info.EnvironmentVariables.Clear();
        foreach(string name in new[]{"SystemRoot","SystemDrive","WINDIR","ComSpec","PATH","PATHEXT","TEMP","TMP",
            "USERPROFILE","HOMEDRIVE","HOMEPATH","APPDATA","LOCALAPPDATA","ProgramData","ProgramFiles",
            "ProgramFiles(x86)","ProgramW6432","CommonProgramFiles","CommonProgramFiles(x86)","PROCESSOR_ARCHITECTURE"}) {
            var value=Environment.GetEnvironmentVariable(name);
            if(value!=null)info.EnvironmentVariables[name]=value;
        }
        foreach(var setting in environment)info.EnvironmentVariables[setting.Key]=setting.Value;
        return info;
    }
    private static string Quote(string value)
    {
        if(value==null || value.IndexOf('\0')>=0)throw new ArgumentException("MCP 启动参数无效。");
        var result=new StringBuilder("\"");int slashes=0;
        foreach(char c in value) {
            if(c=='\\'){slashes++;continue;}
            if(c=='"')result.Append('\\',slashes*2+1);
            else result.Append('\\',slashes);
            result.Append(c);slashes=0;
        }
        return result.Append('\\',slashes*2).Append('"').ToString();
    }
    public void Dispose()
    {
        Wire old;
        lock(sync){if(disposed)return;disposed=true;old=wire;wire=null;}
        lifetime.Cancel();
        if(old!=null)old.Close(true);
    }
    private sealed class Wire
    {
        private readonly Process process;
        private readonly BlockingCollection<string> messages=new BlockingCollection<string>(8);
        private readonly CancellationTokenSource closing=new CancellationTokenSource();
        private readonly object writing=new object();
        private readonly SafeFileHandle job;
        private readonly Stream input;
        private int stopped;
        internal int Sequence;
        internal volatile int Pending;
        internal bool Ready,Modern,SupportsTools;
        internal bool Exited{get{return stopped!=0 || process.HasExited;}}
        internal Wire(ProcessStartInfo start)
        {
            process=Process.Start(start);
            try {
                job=ProcessJob.Attach(process);
                input=process.StandardInput.BaseStream;
                var output=process.StandardOutput.BaseStream;
                var errors=process.StandardError.BaseStream;
                Task.Run(()=>{try {using(errors)errors.CopyTo(Stream.Null);}catch(IOException){}catch(ObjectDisposedException){}});
                Task.Run(()=>ReadOutput(output));
            } catch {Close(false);throw;}
        }
        private void ReadOutput(Stream output)
        {
            try {
                using(var reader=new StreamReader(output,Utf8,false,4096,false)){
                    var frame=new StringBuilder();var chunk=new char[4096];int count;
                    while((count=reader.Read(chunk,0,chunk.Length))!=0) {
                        int start=0;
                        for(int i=0;i<count;i++)if(chunk[i]=='\n') {
                            frame.Append(chunk,start,i-start);
                            if(frame.Length>FrameLimit)throw InvalidResponse();
                            messages.Add(frame.ToString().TrimEnd('\r'),closing.Token);
                            frame.Clear();start=i+1;
                        }
                        frame.Append(chunk,start,count-start);
                        if(frame.Length>FrameLimit)throw InvalidResponse();
                    }
                }
            } catch(IOException){}catch(ObjectDisposedException){}catch(OperationCanceledException){}catch(DecoderFallbackException){}
              catch(InvalidDataException){}
            finally {messages.CompleteAdding();}
        }
        internal string Next(int wait,CancellationToken token)
        {
            string frame;
            if(messages.TryTake(out frame,wait,token))return frame;
            if(messages.IsCompleted)throw new EndOfStreamException();
            return null;
        }
        internal void Send(string line)
        {
            if(line.Length>FrameLimit)throw new ToolFailure("MCP 请求太长。");
            byte[] bytes=Utf8.GetBytes(line+"\n");
            lock(writing){input.Write(bytes,0,bytes.Length);input.Flush();}
        }
        internal void Close(bool requestCancel)
        {
            if(Interlocked.Exchange(ref stopped,1)!=0)return;
            closing.Cancel();
            int active=Pending;
            // A broken server may never drain stdin. Do not put cancellation or shutdown
            // behind a synchronous pipe write on the calling thread.
            Task.Run(()=>{try{
                if(requestCancel && active!=0)Send("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/cancelled\",\"params\":{\"requestId\":"+active.ToString(CultureInfo.InvariantCulture)+"}}");
                if(input!=null)input.Close();
            } catch(IOException){}catch(ObjectDisposedException){}});
            try {if(!process.WaitForExit(180))process.Kill();}catch(InvalidOperationException){}catch(Win32Exception){}
            if(job!=null)job.Dispose();
            process.Dispose();
        }
    }
    // Closing the job reaps helper processes which still own inherited stdio handles.
    private static class ProcessJob
    {
        [StructLayout(LayoutKind.Sequential)] private struct Limits {
            public long processTime,jobTime;public uint flags;public UIntPtr minWorkingSet,maxWorkingSet;
            public uint activeProcesses;public UIntPtr affinity;public uint priority, scheduling;
        }
        [StructLayout(LayoutKind.Sequential)] private struct IoCounts{public ulong reads,writes,others,readBytes,writeBytes,otherBytes;}
        [StructLayout(LayoutKind.Sequential)] private struct Extended{public Limits basic;public IoCounts io;public UIntPtr processMemory,jobMemory,peakProcess,peakJob;}
        [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] private static extern SafeFileHandle CreateJobObject(IntPtr attributes,string name);
        [DllImport("kernel32",SetLastError=true)] private static extern bool SetInformationJobObject(SafeFileHandle job,int kind,ref Extended value,int size);
        [DllImport("kernel32",SetLastError=true)] private static extern bool AssignProcessToJobObject(SafeFileHandle job,IntPtr process);
        internal static SafeFileHandle Attach(Process p)
        {
            var job=CreateJobObject(IntPtr.Zero,null);
            var limits=new Extended();limits.basic.flags=0x2000;
            if(!job.IsInvalid && SetInformationJobObject(job,9,ref limits,Marshal.SizeOf(typeof(Extended))) &&
                AssignProcessToJobObject(job,p.Handle))return job;
            job.Dispose();throw new SetupFailure("未能管理 MCP 服务的子进程。");
        }
    }
}
