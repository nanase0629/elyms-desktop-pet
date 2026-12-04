using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

internal static class FonsChecks
{
    private const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    private static Assembly app;
    private static object New(string type,params object[] args){return Activator.CreateInstance(app.GetType(type,true),All,null,args,null);}
    private static object Read(object obj,string name){
        var type=obj.GetType();var field=type.GetField(name,All);
        return field!=null?field.GetValue(obj):type.GetProperty(name,All).GetValue(obj,null);
    }
    private static object Call(object obj,string name,params object[] args){
        Type type=obj as Type??obj.GetType();
        return type.GetMethod(name,All).Invoke(obj is Type?null:obj,args);
    }
    private static void Check(bool passed,string label){if(!passed)throw new Exception(label);Console.WriteLine("PASS "+label);}
    private static int Main(string[] args){
        app=Assembly.LoadFrom(Path.GetFullPath(args[0]));
        string folder=Path.Combine(Path.GetTempPath(),"elyms-fons-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try{Accounting(Path.Combine(folder,"journal.bin"));if(args.Length>1 && args[1]=="--local-model")Vision(Path.Combine(folder,"model"));return 0;}
        catch(Exception ex){Console.Error.WriteLine(ex.GetBaseException().Message);return 1;}
        finally{Directory.Delete(folder,true);}
    }
    private static void Accounting(string file){
        var api=app.GetType("CompanionApi");
        Check((string)Call(api,"FonsScreenRemark","这道题我刚做完了。")=="" &&
            (string)Call(api,"FonsScreenRemark","这一步你拆得挺漂亮。")=="这一步你拆得挺漂亮。","screen rewards do not turn the user's coursework into the pet's own experience");
        DateTime start=new DateTime(2026,1,5,23,57,0,DateTimeKind.Local).ToUniversalTime(),now=start;
        Func<DateTime> clock=()=>now;var memory=New("CompanionMemory",file,new string[0],clock);var meter=New("FonsMeter");byte[] hash={1,2,3};
        Action<int,string> frame=(sec,activity)=>{
            now=start.AddSeconds(sec);
            Call(meter,"Observe",memory,(int)Read(meter,"Epoch"),sec*1000L,now,activity,hash,true,true);
        };
        Func<long> balance=()=>(long)Read(Read(memory,"Wallet"),"Balance");
        frame(0,"学习");Check(balance()==0,"a single image earns nothing");
        frame(90,"学习");frame(180,"学习");frame(300,"学习");
        Check(balance()==10 && ((IDictionary)Read(Read(memory,"FonsToday"),"Time")).Contains("学习"),"five confirmed minutes across midnight pay once");
        Check((long)Read(Read(memory,"FonsToday"),"Earned")==10,"earnings attributed to local payout date");
        frame(300,"学习");frame(310,null);frame(360,"学习");Check(balance()==10,"duplicate and entertainment samples do not earn");
        int stale=(int)Read(meter,"Epoch");Call(meter,"Break");
        Check(!(bool)Call(meter,"Observe",memory,stale,400000L,start.AddSeconds(400),"学习",hash,true,true),"reject late response after a window switch");
        frame(420,"学习");frame(760,"学习");Check(balance()==10,"unobserved gap does not earn");
        Check((bool)Call(memory,"OfferFons","学习","鉴定师，给我留一会儿，我陪你把这段读完？"),"publish optional commission");
        Check(((string)Call(memory,"ChangeFonsCommission",true)).Contains("已接取"),"accept commission");
        Check(!(bool)Call(memory,"OfferFons","学习","再来一个？"),"at most one outstanding commission");
        for(int sec=820;sec<=1660;sec+=60)frame(sec,"学习");
        Check(balance()==70 && (string)Read(Read(memory,"CurrentCommission"),"Status")=="已完成","15 minutes pay base and bonus exactly once");
        frame(1720,"学习");Check(balance()==70,"completed commission does not pay again");
        Check((bool)Call(memory,"SetFonsOn",false),"pause saved");frame(1780,"学习");Check(balance()==70,"paused observations do not earn");
        var reopened=New("CompanionMemory",file,new string[0],clock);
        Check((long)Read(Read(reopened,"Wallet"),"Balance")==70 && !(bool)Read(reopened,"FonsOn"),"balance, pause and completion survive restart");
        Check((long)Read(Read(reopened,"Wallet"),"CarryMs")==60000,"remainder survives restart");
        Call(meter,"Pulse",1000L,true);int before=(int)Read(meter,"Epoch");
        Call(meter,"Pulse",8001L,true);Check((int)Read(meter,"Epoch")!=before,"suspend or missed heartbeat breaks continuity");
    }
    private static byte[] Picture(string title,string[] rows){
        using(var bmp=new Bitmap(720,420))using(var g=Graphics.FromImage(bmp))
        using(var header=new Font("Microsoft YaHei UI",23,FontStyle.Bold))using(var body=new Font("Microsoft YaHei UI",16))
        using(var stream=new MemoryStream()){
            g.Clear(Color.WhiteSmoke);g.FillRectangle(Brushes.MidnightBlue,0,0,720,66);
            g.DrawString(title,header,Brushes.White,18,14);
            for(int i=0;i<rows.Length;i++)g.DrawString(rows[i],body,Brushes.Black,28,95+56*i);
            bmp.Save(stream,ImageFormat.Jpeg);return stream.ToArray();
        }
    }
    private static object Result(object o){var task=(Task)o;task.GetAwaiter().GetResult();return Read(task,"Result");}
    private static void Vision(string configPath){
        var cfgType=app.GetType("CompanionConfig");Call(cfgType,"SelectLocal",configPath);var cfg=Call(cfgType,"Read",configPath);
        var api=app.GetType("CompanionApi");
        var cases=new[]{
            new{Kind="学习",Frame=Picture("微积分 · 导数练习",new[]{"第 3 章　复合函数求导","例题　已知 f(x) = (2x + 1)²，求 f'(x)。","解　设 u = 2x + 1，然后使用链式法则。","练习　求 y = sin(3x) 的导数并写出步骤。"})},
            new{Kind="工作",Frame=Picture("编辑器 · 代码调试",new[]{"def normalize(items):","    return [s.strip() for s in items]","AssertionError: unexpected empty entry","Fix: filter empty items before returning the result."})},
            new{Kind=(string)null,Frame=Picture("视频 · 电影推荐",new[]{"今日热播　喜剧电影排行榜","娱乐频道　明星访谈　电视剧","正在播放　第 4 集　一起看电影","下一集　欢乐大冒险"})}};
        foreach(var sample in cases){
            var result=Result(Call(api,"AssessFons",cfg,sample.Frame,"",CancellationToken.None,null));
            string actual=(string)Read(result,"Kind");Check(actual==sample.Kind,"local visual classification: "+(sample.Kind??"no reward")+"; got "+(actual??"no reward"));
        }
        string invitation=(string)Result(Call(api,"WriteFonsCommission",cfg,"学习",CancellationToken.None,null));
        Check(!String.IsNullOrWhiteSpace(invitation),"local model writes a commission: "+invitation);
    }
}
