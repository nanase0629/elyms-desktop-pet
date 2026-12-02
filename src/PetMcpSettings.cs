using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class PetMcpServer
{
    public string command {get;set;}
    public string[] args {get;set;}
    public string cwd {get;set;}
    public string[] allowedTools {get;set;}
    public string[] contextTools {get;set;}
    public Dictionary<string,string> env {get;set;}
}

internal sealed class PetMcpSettings
{
    public string workspace {get;set;}
    public Dictionary<string,PetMcpServer> mcpServers {get;set;}
    internal const string Empty="{\r\n  \"workspace\": \"\",\r\n  \"mcpServers\": {}\r\n}";
    internal static readonly JavaScriptSerializer Json=new JavaScriptSerializer {MaxJsonLength=65536,RecursionLimit=32};
    internal static PetMcpSettings Parse(string text)
    {
        if(text==null || text.Length>65536)throw new FormatException("配置最多 64 KB。");
        PetMcpSettings parsed;
        try {parsed=Json.Deserialize<PetMcpSettings>(text);} catch(Exception) {throw new FormatException("JSON 格式有误，请检查引号、逗号与路径中的反斜线。");}
        if(parsed==null || parsed.mcpServers==null || parsed.mcpServers.Count>24)throw new FormatException("配置需要 mcpServers 对象，最多可接 24 个服务。");
        if(!String.IsNullOrWhiteSpace(parsed.workspace) && (!Path.IsPathRooted(parsed.workspace) || !Directory.Exists(parsed.workspace)))
            throw new FormatException("Codex 工作目录需要是本机已有的绝对路径。");
        foreach(var pair in parsed.mcpServers) {
            if(!Regex.IsMatch(pair.Key,@"^[a-zA-Z0-9_-]{1,40}$") || String.Equals(pair.Key,"desk",StringComparison.OrdinalIgnoreCase))
                throw new FormatException("服务名使用英文、数字、下划线或短横线；desk 已用于内置技能。");
            var s=pair.Value;
            if(s==null || String.IsNullOrWhiteSpace(s.command) || s.allowedTools==null || s.allowedTools.Length==0 || s.allowedTools.Length>64)
                throw new FormatException("每个服务需要 command 和允许使用的工具名列表 allowedTools。");
            if(Array.Exists(s.allowedTools,n=>n==null || !Regex.IsMatch(n,@"^[a-zA-Z0-9_.-]{1,128}$")))
                throw new FormatException("allowedTools 中有无效的工具名。");
            if(s.contextTools!=null && (s.contextTools.Length>64 || Array.Exists(s.contextTools,n=>Array.IndexOf(s.allowedTools,n)<0)))
                throw new FormatException("contextTools 只能填写 allowedTools 中已允许的查询工具。");
            if(s.cwd!=null && (!Path.IsPathRooted(s.cwd) || !Directory.Exists(s.cwd)))throw new FormatException("服务的 cwd 需要是本机已有的绝对路径。");
        }
        return parsed;
    }
    internal static void Write(string path,string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(temp,text,new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static string Edit(IWin32Window owner,string initial)
    {
        using(var form=new Form {Text="曳尔沐 · MCP 服务",StartPosition=FormStartPosition.CenterScreen,AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(642,462),
            MinimumSize=new Size(520,350),BackColor=Color.FromArgb(27,32,43),ForeColor=Color.WhiteSmoke,ShowInTaskbar=false})
        using(var mono=new Font("Consolas",10))using(var ui=new Font("Microsoft YaHei UI",9.5f)) {
            form.Font=ui;
            var grid=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(16),RowCount=5,ColumnCount=1};
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));form.Controls.Add(grid);
            grid.Controls.Add(new Label {Text="模型可按对话查询天气和时间。扩展服务可用 contextTools 选入查询工具，其参数和结果会发给当前模型。",AutoSize=true,Margin=new Padding(0,0,0,10)});
            var box=new TextBox {Font=mono,Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,ScrollBars=ScrollBars.Both,
                WordWrap=false,Text=initial,BackColor=Color.FromArgb(19,24,33),ForeColor=Color.WhiteSmoke};
            grid.Controls.Add(box);
            grid.Controls.Add(new Label {Text="示例条目   \"notes\": { \"command\": \"node.exe\", \"args\": [\"D:/tools/notes.js\"], \"allowedTools\": [\"search\"], \"contextTools\": [\"search\"] }",
                AutoSize=true,MaximumSize=new Size(560,0),Margin=new Padding(0,8,0,6),ForeColor=PetDialogTheme.Muted});
            var buttons=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,FlowDirection=FlowDirection.RightToLeft};
            var feedback=new Label{AutoSize=true,MaximumSize=new Size(570,0),ForeColor=PetDialogTheme.Blush,Visible=false};
            grid.Controls.Add(feedback);
            var save=new PetDialogButton {Tone=PetButtonTone.Primary,Text="保存",AutoSize=true,ForeColor=Color.Black};
            var cancel=new PetDialogButton {Text="取消",AutoSize=true,ForeColor=Color.Black,DialogResult=DialogResult.Cancel};
            buttons.Controls.Add(save);buttons.Controls.Add(cancel);grid.Controls.Add(buttons);form.CancelButton=cancel;
            save.Click+=delegate {try {Parse(box.Text);form.DialogResult=DialogResult.OK;}catch(FormatException ex){feedback.Text=ex.Message;feedback.Visible=true;box.Focus();}};
            box.TextChanged+=delegate {feedback.Visible=false;};
            PetDialogTheme.AddHeading(form,"MCP 服务","\uE774");PetDialogTheme.Apply(form);
            return form.ShowDialog(owner)==DialogResult.OK?box.Text:null;
        }
    }
}
