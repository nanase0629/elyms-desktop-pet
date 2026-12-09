using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static class PetHarnessTurn
{
    private static readonly UTF8Encoding Utf8=new UTF8Encoding(false);
    internal static ProcessStartInfo StartInfo(string script="turn.mjs")
    {
        string root=Path.GetDirectoryName(typeof(PetHarnessTurn).Assembly.Location);
        string folder=Path.Combine(root,"pet-harness-5.0.0");
        if(!Directory.Exists(folder))folder=Path.Combine(root,"pet-harness");
        string node=Path.Combine(folder,"runtime","node.exe");
        if(!File.Exists(node))node=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"nodejs","node.exe");
        if(!File.Exists(node)){
            node=(Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator)
                .Select(p=>p.Trim().Trim('"')).Where(p=>p.Length>0 && Path.IsPathRooted(p))
                .Select(p=>Path.Combine(p,"node.exe")).FirstOrDefault(File.Exists);
        }
        if(!File.Exists(node) || !File.Exists(Path.Combine(folder,script)))
            throw new InvalidOperationException("桌宠的 Harness 运行组件未就绪，请检查安装。");
        var info=new ProcessStartInfo(node,script){
            WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Utf8,StandardErrorEncoding=Utf8
        };
        info.EnvironmentVariables.Clear();
        info.EnvironmentVariables["SystemRoot"]=Environment.GetEnvironmentVariable("SystemRoot");
        return info;
    }
    internal static async Task<string> Run(string input,bool proactive,KeyValuePair<string,string>[] history,CancellationToken token,Action checkActive,
        Func<string[],KeyValuePair<string,string>[],Task<object>> infer,Func<IList,Task<string>> execute)
    {
        checkActive();
        var json=new JavaScriptSerializer{MaxJsonLength=1048576,RecursionLimit=64};
        using(var child=new Process{StartInfo=StartInfo()}){
            child.Start();
            child.BeginErrorReadLine();
            Action stop=delegate{
                try{if(!child.HasExited)child.Kill();}
                catch(InvalidOperationException){}
                catch(System.ComponentModel.Win32Exception){/* Process may have exited after HasExited. */}
            };
            using(token.Register(stop))
            try{
                using(var writer=new StreamWriter(child.StandardInput.BaseStream,Utf8){AutoFlush=true}){
                    await writer.WriteLineAsync(json.Serialize(new{input=input,history=history.Select(x=>new{role=x.Key,text=x.Value}).ToArray(),origin=proactive?"companion-event":"user"}));
                    for(;;){
                        checkActive();
                        var pending=child.StandardOutput.ReadLineAsync();
                        if(pending!=await Task.WhenAny(pending,Task.Delay(15000,token))){
                            token.ThrowIfCancellationRequested();throw new TimeoutException("Harness 未响应桌宠。");
                        }
                        string line=await pending;
                        token.ThrowIfCancellationRequested();
                        if(line==null || line.Length>1048576)throw new InvalidDataException("桌宠与 Harness 的连接中断。");
                        var msg=json.Deserialize<Dictionary<string,object>>(line);
                        string op=msg["op"] as string;
                        object response;
                        if(op=="model"){
                            var receipts=(IList)msg["receipts"];
                            var published=((IList)msg["history"]).Cast<IDictionary<string,object>>()
                                .Select(x=>new KeyValuePair<string,string>((string)x["role"],(string)x["text"])).ToArray();
                            response=await infer(receipts.Cast<string>().ToArray(),published);
                        }else if(op=="execute"){
                            response=new{evidence=await execute(msg["calls"] as IList)};
                        }else if(op=="done"){
                            checkActive();string text=msg["text"] as string;
                            if(String.IsNullOrWhiteSpace(text))throw new InvalidDataException("Harness 没有提交完整回复。");
                            return text;
                        }else throw new InvalidDataException("Harness 未完成本轮对话。");
                        checkActive();
                        await writer.WriteLineAsync(json.Serialize(response));
                    }
                }
            }finally{if(!child.WaitForExit(100))stop();}
        }
    }
}
