using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

internal sealed class PetShortcutItem
{
    internal PetShortcut Kind;
    internal string Id,Title,Group;
    internal int IconIndex;
    internal ToolStripMenuItem Menu;
    public override string ToString(){return Title;}
}
internal sealed class PetShortcutCatalog
{
    internal const string DefaultOrder="Chat,Quiet,Look,Journal,Timer,Wallet,Shop";
    internal readonly List<PetShortcutItem> Options=new List<PetShortcutItem>();
    private readonly Dictionary<string,PetShortcutItem> byId=new Dictionary<string,PetShortcutItem>();
    private readonly PetShortcutItem edit,more;
    internal PetShortcutCatalog(ToolStripItemCollection menus){
        Add(PetShortcut.Chat,"聊天");Add(PetShortcut.Quiet,"安静一下");Add(PetShortcut.Look,"看一眼");
        Add(PetShortcut.Journal,"陪伴手记");Add(PetShortcut.Timer,"定时提醒");Add(PetShortcut.Wallet,"伊波恩的小金库");
        Add(PetShortcut.Shop,"方斯商店");
        edit=Basic(PetShortcut.Edit,"自定义快捷按钮");more=Basic(PetShortcut.More,"更多功能");
        foreach(var root in menus.OfType<ToolStripMenuItem>().Where(x=>x.HasDropDownItems))Collect(root.DropDownItems,root.Text);
    }
    private static PetShortcutItem Basic(PetShortcut kind,string title){return new PetShortcutItem{Kind=kind,Id=kind.ToString(),Title=title,Group="常用"};}
    private void Add(PetShortcut kind,string name){var item=Basic(kind,name);Options.Add(item);byId.Add(item.Id,item);}
    private static string Clean(string text){
        int key=text.IndexOf("  Ctrl+",StringComparison.Ordinal);
        return (key<0?text:text.Substring(0,key)).Trim().TrimEnd('…','.');
    }
    private void Collect(ToolStripItemCollection entries,string path){
        foreach(var item in entries.OfType<ToolStripMenuItem>()){
            string title=Clean(item.Text);if(title.Length==0)continue;
            string route=path+" / "+title;
            if(item.HasDropDownItems){Collect(item.DropDownItems,route);continue;}
            if(BuiltInAlias(title))continue;
            string id;
            // Paths distinguish like-named commands. Short IDs keep large layouts within the prefs file limit.
            using(var hash=SHA256.Create())id="m"+BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(
                String.IsNullOrEmpty(item.Name)?route:item.Name)),0,10).Replace("-","");
            if(byId.ContainsKey(id))continue;
            var entry=new PetShortcutItem{Kind=PetShortcut.Command,Id=id,Title=title,Group=path,Menu=item,
                IconIndex=PetShortcutIcons.Choose(title,item.Name)};
            byId.Add(id,entry);Options.Add(entry);
        }
    }
    private static bool BuiltInAlias(string title){
        return title=="和曳尔沐聊天" || title=="主动说说话" || title=="看一眼工作窗口" || title=="陪伴手记" ||
            title=="伊波恩的小金库" || title=="定时提醒" || title=="自定义快捷按钮";
    }
    internal List<PetShortcutItem> Read(string order){
        var seen=new HashSet<string>();
        return (order??DefaultOrder).Split(',').Where(id=>seen.Add(id) && byId.ContainsKey(id)).Select(id=>byId[id]).ToList();
    }
    internal PetShortcutItem[] Buttons(string order){return Read(order).Concat(new[]{edit,more}).ToArray();}
}
