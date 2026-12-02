using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class PetProfileWindow : Form
{
    private readonly PetUserProfile profile;
    private readonly CompanionMemory memory;
    private readonly RichTextBox paper=new RichTextBox{Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,ReadOnly=true,
        DetectUrls=false,HideSelection=false,ScrollBars=RichTextBoxScrollBars.Vertical,AccessibleName="关于你的笔记",Margin=Padding.Empty};
    private readonly Label status=new Label();
    private readonly PetDialogButton edit=new PetDialogButton{Text="编辑笔记",AutoSize=true,Tone=PetButtonTone.Primary},review=new PetDialogButton{Text="整理聊天",AutoSize=true},
        sources=new PetDialogButton{Text="查看依据",AutoSize=true};
    private readonly Font ui=new Font("Microsoft YaHei UI",10),heading=new Font("Microsoft YaHei UI",16,FontStyle.Bold),
        body=new Font("Microsoft YaHei UI",11),fine=new Font("Microsoft YaHei UI",9);
    private readonly Icon icon;
    private bool editing,withSources;
    private int revision;
    internal bool Editing {get{return editing;}}
    internal PetProfileWindow(PetUserProfile store,Action refresh,Action stopReview){
        profile=store;memory=store.Notebook;Text="曳尔沐 · 用户画像";StartPosition=FormStartPosition.CenterScreen;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;Font=ui;ClientSize=new Size(540,426);MinimumSize=new Size(450,350);
        using(var stream=typeof(PetProfileWindow).Assembly.GetManifestResourceStream("Journal.ico"))if(stream!=null){icon=new Icon(stream);Icon=icon;}
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18,10,18,12),ColumnCount=1,RowCount=4,Margin=Padding.Empty};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int h in new[]{72,0,34,42})grid.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
        var header=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,56));header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        header.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var face=new PetConversationForm.Portrait{Dock=DockStyle.Fill,Margin=new Padding(0,2,10,7),TabStop=false};header.Controls.Add(face,0,0);
        header.Controls.Add(PetDialogTheme.Heading("关于你的笔记",heading),1,0);
        grid.Controls.Add(header,0,0);
        var card=new PetDialogCard{Dock=DockStyle.Fill,Outline=false,Padding=new Padding(16,12,16,12),BackColor=PetDialogTheme.Rail,Margin=Padding.Empty};
        card.Controls.Add(paper);grid.Controls.Add(card,0,1);
        status.Dock=DockStyle.Fill;status.AutoEllipsis=true;status.TextAlign=ContentAlignment.MiddleLeft;status.ForeColor=PetDialogTheme.Muted;
        grid.Controls.Add(status,0,2);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Margin=Padding.Empty};
        bar.Controls.Add(review);bar.Controls.Add(edit);bar.Controls.Add(sources);grid.Controls.Add(bar,0,3);Controls.Add(grid);
        PetDialogTheme.Apply(this);paper.BorderStyle=BorderStyle.None;paper.BackColor=PetDialogTheme.Rail;paper.ForeColor=PetDialogTheme.Ink;paper.Font=body;
        sources.Click+=delegate{withSources=!withSources;Render();};
        edit.Click+=delegate{if(editing){SetEditing(false);return;}stopReview();SetEditing(true);};
        review.Click+=delegate{
            if(!editing){refresh();return;}
            try{profile.SaveDocument(paper.Text,revision);SetEditing(false);ShowStatus("已保存修订。");}
            catch(Exception ex){ShowStatus(ex.Message);}
        };
        profile.Changed+=Changed;Render();
    }
    private void SetEditing(bool next){
        editing=next;review.Text=next?"保存修订":"整理聊天";edit.Text=next?"取消":"编辑笔记";sources.Visible=!next;
        review.Tone=next?PetButtonTone.Primary:PetButtonTone.Normal;edit.Tone=next?PetButtonTone.Normal:PetButtonTone.Primary;
        edit.Invalidate();review.Invalidate();review.Enabled=next || (memory.TrackTopics && memory.CanEdit);
        paper.ReadOnly=!next;
        if(next){
            revision=profile.Revision;paper.Clear();paper.SelectionFont=body;paper.SelectionColor=PetDialogTheme.Ink;
            paper.Text=profile.EditableText();paper.Focus();
            ShowStatus("可修改内容，也可删除整行。保存后生效。");
        }else{ShowStatus("");Render();}
    }
    internal void ShowStatus(string text){status.Text=text;}
    private void Changed(){
        if(editing){if(revision!=profile.Revision)ShowStatus("画像已更新。取消修订可查看最新内容。");return;}
        Render();
    }
    private void Write(string text,Font font,Color ink){
        paper.Select(paper.TextLength,0);paper.SelectionFont=font;paper.SelectionColor=ink;paper.AppendText(text);
    }
    private void Render(){
        if(editing)return;
        var notes=memory.ProfileNotes.ToArray();
        var facts=profile.ConfirmedLines().ToArray();
        paper.Clear();
        if(notes.Length==0 && facts.Length==0)Write("还没有笔记。点「编辑笔记」可以写下第一条。",body,PetDialogTheme.Muted);
        foreach(string fact in facts){
            if(paper.TextLength>0)Write("\n\n",body,PetDialogTheme.Ink);
            Write(fact,body,PetDialogTheme.Ink);
            if(withSources)Write("\n你确认的内容",fine,PetDialogTheme.Lavender);
        }
        for(int i=0;i<notes.Length;i++){
            var n=notes[i];if(paper.TextLength>0)Write("\n\n",body,PetDialogTheme.Ink);
            Write(n.Text,body,PetDialogTheme.Ink);
            if(!withSources)continue;
            if(n.Manual)Write("\n你确认的内容",fine,PetDialogTheme.Lavender);
            else{
                Write(n.Pattern?"\n多次聊天里观察到的倾向":"\n来自你说过的话",fine,PetDialogTheme.Lavender);
                foreach(var s in n.Sources)Write("\n「"+s.Text+"」",fine,PetDialogTheme.Muted);
            }
        }
        paper.Select(0,0);paper.ScrollToCaret();
        sources.Text=withSources?"收起依据":"查看依据";sources.Enabled=notes.Length+facts.Length>0;
        edit.Enabled=memory.CanEdit && profile.Error==null;review.Enabled=memory.TrackTopics && memory.CanEdit;
        if(profile.Error!=null || memory.Error!=null)ShowStatus(profile.Error??memory.Error);
    }
    protected override void Dispose(bool disposing){
        if(disposing)profile.Changed-=Changed;base.Dispose(disposing);
        if(disposing){if(icon!=null)icon.Dispose();ui.Dispose();heading.Dispose();body.Dispose();fine.Dispose();}
    }
}
internal sealed partial class CompanionCoach
{
    private PetProfileWindow profileWindow;
    internal ToolStripMenuItem ProfileMenu(){
        return new ToolStripMenuItem("用户画像…",null,delegate{
            if(profileWindow==null || profileWindow.IsDisposed){
                profileWindow=new PetProfileWindow(skills.Profile,()=>TryReviewNotebook(true),CancelNotebookReview);
                if(notebookStatus.Length>0)profileWindow.ShowStatus(notebookStatus);
                else if(memory.PendingProfileCount>0)profileWindow.ShowStatus("有聊天待整理，稍后会自动更新。");
            }
            if(profileWindow.WindowState==FormWindowState.Minimized)profileWindow.WindowState=FormWindowState.Normal;
            profileWindow.Show();profileWindow.Activate();
        });
    }
}

