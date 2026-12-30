using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace InkBar {
internal sealed class ManualEditor:Form {
    readonly Sheet sheet;
    readonly Book draft;
    readonly Stack<Tuple<int,Group>> deleted=new Stack<Tuple<int,Group>>();
    readonly List<Stock> live;
    readonly float scale;
    readonly Font body,heading,small;
    readonly Color band,muted,accent,rule;
    internal readonly ComboBox groups=new ComboBox();
    internal readonly TextBox query=new TextBox(),titleBox=new TextBox();
    internal readonly ListBox members=new ListBox(),results=new ListBox();
    readonly Label status,count,summary,empty,help;
    readonly Button remove,up,down,add,delete,save,rename,create,acceptName,cancelName;
    internal int SelectedGroup{get;private set;}
    Group Current{get{return draft.Groups[SelectedGroup];}}
    List<Stock> matches=new List<Stock>();
    bool renaming;
    int P(int v){return (int)Math.Round(v*scale);}
    T Place<T>(T item,int x,int y,int w,int h) where T:Control{
        Controls.Add(item);item.SetBounds(P(x),P(y),P(w),P(h));return item;
    }
    Label Caption(string text,int x,int y,int w,int h,Font font,Color color){
        return Place(new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,Font=font,ForeColor=color,AutoEllipsis=true,UseMnemonic=false},x,y,w,h);
    }
    Button ActionButton(string text,int x,int y,int w,Action action,bool primary=false){
        var button=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=primary?accent:band,ForeColor=primary?BackColor:ForeColor,Cursor=Cursors.Hand,Font=body};
        button.FlatAppearance.BorderSize=0;button.Click+=delegate{action();};return Place(button,x,y,w,32);
    }
    void Field(Control field,string label,int x,int y,int w){
        field.AccessibleName=label;field.BackColor=band;field.ForeColor=ForeColor;
        Place(field,x,y,w,30);
    }
    void List(ListBox list,string label,int x){
        list.AccessibleName=label;list.BackColor=BackColor;list.ForeColor=ForeColor;
        list.BorderStyle=BorderStyle.None;list.IntegralHeight=false;list.DrawMode=DrawMode.OwnerDrawFixed;
        list.ItemHeight=P(30);list.DrawItem+=DrawRow;
        Place(list,x,144,306,210);
    }
    void DrawRow(object sender,DrawItemEventArgs e){
        if(e.Index<0)return;
        var list=(ListBox)sender;var s=(Stock)list.Items[e.Index];
        bool selected=(e.State&DrawItemState.Selected)!=0;
        using(var brush=new SolidBrush(selected?accent:e.Index%2==0?band:BackColor))e.Graphics.FillRectangle(brush,e.Bounds);
        var color=selected?BackColor:ForeColor;
        var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(e.Graphics,s.Code,body,new Rectangle(P(8),e.Bounds.Top,P(76),e.Bounds.Height),selected?color:muted,flags);
        TextRenderer.DrawText(e.Graphics,s.Name==""?"名称待查":sheet.DisplayName(s,s.Name),body,new Rectangle(P(86),e.Bounds.Top,P(149),e.Bounds.Height),color,flags);
        if(list==results&&Current.Rows.Any(r=>r.Id==s.Id))
            TextRenderer.DrawText(e.Graphics,"已添加",small,new Rectangle(P(232),e.Bounds.Top,P(52),e.Bounds.Height),selected?color:muted,flags);
    }
    internal ManualEditor(Sheet owner,Book book,int index,bool newGroup){
        sheet=owner;draft=book;SelectedGroup=index;
        if(owner.universe!=null&&owner.universe.All.Rows.Count>4000)live=owner.universe.All.Rows.ToList();
        var wa=Screen.FromControl(owner).WorkingArea;
        scale=Math.Min(Math.Max(1f,owner.dpi),Math.Min((wa.Width-32f)/700,(wa.Height-72f)/492));
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterParent;
        FormBorderStyle=FormBorderStyle.FixedDialog;ShowInTaskbar=false;MaximizeBox=false;MinimizeBox=true;ShowIcon=false;
        ClientSize=new Size(P(700),P(492));Text="墨窗   ·   我的自选";TopMost=owner.TopMost;
        bool white=owner.pref.white;
        BackColor=white?Color.White:Color.FromArgb(29,31,34);
        ForeColor=white?Color.FromArgb(28,42,56):Color.WhiteSmoke;
        muted=white?Color.FromArgb(81,99,117):Color.FromArgb(180,190,200);
        band=white?Color.FromArgb(242,246,249):Color.FromArgb(46,50,56);
        rule=white?Color.FromArgb(219,226,233):Color.FromArgb(65,69,76);
        accent=white?Color.FromArgb(40,64,85):Color.FromArgb(206,222,235);
        body=Art.FontAt(P(14));small=Art.FontAt(P(12));heading=Art.FontAt(P(17),true);Font=body;
        Caption("我的分组",24,14,128,30,heading,ForeColor);
        count=Caption("",154,15,176,30,small,muted);count.TextAlign=ContentAlignment.MiddleRight;
        Caption("添加股票",370,14,120,30,heading,ForeColor);
        var source=Caption(live==null?"沪深北 A 股  ·  内置名录":"沪深北 A 股  ·  市场名录",495,15,181,30,small,muted);source.TextAlign=ContentAlignment.MiddleRight;
        groups.DropDownStyle=ComboBoxStyle.DropDownList;groups.FlatStyle=FlatStyle.Flat;
        Field(groups,"当前分组",24,55,306);titleBox.MaxLength=24;Field(titleBox,"分组名称",24,55,306);
        create=ActionButton("新建分组",24,94,102,()=>BeginName(false));
        rename=ActionButton("重命名",134,94,94,()=>BeginName(true));
        delete=ActionButton("删除组",236,94,94,DropGroup);
        acceptName=ActionButton("确定",24,94,148,CommitName,true);
        cancelName=ActionButton("取消编辑",180,94,150,()=>Naming(false));
        Field(query,"股票名称、代码或拼音首字母",370,55,306);
        SearchHint.Bind(query,()=>"名称 / 六位代码 / 拼音首字母");
        summary=Caption("",370,94,306,32,small,muted);
        List(members,"分组内股票",24);List(results,"查找结果",370);
        empty=Caption("分组还是空的，请在右侧搜索添加",24,188,306,84,body,muted);
        empty.TextAlign=ContentAlignment.MiddleCenter;empty.BringToFront();
        help=Caption("输入股票名称、代码或拼音首字母\r\n双击结果或按回车添加到当前组",370,188,306,84,body,muted);
        help.TextAlign=ContentAlignment.MiddleCenter;help.BringToFront();
        up=ActionButton("上移",24,372,88,()=>MoveStock(-1));down=ActionButton("下移",120,372,88,()=>MoveStock(1));
        remove=ActionButton("移出分组",216,372,114,RemoveStock);
        add=ActionButton("＋ 添加到当前组",370,372,306,AddStock,true);
        Place(new Panel{BackColor=rule},349,20,1,385);
        Place(new Panel{BackColor=rule},0,424,700,1);
        status=Caption("更改会在保存后生效，仅存于本机。",24,437,422,42,small,muted);
        var cancel=ActionButton("取消",458,442,96,delegate{DialogResult=DialogResult.Cancel;});
        CancelButton=cancel;
        save=ActionButton("保存",564,442,112,SaveChanges,true);
        groups.SelectedIndexChanged+=delegate{
            if(groups.SelectedIndex<0)return;
            SelectedGroup=groups.SelectedIndex;RefreshRows(0);
        };
        members.SelectedIndexChanged+=delegate{Buttons();};
        results.SelectedIndexChanged+=delegate{Buttons();};
        results.MouseDoubleClick+=delegate(object o,MouseEventArgs e){if(results.IndexFromPoint(e.Location)>=0)AddStock();};
        query.TextChanged+=delegate{Search();};
        query.KeyDown+=delegate(object o,KeyEventArgs e){
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;AddStock();}
            if(e.KeyCode==Keys.Down||e.KeyCode==Keys.Up){
                e.SuppressKeyPress=true;int n=results.SelectedIndex+(e.KeyCode==Keys.Up?-1:1);
                if(n>=0&&n<matches.Count)results.SelectedIndex=n;
            }
        };
        results.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;AddStock();}};
        members.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Delete){e.SuppressKeyPress=true;RemoveStock();}};
        titleBox.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;CommitName();}};
        Naming(false);RefreshGroups(index);Search();
        Shown+=delegate{if(newGroup)BeginName(false);else query.Focus();};
    }
    void Buttons(){
        int i=members.SelectedIndex,j=results.SelectedIndex;
        remove.Enabled=i>=0;up.Enabled=i>0;down.Enabled=i>=0&&i+1<Current.Rows.Count;
        delete.Enabled=draft.Groups.Count>1;
        bool duplicate=j>=0&&Current.Rows.Any(s=>s.Id==matches[j].Id);
        add.Enabled=j>=0&&!duplicate;add.BackColor=add.Enabled?accent:band;add.Text=duplicate?"已在当前组":"＋ 添加到当前组";
    }
    void RefreshGroups(int index){
        groups.Items.Clear();foreach(var g in draft.Groups)groups.Items.Add(g.Title);
        groups.SelectedIndex=index;
    }
    void RefreshRows(int index){
        members.BeginUpdate();members.Items.Clear();
        foreach(var row in Current.Rows)members.Items.Add(row);
        members.SelectedIndex=Math.Min(index,Current.Rows.Count-1);members.EndUpdate();
        empty.Visible=Current.Rows.Count==0;count.Text=draft.Groups.Count+" 个分组    /    本组 "+Current.Rows.Count+" 只";
        Buttons();results.Invalidate();
    }
    void Search(){
        results.BeginUpdate();results.Items.Clear();
        matches=Personal.Search(query.Text,live);
        foreach(var row in matches)results.Items.Add(row);
        if(matches.Count>0)results.SelectedIndex=0;
        results.EndUpdate();
        bool blank=query.Text.Trim()=="";
        help.Visible=matches.Count==0;
        summary.Text=blank?"暂未收录的股票可输入「六位代码 名称」":matches.Count==80?"显示前 80 项，继续输入可缩小范围":"找到 "+matches.Count+" 项";
        help.Text=blank?"输入股票名称、代码或拼音首字母\r\n双击结果或按回车添加到当前组":"未找到股票，请核对名称或代码\r\n也可输入六位代码，空格后填写名称";
        if(matches.Count==1&&matches[0].Name=="")summary.Text="名录未收录，请核对代码。可在代码后加空格和名称";
        Buttons();
    }
    internal void AddStock(){
        if(!add.Enabled)return;
        var s=matches[results.SelectedIndex];Current.Rows.Add(Personal.Entry(s.Id,s.Name,Current.Rows.Count));
        RefreshRows(Current.Rows.Count-1);status.Text="已添加 "+s.Code+"  "+sheet.DisplayName(s,s.Name)+"  ·  保存后生效";
        query.Focus();query.SelectAll();
    }
    internal void RemoveStock(){
        int i=members.SelectedIndex;if(i<0)return;
        Current.Rows.RemoveAt(i);RefreshRows(i);status.Text="已移出当前组，其他分组不受影响";
    }
    internal void MoveStock(int step){
        int i=members.SelectedIndex,j=i+step;if(i<0||j<0||j>=Current.Rows.Count)return;
        var s=Current.Rows[i];Current.Rows.RemoveAt(i);Current.Rows.Insert(j,s);RefreshRows(j);
    }
    internal void BeginName(bool edit){
        renaming=edit;titleBox.Text=edit?Current.Title:"";
        Naming(true);titleBox.Focus();titleBox.SelectAll();
        status.Text=edit?"输入新名称后按回车确认":"输入分组名称后按回车创建";
    }
    void Naming(bool active){
        titleBox.Visible=acceptName.Visible=cancelName.Visible=active;
        create.Visible=delete.Visible=rename.Visible=groups.Visible=!active;
        save.Enabled=query.Enabled=members.Enabled=results.Enabled=!active;
        save.BackColor=active?band:accent;
        if(active){remove.Enabled=up.Enabled=down.Enabled=add.Enabled=false;add.BackColor=band;}
        else{Buttons();status.Text="更改会在保存后生效，仅存于本机。";}
    }
    internal void CommitName(){
        string text=titleBox.Text.Trim(),error=Personal.GroupError(draft,text,renaming?Current:null);
        if(error!=null){status.Text=error;titleBox.Focus();return;}
        if(renaming)Current.Title=text;
        else draft.Groups.Add(new Group{Key=Guid.NewGuid().ToString("N"),Title=text});
        RefreshGroups(renaming?SelectedGroup:draft.Groups.Count-1);Naming(false);query.Focus();query.SelectAll();
    }
    internal void DropGroup(){
        if(draft.Groups.Count<=1)return;
        int i=SelectedGroup;deleted.Push(Tuple.Create(i,Current));draft.Groups.RemoveAt(i);SelectedGroup=Math.Min(i,draft.Groups.Count-1);
        RefreshGroups(SelectedGroup);status.Text="已删除分组，Ctrl + Z 撤销，保存后生效";
    }
    internal void SaveChanges(){
        try{Personal.Save(draft,draft.FilePath);DialogResult=DialogResult.OK;}
        catch(Exception e){status.Text=e.Message.StartsWith("文件已被")?e.Message:"未能保存，请检查文件权限和磁盘空间后重试";}
    }
    internal void ToggleVisibility(){
        if(WindowState==FormWindowState.Minimized){WindowState=FormWindowState.Normal;Activate();}
        else WindowState=FormWindowState.Minimized;
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.F3){sheet.ToggleInitials();members.Invalidate();results.Invalidate();status.Text="已切换股票名称显示";return true;}
        if(key==(Keys.Control|Keys.Z)&&!titleBox.Visible&&deleted.Count>0&&(!query.Focused||!query.CanUndo)){
            var last=deleted.Peek();var group=last.Item2;
            if(Personal.GroupError(draft,group.Title,null)!=null){status.Text="存在同名分组，先重命名再撤销";return true;}
            deleted.Pop();int index=Math.Min(last.Item1,draft.Groups.Count);
            draft.Groups.Insert(index,group);RefreshGroups(index);status.Text="已恢复分组";return true;
        }
        if(titleBox.Visible&&key==Keys.Escape){Naming(false);query.Focus();return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void Dispose(bool disposing){
        base.Dispose(disposing);if(disposing){body.Dispose();heading.Dispose();small.Dispose();}
    }
}
}
