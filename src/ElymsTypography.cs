using System;
using System.Drawing;
using System.Globalization;

internal static class ElymsTypography
{
    internal static Font Body() {return Regular(14.25f);}
    internal static Font Ui() {return Regular(10.5f);}
    internal static Font Caption() {return Regular(10f);}
    internal static Font Sender() {return Medium(10.25f);}
    internal static Font Title() {return Medium(16.5f);}
    internal static Font Speech(float pixels) {return Face(pixels,GraphicsUnit.Pixel,"Segoe UI","Microsoft YaHei UI");}
    internal static Font Chinese(Font primary)
    {
        using(var face=Face(primary.Size,primary.Unit,"Microsoft YaHei UI","Microsoft YaHei","Noto Sans SC"))
            return new Font(face.FontFamily,primary.Size,FontStyle.Regular,primary.Unit,134);
    }

    // Pin the CJK runs to the second face in the desktop theme. RichEdit otherwise
    // replaces missing Segoe UI glyphs with SimSun; GDI+ also has its own fallback.
    internal static void EachRun(string text,Action<int,int,bool> run)
    {
        if(text.Length==0) return;
        var elements=StringInfo.GetTextElementEnumerator(text);
        int start=0;
        bool chinese=false;
        while(elements.MoveNext()) {
            int i=elements.ElementIndex;
            int c=Char.IsSurrogatePair(text,i)?Char.ConvertToUtf32(text,i):text[i];
            bool next=(c>=0x2e80 && c<=0x303f) || (c>=0x3100 && c<=0x31bf) ||
                (c>=0x31c0 && c<=0x31ef) || (c>=0x3200 && c<=0x9fff) ||
                (c>=0xf900 && c<=0xfaff) || (c>=0xfe10 && c<=0xfe19) ||
                (c>=0xfe30 && c<=0xfe4f) || (c>=0xff01 && c<=0xff60) ||
                (c>=0xffe0 && c<=0xffe6) || (c>=0x20000 && c<=0x323af);
            if(i!=0 && chinese!=next) {run(start,i-start,chinese); start=i;}
            chinese=next;
        }
        run(start,text.Length-start,chinese);
    }

    private static Font Regular(float points)
    {
        // Both Codex themes on this PC specify Segoe UI, Microsoft YaHei UI, sans-serif.
        // Windows also links Segoe UI to Microsoft YaHei UI for Simplified Chinese.
        return Face(points,GraphicsUnit.Point,"Segoe UI","Microsoft YaHei UI");
    }

    private static Font Medium(float points)
    {
        return Face(points,GraphicsUnit.Point,"Segoe UI Semibold","Segoe UI","Microsoft YaHei UI");
    }

    private static Font Face(float size,GraphicsUnit unit,params string[] candidates)
    {
        foreach(string name in candidates) {
            try {
                using(var family=new FontFamily(name)) {
                    if(family.IsStyleAvailable(FontStyle.Regular))
                        return new Font(family,size,FontStyle.Regular,unit);
                }
            } catch(ArgumentException) { }
        }
        return new Font(SystemFonts.MessageBoxFont.FontFamily,size,FontStyle.Regular,unit);
    }
}
