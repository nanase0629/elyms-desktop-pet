using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

internal sealed partial class CompanionCoach
{
    private PetCalendarWindow calendarWindow;
    internal Func<DateGesture,bool> PlayDateGesture;
    internal Func<bool> CalendarReady;
    internal Action OpenDateBundle;
    private Func<CompanionConfig,PetCalendar.Occasion,string,CancellationToken,Action<long,long>,Task<string>> writeDateGreeting=CompanionApi.CalendarGreeting;
    private long nextCalendarPoll;
    internal void ShowCalendar(){
        if(calendarWindow==null || calendarWindow.IsDisposed)calendarWindow=new PetCalendarWindow(memory,()=>localDate(),g=>PlayDateGesture!=null && PlayDateGesture(g),()=>{if(OpenDateBundle!=null)OpenDateBundle();});
        PetDialogTheme.RevealUtility(calendarWindow);
    }
    private bool CalendarAvailable(){
        return !disposed && commentsEnabled && !fonsLocked && !regionSelecting && regionImage==null && request==null &&
            displayHost!=IntPtr.Zero && clock.ElapsedMilliseconds>=Math.Max(deferConversationUntil,feedbackQuietUntil) &&
            !(ChatDisplayed && chat.HasDraft) && (bubbleText==null || clock.ElapsedMilliseconds>=bubbleUntil) &&
            CalendarReady!=null && CalendarReady();
    }
    private bool TryCalendarGreeting(long now){
        if(now<nextCalendarPoll || reflection!=null || !CalendarAvailable() || !memory.CanEdit)return false;
        nextCalendarPoll=now+2500;var day=localDate().Date;var e=memory.DueDates(day).FirstOrDefault();
        if(e==null)return false;
        DeliverDate(e,day);return true;
    }
    private async void DeliverDate(PetCalendar.Occasion e,DateTime day){
        var mine=new CancellationTokenSource();reflection=mine;reflectionStale=reflectionDispatched=false;
        Func<bool> current=()=>!mine.IsCancellationRequested && !reflectionStale && CalendarAvailable() && localDate().Date==day &&
            memory.DueDates(day).Any(x=>x.Id==e.Id && x.Title==e.Title && x.Kind==e.Kind);
        try{
            string line=null;
            if(config.Ready && (config.LocalMode || !CompanionMemory.ContainsSensitiveData(e.Title))){
                try{
                    var tariff=await OptionalTariff(mine.Token);if(!current())return;
                    string ticket,reason;Action<long,long> usage;
                    if(BeginAutomatic(tariff,out ticket,out usage,out reason)){
                        reflectionDispatched=true;
                        line=await writeDateGreeting(config,e,memory.VoiceGuidance(),mine.Token,usage);
                    }
                }catch(OperationCanceledException){if(mine.IsCancellationRequested)return;}
                catch(System.Net.Http.HttpRequestException){}catch(TimeoutException){}catch(InvalidOperationException){}catch(System.IO.IOException){}catch(ArgumentException){}
            }
            if(!current())return;
            if(!memory.MarkDate(e,day)){nextCalendarPoll=clock.ElapsedMilliseconds+60000;return;}
            if(PlayDateGesture!=null)PlayDateGesture(e.Gesture);
            line=(line??"").Trim();
            if(line.Length>0 && line.Length<=150 && !line.Any(Char.IsControl) && CompanionMemory.CanSurface(line) && !ElymsPersona.ClaimsScreenObservation(line)){
                var spoken=PublishThought(line,false);spoken.IsAfterthought=true;if(!memory.CommitDialogue(spoken))Notice(memory.Error);
            }else{
                string wish=e.Kind=="生日"?"生日快乐":e.Kind=="纪念日"?"纪念日快乐":e.Id=="holiday/qingming"?"愿你安好":e.Id=="holiday/duanwu"?"端午安康":e.Personal?"愿今天顺心":e.Title+"快乐";
                string card="日历祝福 · "+(e.Personal?e.Title+"　":"")+wish;Notice(card);SetBubble(card,displayHost,true,true);
            }
            nextCalendarPoll=clock.ElapsedMilliseconds+30000;
        }catch(Exception ex){if(!disposed && !mine.IsCancellationRequested)Notice("日历祝福暂未完成。"+ex.Message);nextCalendarPoll=clock.ElapsedMilliseconds+60000;}
        finally{if(reflection==mine)reflection=null;mine.Dispose();}
    }
}
