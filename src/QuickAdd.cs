using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace InkBar {
internal sealed partial class Sheet {
    // Keep the source, current group, row selection, filters and chart unchanged.
    internal void PersonalAdded(Book updated){
        if(!IsMine)return;
        int index=updated.Groups.FindIndex(g=>g.Key==Active.Key);
        if(index<0){Reload(true);return;}
        bool changed=!Active.Rows.Select(r=>r.Id).SequenceEqual(updated.Groups[index].Rows.Select(r=>r.Id));
        if(!switchingBook)localGeneration++;
        book=updated;group=index;localError="";
        if(changed){StopNet(false);nextOnline=0;}
        Refilter();Invalidate();
    }
}
internal sealed partial class Explorer {
    readonly HashSet<string> savedIds=new HashSet<string>();
    Book indexedBook;
    void IndexSaved(Book b){
        indexedBook=b;savedIds.Clear();
        if(b!=null)foreach(var g in b.Groups)foreach(var row in g.Rows)savedIds.Add(row.Id);
    }
    void ReadSaved(){
        if(sheet.IsMine){IndexSaved(sheet.book);return;}
        if(sheet.demo&&sheet.feedsFile==null)return;
        try{IndexSaved(Personal.Load(sheet.MyPath));}catch{IndexSaved(null);}
    }
    Panel chooser;
    CheckedListBox choices;
    TextBox newTitle;
    Label feedback;
    Book choicesBook;
    Stock adding;
    readonly HashSet<int> already=new HashSet<int>();
    string savedNotice="";
    long noticeUntil;
    void NotifySaved(string text){
        savedNotice=text;noticeUntil=liveClock.ElapsedMilliseconds+2300;Invalidate();
    }
    void PaintSaveLayer(Graphics g){
        if(chooser!=null){
            using(var tint=new SolidBrush(Color.FromArgb(72,18,28,38)))g.FillRectangle(tint,ClientRectangle);
        }else if(savedNotice!=""){
            int w=Math.Max(190,Math.Min(565,(int)Math.Ceiling(TextRenderer.MeasureText(savedNotice,normal).Width/d)+34));
            Art.Round(g,accent,R((660-w)/2,467,w,34),P(6));
            Txt(g,savedNotice,(660-w)/2+9,467,w-18,34,normal,bg,1);
        }
    }
    T InPicker<T>(T control,int x,int y,int w,int h) where T:Control{
        chooser.Controls.Add(control);control.Bounds=R(x,y,w,h);return control;
    }
    Label PickerText(string text,int x,int y,int w,int h,Font font,Color color){
        return InPicker(new Label{Text=text,Font=font,ForeColor=color,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false},x,y,w,h);
    }
    Button PickerButton(string text,int x,int y,int w,bool primary,Action click){
        var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=primary?accent:soft,ForeColor=primary?bg:ink,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=0;b.Click+=delegate{click();};
        return InPicker(b,x,y,w,32);
    }
    void ChooseTargets(Stock s){
        if(chooser!=null||s==null)return;
        if(!Personal.CanAdd(s.Id)){NotifySaved("该品种暂不支持加入我的自选");return;}
        try{
            choicesBook=Personal.Load(sheet.MyPath);
            string name=sheet.Label(s);
            adding=Personal.Entry(s.Id,name=="名称待查"?"":name,0);
        }catch{NotifySaved("无法读取我的自选，请检查本机自选文件");return;}
        IndexSaved(choicesBook);
        savedNotice="";hot=down="";cursor=new Point(-1,-1);Cursor=Cursors.Default;
        filter.Visible=false;
        int trim=Math.Max(0,Math.Min(64,150-choicesBook.Groups.Count*23-10));
        chooser=new Panel{Bounds=R(124,87+trim/2,412,386-trim),BackColor=bg,ForeColor=ink,Font=normal,AccessibleName="添加到我的自选"};
        chooser.Paint+=delegate(object sender,PaintEventArgs e){
            using(var pen=new Pen(line))e.Graphics.DrawRectangle(pen,0,0,chooser.Width-1,chooser.Height-1);
        };
        PickerText("添加到我的自选",20,12,216,30,bold,ink);
        var multi=PickerText("可多选",292,12,100,30,small,secondary);multi.TextAlign=ContentAlignment.MiddleRight;
        PickerText((adding.Name==""?"名称待查":sheet.DisplayName(adding,adding.Name))+"    "+adding.Code,20,43,372,26,normal,secondary);
        choices=InPicker(new CheckedListBox{AccessibleName="目标分组",CheckOnClick=true,IntegralHeight=false,
            BorderStyle=BorderStyle.None,BackColor=soft,ForeColor=ink,HorizontalScrollbar=true,Font=normal},20,80,372,150-trim);
        already.Clear();
        for(int i=0;i<choicesBook.Groups.Count;i++){
            var g=choicesBook.Groups[i];
            bool exists=g.Rows.Any(r=>r.Id==adding.Id);
            if(exists)already.Add(i);
            choices.Items.Add(g.Title+(exists?"    ·    已添加":""),exists);
        }
        choices.ItemCheck+=delegate(object sender,ItemCheckEventArgs e){
            if(already.Contains(e.Index)){e.NewValue=e.CurrentValue;feedback.Text="已在此组，可继续勾选其他组。移除请到「＋ 管理」。";}
            else feedback.Text="保存到本机，不改变当前自选来源。";
        };
        PickerText("新建分组",20,242-trim,72,30,normal,ink);
        newTitle=InPicker(new TextBox{AccessibleName="新分组名称",BorderStyle=BorderStyle.FixedSingle,MaxLength=24,BackColor=soft,ForeColor=ink},100,245-trim,292,28);
        SearchHint.Bind(newTitle,()=>"可选，填写后同时加入新组");
        feedback=PickerText("保存到本机，不改变当前自选来源。",20,279-trim,372,28,small,secondary);
        InPicker(new Panel{BackColor=line},1,316-trim,410,1);
        PickerButton("取消",184,335-trim,94,false,ClosePicker);
        PickerButton("添加",288,335-trim,104,true,ConfirmAdd);
        Controls.Add(chooser);chooser.BringToFront();choices.Focus();Invalidate();
    }
    void ClosePicker(){
        if(chooser==null)return;
        chooser.Dispose();chooser=null;choicesBook=null;adding=null;
        feedback=null;newTitle=null;choices=null;already.Clear();
        filter.Visible=page!=0;Focus();Invalidate();
    }
    void ConfirmAdd(){
        if(chooser==null)return;
        var indices=choices.CheckedIndices.Cast<int>().Where(i=>!already.Contains(i)).ToList();
        string title=newTitle.Text.Trim();
        if(title.Length>0){
            string error=Personal.GroupError(choicesBook,title,null);
            if(error!=null){feedback.Text=error;newTitle.Focus();return;}
        }else if(indices.Count==0){
            feedback.Text="请勾选尚未添加的分组，或输入新分组名称。";return;
        }
        Book draft;var targets=new List<Group>();
        try{
            draft=Personal.Load(sheet.MyPath);
            if(draft.Stamp!=choicesBook.Stamp){feedback.Text="分组已变化，请取消后重新选择。";return;}
            foreach(int i in indices){
                var g=draft.Groups.Single(x=>x.Key==choicesBook.Groups[i].Key);
                if(!g.Rows.Any(r=>r.Id==adding.Id))targets.Add(g);
            }
            if(title.Length>0){
                var g=new Group{Title=title,Key=Guid.NewGuid().ToString("N")};
                draft.Groups.Add(g);targets.Add(g);
            }
            if(targets.Count==0){feedback.Text="所选分组已包含这只股票。";return;}
            foreach(var g in targets)g.Rows.Add(Personal.Entry(adding.Id,adding.Name,g.Rows.Count));
            Personal.Save(draft,sheet.MyPath);
        }catch{feedback.Text="保存失败，请检查文件权限或重新打开后再试。";return;}
        string note=(adding.Name==""?adding.Code:sheet.DisplayName(adding,adding.Name))+" 已加入 "+
            (targets.Count==1?"「"+targets[0].Title+"」":targets.Count+" 个分组");
        IndexSaved(draft);sheet.PersonalAdded(draft);ClosePicker();NotifySaved(note);
    }
}
}
