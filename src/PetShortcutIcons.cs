using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

internal static class PetShortcutIcons
{
    // Each row names a pictogram in shortcut-icons.png, followed by the menu commands it represents.
    private static readonly string[] Tiles={
        "mouse-pointer-click|叩叩屏幕|键鼠同步","hand|和曳尔沐打招呼|挥手问好","handshake|查看约定","thumbs-up|这句很像她",
        "message-square-off|这个话题少提","bell-off|现在别打扰","contact|用户画像","scan-line|框选对话",
        "scan-eye|AutoLook","shield-check|允许观察的应用","sliders-horizontal|模型设置（本地 / API）",
        "puzzle|查看可用技能","cable|配置 MCP 服务","folder-open|选择 Codex 工作目录","list-checks|查看最近的 Codex 任务",
        "monitor-check|允许聊天指令操作电脑","terminal|可用口令","calculator|打开计算器","notebook-pen|打开记事本|微信草稿",
        "volume|查看音量","volume-2|调高音量","volume-1|调低音量","volume-x|静音","audio-lines|取消静音",
        "panel-left|把窗口靠左","panel-right|把窗口靠右","undo-2|撤销分屏","rectangle-ellipsis|聊天窗口透明度",
        "minimize-2|小","square|标准","maximize-2|大","scaling|自定义大小","sun|日常","book-open|陪读",
        "moon|小憩|闭眼小憩","ban|关闭","blend|柔和","contrast|清晰","eye|显示桌宠",
        "footprints|在附近散步","route|沿屏幕边缘巡游","align-start-horizontal|桌宠靠左","move|允许拖动和点击桌宠",
        "panel-bottom|贴到任务栏上沿","compass|日常巡视","tablet|看平板","grab|被拎起来","arrow-down-to-line|落地站稳",
        "cup-soda|捧杯喝茶","cookie|咬一口饼干","move-up-right|伸个懒腰","bed-single|打哈欠",
        "phone-incoming|接听来电|接住来电","radio-tower|对讲机报到","stamp|给文件盖章","folders|整理档案","origami|折纸鹤",
        "send|放纸飞机","star|画一颗星","camera|拍张照片","heart|双手比心","badge-check|六队敬礼",
        "chevrons-down|鞠躬致意","hand-heart|和你击掌","grid-2x2|跳格子","feather|踢毽子","sparkles|抛接星星",
        "music-2|转身起舞","umbrella|撑开小伞","headphones|戴耳机听歌","sprout|给花浇水","bug|捉萤火虫",
        "waves|踏浪跃迁","gem|打捞记忆碎片","navigation|循标返航","gift|在吗在吗·递礼物","phone-call|神秘来电",
        "switch-camera|对镜自拍","gavel|即刻落槌·举牌","mouse-pointer-2|偷瞄光标","fold-vertical|掀开桌面一角",
        "heart-handshake|在雾上画心","swing|推她荡秋千","bubbles|戳泡泡","venetian-mask|和她躲猫猫",
        "armchair|坐在任务栏上晃腿","panel-right-close|侧靠屏幕边缘","scan-face|从屏幕边探头","palette|主题与动作",
        "weixin|微信私聊"
    };
    private static readonly Dictionary<string,int> Commands=BuildMap();
    private static readonly Bitmap Sheet=ReadBitmap("ShortcutIcons.png");
    internal static Bitmap ReadBitmap(string name){
        using(var stream=typeof(PetShortcutIcons).Assembly.GetManifestResourceStream(name))
        using(var source=new Bitmap(stream))return new Bitmap(source);
    }
    private static Dictionary<string,int> BuildMap(){
        var map=new Dictionary<string,int>();
        for(int i=0;i<Tiles.Length;i++){
            var keys=Tiles[i].Split('|');
            for(int j=1;j<keys.Length;j++)map.Add(keys[j],i);
        }
        return map;
    }
    internal static int Choose(string title,string key){
        if(title=="陪伴日历")return Tiles.Length;
        int index;
        if(!String.IsNullOrEmpty(key) && Commands.TryGetValue(key,out index))return index;
        return Commands.TryGetValue(title,out index)?index:0;
    }
    internal static void Draw(Graphics g,int index,Rectangle target){
        if(index==Tiles.Length){CalendarIcon(g,target,false);return;}
        const int tile=96,columns=10;
        g.DrawImage(Sheet,target,new Rectangle(index%columns*tile,index/columns*tile,tile,tile),GraphicsUnit.Pixel);
    }

    private static class PixelSheet {
        internal static readonly Bitmap Image=ReadBitmap("ShortcutPixels.png");
    }

    internal static void DrawPixel(Graphics g,PetShortcutItem item){
        if(item.Kind==PetShortcut.Shop){
            string[] rows={"    ####    ","   ##  ##   ","   ##  ##   "," ########## "," ##      ## "," ##      ## "," ##  ##  ## "," ##  ##  ## "," ##      ## "," ########## "};
            using(var ink=new SolidBrush(PixelCallArt.Mint))
                for(int y=0;y<rows.Length;y++)for(int x=0;x<rows[y].Length;x++)
                    if(rows[y][x]=='#')g.FillRectangle(ink,8+x*2,10+y*2,2,2);
            return;
        }
        if(item.Kind==PetShortcut.Command && item.IconIndex==Tiles.Length){CalendarIcon(g,new Rectangle(8,8,24,24),true);return;}
        // First row follows the built-in shortcut enum. Command rows follow Tiles in the same order as the classic atlas.
        const int tile=16,columns=10;
        int index=item.Kind==PetShortcut.Command?columns+item.IconIndex:(int)item.Kind;
        var source=new Rectangle(index%columns*tile,index/columns*tile,tile,tile);
        var state=g.Save();
        g.InterpolationMode=InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        g.DrawImage(PixelSheet.Image,new Rectangle(8,8,24,24),source,GraphicsUnit.Pixel);
        g.Restore(state);
    }
    private static void CalendarIcon(Graphics g,Rectangle target,bool pixel){
        var state=g.Save();g.TranslateTransform(target.X,target.Y);g.ScaleTransform(target.Width/16f,target.Height/16f);
        g.SmoothingMode=pixel?SmoothingMode.None:SmoothingMode.AntiAlias;
        using(var stroke=new Pen(pixel?Color.FromArgb(181,237,224):PetDialogTheme.Ink,1.5f)){
            stroke.LineJoin=pixel?LineJoin.Miter:LineJoin.Round;g.DrawRectangle(stroke,2,4,12,10);
            g.DrawLine(stroke,2,7,14,7);g.DrawLine(stroke,5,2,5,5);g.DrawLine(stroke,11,2,11,5);
            g.DrawLine(stroke,5,10,7,10);g.DrawLine(stroke,9,10,11,10);
        }
        g.Restore(state);
    }
}
