using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal enum DesktopCommand { Unknown, Help, Enable, Disable, Calculator, Notepad, Volume, SetVolume, Louder, Quieter, Mute, Unmute, Left, Right, Undo }

internal sealed class DesktopControls
{
    private readonly PetPrefs settings;
    private readonly WorkWindows windows;
    private readonly DesktopLayout layout=new DesktopLayout();
    private const string Help="可以直接对我说「打开计算器」「打开记事本」「现在音量多少」「把音量调到 30%」「静音」或「取消静音」。说「把窗口靠左」或「把窗口靠右」后，选一下想整理的窗口；「撤销分屏」能放回原位。";
    internal DesktopControls(WorkWindows windows,PetPrefs settings) {this.windows=windows;this.settings=settings;}

    internal ToolStripMenuItem Menu(Action<string> submit){return BuildMenu(submit,false);}
    internal ToolStripMenuItem BuildMenu(Action<string> submit,bool sections)
    {
        var menu=new ToolStripMenuItem("桌面操作");
        var enabled=new ToolStripMenuItem("允许聊天指令操作电脑",null,delegate {submit(settings.DesktopCommands?"关闭桌面操作":"开启桌面操作");});
        enabled.AccessibleRole=AccessibleRole.CheckButton;menu.DropDownItems.Add(enabled);
        menu.DropDownItems.Add("可用口令",null,delegate {submit("桌面操作帮助");});
        if(!sections)menu.DropDownItems.Add(new ToolStripSeparator());
        var commands=new System.Collections.Generic.List<ToolStripItem>();
        foreach(string label in new[]{"打开计算器","打开记事本","查看音量","调高音量","调低音量","静音","取消静音","把窗口靠左","把窗口靠右","撤销分屏"}) {
            string command=label;
            if(sections && label=="打开计算器")PetMoreMenuStyle.Section(menu,"应用");
            if(sections && label=="查看音量")PetMoreMenuStyle.Section(menu,"系统音量");
            if(sections && label=="把窗口靠左")PetMoreMenuStyle.Section(menu,"窗口布局");
            commands.Add(menu.DropDownItems.Add(label,null,delegate {submit(command);}));
        }
        menu.DropDownOpening+=delegate {
            enabled.Checked=settings.DesktopCommands;
            foreach(var item in commands)item.Enabled=settings.DesktopCommands;
        };
        return menu;
    }
    // Match a whole user message, never a substring inside a note, quotation or question.
    internal static DesktopCommand Parse(string text,out int percent,out bool explicitCommand)
    {
        percent=0;explicitCommand=false;
        if(String.IsNullOrWhiteSpace(text) || text.Length>160 || text.IndexOfAny(new[]{'\n','\r'})>=0)return DesktopCommand.Unknown;
        string s=text.Trim().Normalize(NormalizationForm.FormKC);
        if(s.StartsWith("/桌面",StringComparison.Ordinal)) {explicitCommand=true;s=s.Substring(3);}
        s=Regex.Replace(s,@"\s+","").TrimEnd('。','!','！');
        s=Regex.Replace(s,@"^(?:曳尔沐[,，、]?)?(?:麻烦你|请你|请)?(?:帮我|替我|给我)?","");
        s=Regex.Replace(s,@"(?:一下|吧)$","");
        switch(s) {
            case "": return explicitCommand?DesktopCommand.Help:DesktopCommand.Unknown;
            case "桌面操作": case "桌面操作帮助": case "桌面指令": case "你能怎么操作电脑":return DesktopCommand.Help;
            case "开启桌面操作": case "打开桌面操作": case "允许桌面操作":return DesktopCommand.Enable;
            case "关闭桌面操作": case "禁用桌面操作": case "停止桌面操作":return DesktopCommand.Disable;
            case "打开计算器": case "启动计算器": case "打开一下计算器":return DesktopCommand.Calculator;
            case "打开记事本": case "启动记事本": case "打开一下记事本":return DesktopCommand.Notepad;
            case "查看音量": case "现在音量多少": case "现在音量多少?": case "查询音量":return DesktopCommand.Volume;
            case "调高音量": case "音量调高一点": case "把音量调高一点": case "大声一点":return DesktopCommand.Louder;
            case "调低音量": case "音量调低一点": case "把音量调低一点": case "小声一点":return DesktopCommand.Quieter;
            case "静音": case "系统静音": case "把电脑静音":return DesktopCommand.Mute;
            case "取消静音": case "恢复声音":return DesktopCommand.Unmute;
            case "撤销分屏": case "还原窗口位置":return DesktopCommand.Undo;
        }
        var volume=Regex.Match(s,@"^(?:把|将)?(?:系统)?音量(?:调到|调成|设为|设置为|调至)([0-9]{1,3})%?$");
        if(volume.Success) {percent=Int32.Parse(volume.Groups[1].Value);return DesktopCommand.SetVolume;}
        var side=Regex.Match(s,@"^(?:把|将)?(?:当前|这个)?窗口(?:靠|放在|放到|移到)(左|右)(?:边|侧|半边|半屏)?$");
        if(side.Success)return side.Groups[1].Value=="左"?DesktopCommand.Left:DesktopCommand.Right;
        return DesktopCommand.Unknown;
    }
    internal bool TryReply(string text,IWin32Window owner,out string reply)
    {
        int percent;bool prefix;
        DesktopCommand cmd=Parse(text,out percent,out prefix);
        reply=null;
        if(cmd==DesktopCommand.Unknown && !prefix)return false;
        if(cmd==DesktopCommand.Help || cmd==DesktopCommand.Unknown) {reply=Help;return true;}
        if(cmd==DesktopCommand.Enable || cmd==DesktopCommand.Disable) {
            settings.DesktopCommands=cmd==DesktopCommand.Enable;
            if(!settings.DesktopCommands)layout.CancelChoice();
            reply=settings.DesktopCommands?"桌面操作已开启。你下指令，我来动手。":"桌面操作已关闭。";
            if(!settings.Save())reply+=" 这个开关暂时只在本次运行生效。";
            return true;
        }
        if(!settings.DesktopCommands) {reply="桌面操作开关现在关着。想让我动手，就说「开启桌面操作」。";return true;}
        switch(cmd) {
            case DesktopCommand.Calculator:case DesktopCommand.Notepad:
                string executable=cmd==DesktopCommand.Calculator?"calc.exe":"notepad.exe";
                string name=cmd==DesktopCommand.Calculator?"计算器":"记事本";
                try {
                    var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,executable)){UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory};
                    using(var process=Process.Start(start))reply=process==null?"Windows 没有接受启动请求。":"我已经请 Windows 打开"+name+"了。";
                } catch(Win32Exception) {reply="Windows 没能启动"+name+"。";}
                break;
            case DesktopCommand.Left:case DesktopCommand.Right:reply=layout.Choose(windows,owner,cmd==DesktopCommand.Left);break;
            case DesktopCommand.Undo:reply=layout.Undo();break;
            default:reply=percent>100?"音量可以设为 0 到 100%。":DesktopAudio.Apply(cmd,percent);break;
        }
        return true;
    }
}
