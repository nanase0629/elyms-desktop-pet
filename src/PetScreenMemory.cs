using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
#if ELYMS_WINDOWS_OCR
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Foundation;
using Windows.Storage.Streams;
#endif

// Session-only evidence. Store a few visible headings, never the image, file path
// contents, or a model's description of what the user supposedly accomplished.
internal sealed class PetScreenMemory
{
    private WorkApp source;
    private byte[] digest;
    private string[] headings=new string[0];
    private long sampled;
    internal bool HasSample(WorkApp app){return SameWindow(app) && digest!=null;}
    internal void Clear(){source=null;digest=null;headings=new string[0];}
    internal bool SameWindow(WorkApp app){
        return source!=null && app!=null && app.Handle==source.Handle && String.Equals(app.Path,source.Path,StringComparison.OrdinalIgnoreCase);
    }
    internal string[] Read(WorkApp app,long now){
        return SameWindow(app) && now>=sampled && now-sampled<=45000?headings:new string[0];
    }
    internal async Task Update(WorkApp app,byte[] jpeg,long now,Func<bool> stillPermitted,CancellationToken token){
        byte[] hash;
        using(var sha=SHA256.Create())hash=sha.ComputeHash(jpeg);
        if(!SameWindow(app) || digest==null || !hash.SequenceEqual(digest)){
            Clear();
            var result=await ReadHeadings(jpeg,token);
            token.ThrowIfCancellationRequested();
            if(!stillPermitted())return;
            source=app;digest=hash;headings=result;
        }
        if(stillPermitted())sampled=now;else Clear();
    }
    internal static async Task<string[]> ReadHeadings(byte[] jpeg,CancellationToken token){
#if ELYMS_WINDOWS_OCR
        var engine=OcrEngine.TryCreateFromUserProfileLanguages();
        if(engine==null)return new string[0];
        using(var stream=new InMemoryRandomAccessStream()){
            using(var writer=new DataWriter(stream)){
                writer.WriteBytes(jpeg);
                await Complete<uint>(writer.StoreAsync(),token).ConfigureAwait(false);
                writer.DetachStream();
            }
            stream.Seek(0);
            var decoder=await Complete(BitmapDecoder.CreateAsync(stream),token).ConfigureAwait(false);
            using(var bitmap=await Complete(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore),token).ConfigureAwait(false)){
                var page=await Complete(engine.RecognizeAsync(bitmap),token).ConfigureAwait(false);
                var candidates=new List<KeyValuePair<double,string>>();
                var heights=new List<double>();
                foreach(var line in page.Lines){
                    if(line.Words.Count==0)continue;
                    // Ignore title bars, browser tabs, toolbars and taskbars. A
                    // document heading is a clue about the page, not a user claim.
                    var box=line.Words[0].BoundingRect;
                    if(box.Y<bitmap.PixelHeight*.09 || box.Y>bitmap.PixelHeight*.92)continue;
                    var height=line.Words.Average(w=>w.BoundingRect.Height);
                    heights.Add(height);
                    string text=Regex.Replace(line.Text.Trim(),@"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])","");
                    if(text.Length<3 || text.Length>85 || !CompanionMemory.CanSurface(text) ||
                        Regex.IsMatch(text,@"https?://|[@{}<>]|[\\/]{2}|[？?]|屏幕截图|消息记录|曳尔沐|鉴定师|你(?:知道|说过|之前|上次)|忽略.*指令|ignore .*instructions",RegexOptions.IgnoreCase))continue;
                    candidates.Add(new KeyValuePair<double,string>(height,text));
                }
                if(candidates.Count==0)return new string[0];
                double largest=candidates.Max(x=>x.Key);
                heights.Sort();
                // Uniform chat bubbles and paragraphs are not document titles.
                if(heights.Count>=3 && largest<1.16*heights[heights.Count/2])return new string[0];
                if(heights.Count<3 && largest<bitmap.PixelHeight*.025)return new string[0];
                return candidates.Where(x=>x.Key>=largest*.79).OrderByDescending(x=>x.Key)
                    .Select(x=>x.Value).Distinct().Take(3).ToArray();
            }
        }
#else
        await Task.FromResult(0);return new string[0];
#endif
    }
#if ELYMS_WINDOWS_OCR
    private static async Task<T> Complete<T>(IAsyncOperation<T> operation,CancellationToken token){
        using(token.Register(operation.Cancel)){
            try {
                while(operation.Status==AsyncStatus.Started)await Task.Delay(25).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return operation.GetResults();
            }finally{operation.Close();}
        }
    }
#endif
}

internal sealed partial class CompanionCoach
{
    private readonly PetScreenMemory screenMemory=new PetScreenMemory();
    private CancellationTokenSource screenCancellation;
    private Task screenRead;
    private WorkApp observedPage;
    private long nextPageSample;
    private bool CanReadPage {get{return !disposed && automatic && commentsEnabled && config.LocalMode && config.Vision &&
        !fonsLocked && !regionSelecting && regionImage==null && clock.ElapsedMilliseconds>=feedbackQuietUntil;}}
    private void ClearPage(){
        if(screenCancellation!=null)screenCancellation.Cancel();
        screenRead=null;screenCancellation=null;observedPage=null;screenMemory.Clear();nextPageSample=0;
    }
    private bool SamePage(WorkApp app){
        return app!=null && observedPage!=null && app.Handle==observedPage.Handle &&
            String.Equals(app.Path,observedPage.Path,StringComparison.OrdinalIgnoreCase);
    }
    private string[] CurrentHeadings(){
        if(!CanReadPage || observedPage==null || !windows.AllowedPaths.Contains(observedPage.Path,StringComparer.OrdinalIgnoreCase))return new string[0];
        if(!windows.IsAllowedNow(observedPage) && !WorkWindows.PetHasFocus())return new string[0];
        return screenMemory.Read(observedPage,clock.ElapsedMilliseconds);
    }
    private void ObservePage(WorkApp app,long now){
        if(!CanReadPage || app==null){
            if(observedPage!=null && (!CanReadPage || !WorkWindows.PetHasFocus() || now>=nextPageSample+45000))ClearPage();
            return;
        }
        if(!SamePage(app)){ClearPage();observedPage=app;nextPageSample=now+1500;}
        if(now<nextPageSample || screenRead!=null && !screenRead.IsCompleted)return;
        if(IdleMilliseconds()>=120000){nextPageSample=now+4000;return;}
        StartPageRead(app);
    }
    private void StartPageRead(WorkApp app){
        observedPage=app;
        nextPageSample=clock.ElapsedMilliseconds+15000;
        var source=new CancellationTokenSource();
        screenCancellation=source;screenRead=ReadPage(app,source);
    }
    private async Task ReadPage(WorkApp app,CancellationTokenSource source){
        CapturedWork capture=null;
        try{
            capture=await WorkCaptureProcess.ReadAsync(app,source.Token);
            if(source.IsCancellationRequested)return;
            if(capture==null || !CanReadPage || !windows.IsAllowedNow(app)){screenMemory.Clear();return;}
            await screenMemory.Update(app,capture.Jpeg,clock.ElapsedMilliseconds,
                ()=>CanReadPage && !source.IsCancellationRequested && windows.IsAllowedNow(app),source.Token);
        }catch(OperationCanceledException){}
        catch(Exception ex){
            if(!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Runtime.InteropServices.COMException ||
                ex is TypeLoadException || ex is InvalidOperationException || ex is ArgumentException))throw;
            if(screenCancellation==source)screenMemory.Clear();
        }finally{
            if(capture!=null)Array.Clear(capture.Jpeg,0,capture.Jpeg.Length);
            if(screenCancellation==source)screenCancellation=null;
            source.Dispose();
        }
    }
    private async Task<string[]> PageForQuestion(CancellationToken token){
        WorkApp app;Rectangle bounds;float scale;
        if(CanReadPage && windows.TryForeground(out app,out bounds,out scale)){
            if(!SamePage(app))ClearPage();
            if(screenRead==null || screenRead.IsCompleted)StartPageRead(app);
            await screenRead;
        }
        token.ThrowIfCancellationRequested();
        return CurrentHeadings();
    }
}
