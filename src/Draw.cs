using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
namespace InkBar {
internal sealed partial class Sheet {
    Color C(int light,int dark){return Color.FromArgb(unchecked((int)0xff000000)|(pref.white?light:dark));}
    Color Ink{get{return C(0x20262e,0xf4f5f6);}}
    Color Sub{get{return C(0x586371,0xb5bdc6);}}
    Color Muted{get{return C(0x697480,0xa3acb6);}}
    Color Rule{get{return C(0xe6e9ed,0x34383e);}}
    Color Band{get{return C(0xf4f6f8,0x25292e);}}
    Color FocusColor{get{return C(0x334b63,0xd5e1ef);}}
    Color Hover{get{return C(0xeaf0f5,0x343e49);}}
    Color Border{get{return C(0xc8ced5,0x464d55);}}
    Font nameFont,dataFont,titleFont,small,caption,tag,serial;
    float fontScale;
    Dictionary<string,Rectangle> hits=new Dictionary<string,Rectangle>();
    List<int> tabsVisible=new List<int>();
    string Hit(Point point){foreach(var p in hits)if(p.Value.Contains(point))return p.Key;return "";}
    string Tip(string id){
        switch(id){
            case "isolate":return onlyMarked?"返回全组    Ctrl + Enter":"只看勾选项    Ctrl + Enter";
            case "spelling":return "切换股票原名 / 拼音首字母    F3";
            case "office":return "切换字母列标题    F2";
            case "boards":return "行业、概念、地域、风格及成分股";
            case "market":return "沪深北 A 股涨跌与排行";
            case "close":return hot?"隐藏    Ctrl + Alt + H":"隐藏到托盘";
            case "small":return (pref.mini?"展开工作表":"一行模式")+(compactHot?"    Ctrl + Alt + M":"");
            case "more":return "外观、轮播与更多设置";
            case "find":return search.Visible?"关闭搜索":"按股票名或代码搜索    Ctrl + F";
            case "lookup":return "在全市场查找当前关键词";
            case "reload":return "读取最新自选并刷新报价    F5";
            case "group":return LocalName+"    ·    切换分组    ← / →";
            case "manage":case "addStock":return "添加股票或管理分组";
            case "newGroup":return "新建分组";
            case "library":return "切换自选来源    ·    "+LocalName;
            case "prev":return "上一组";
            case "next":return "下一组";
            case "source":return "选择联网行情来源或切回本机模式";
            case "up":return "上一页    Page Up";
            case "down":return "下一页    Page Down";
            case "clear":return "清除筛选";
        }
        if(id.StartsWith("mark:"))return "单击行号勾选或取消勾选";
        if(id.StartsWith("sort"))return new[]{"名称","代码","最新价","涨跌幅","换手率","成交额"}[Int32.Parse(id.Substring(4))]+"    点击排序，再次反向，第三次恢复原顺序";
        if(id.StartsWith("tab")&&book!=null){
            int i=Int32.Parse(id.Substring(3));if(i<book.Groups.Count)return TabTitle(i)+"   ·   "+book.Groups[i].Rows.Count+" 项";
        }
        if(id.StartsWith("r:")){
            int i=Int32.Parse(id.Substring(2));if(i>=view.Count)return "";
            Stock s=view[i];Quote q=Q(s);
            string label=ShortName(s)+"    "+s.Code+"    ·    点击看分时和 K 线";
            if(pref.office)return label+(q==null?"":"    "+q.Time+"\n"+q.Value+"    "+q.Pct+"    F  "+q.ExactAmount(s.Id));
            if(q==null)return label+"\n"+(provider==0?"当前仅显示本地自选":issue.Length>0?issue:"该来源暂无报价");
            return label+"\n"+ProviderName+"    "+(String.IsNullOrEmpty(q.Time)?"未提供时间":q.Time)+"\n"+q.Value+"    "+q.Pct+"    换手率 "+q.Rate+"\n成交额    "+q.ExactAmount(s.Id);
        }
        return "";
    }
    void DropFonts(){
        foreach(var f in new[]{nameFont,dataFont,titleFont,small,caption,tag,serial})if(f!=null)f.Dispose();
    }
    void MakeFonts(){
        if(Math.Abs(fontScale-dpi)<.001)return;
        DropFonts();fontScale=dpi;
        nameFont=Art.FontAt(P(13));titleFont=Art.FontAt(P(14),true);
        small=Art.FontAt(P(12));caption=Art.FontAt(P(11));tag=Art.FontAt(P(12),true);
        dataFont=new Font("Segoe UI",P(14),FontStyle.Regular,GraphicsUnit.Pixel);
        serial=new Font("Segoe UI",P(12),FontStyle.Regular,GraphicsUnit.Pixel);
        search.Font=nameFont;
    }
    Rectangle R(int x,int y,int w,int h){return Rectangle.FromLTRB(P(x),P(y),P(x+w),P(y+h));}
    void Fill(Graphics g,Color color,int x,int y,int w,int h){using(var b=new SolidBrush(color))g.FillRectangle(b,R(x,y,w,h));}
    void Line(Graphics g,Color c,int x,int y,int a,int b){using(var pen=new Pen(c))g.DrawLine(pen,P(x),P(y),P(a),P(b));}
    void T(Graphics g,string text,Font f,Color c,int x,int y,int w,int h,int align=0){
        TextRenderer.DrawText(g,text??"",f,R(x,y,w,h),c,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|
            (align==1?TextFormatFlags.HorizontalCenter:align==2?TextFormatFlags.Right:TextFormatFlags.Left));
    }
    void Number(Graphics g,string text,Color color,int x,int y,int w,int h){
        var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine;
        int max=P(w)-1;
        if(TextRenderer.MeasureText(g,text,dataFont,new Size(3000,999),flags).Width<=max){
            T(g,text,dataFont,color,x,y,w,h,2);return;
        }
        for(int size=P(14)-1;size>=Math.Max(7,P(9));size--){
            using(var font=new Font("Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel)){
                if(TextRenderer.MeasureText(g,text,font,new Size(3000,999),flags).Width<=max){
                    T(g,text,font,color,x,y,w,h,2);return;
                }
            }
        }
        T(g,"—",serial,Muted,x,y,w,h,2);
    }
    bool Zone(string id,int x,int y,int w,int h){var r=R(x,y,w,h);hits[id]=r;return r.Contains(pointer);}
    void Glyph(Graphics g,string type,int x,int y,int size,Color color){
        var state=g.Save();g.TranslateTransform(P(x),P(y));g.ScaleTransform(P(size)/20f,P(size)/20f);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(color,1.55f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        using(var brush=new SolidBrush(color)){
            switch(type){
                case "book":
                    g.DrawRectangle(pen,2,2,16,16);g.DrawLine(pen,2,7,18,7);g.DrawLine(pen,7,7,7,18);
                    g.DrawLine(pen,2,12.5f,18,12.5f);g.FillRectangle(brush,2,2,16,4);break;
                case "find":g.DrawEllipse(pen,2.5f,2.5f,11,11);g.DrawLine(pen,12,12,17.5f,17.5f);break;
                case "x":g.DrawLine(pen,5,5,15,15);g.DrawLine(pen,5,15,15,5);break;
                case "reload":g.DrawArc(pen,3,3,14,14,-35,291);g.DrawLines(pen,new[]{new Point(17,2),new Point(17,7),new Point(12,7)});break;
                case "small":g.DrawRectangle(pen,2,4,16,12);g.DrawLine(pen,5,12,15,12);break;
                case "expand":g.DrawRectangle(pen,2,3,16,14);g.DrawLine(pen,2,8,18,8);break;
                case "more":for(int i=0;i<3;i++)g.FillEllipse(brush,2.7f+i*6,8.7f,2.6f,2.6f);break;
                case "close":g.DrawLine(pen,3,10,17,10);break;
                case "down":g.DrawLines(pen,new[]{new Point(4,7),new Point(10,13),new Point(16,7)});break;
                case "up":g.DrawLines(pen,new[]{new Point(4,13),new Point(10,7),new Point(16,13)});break;
                case "prev":g.DrawLines(pen,new[]{new Point(12,4),new Point(6,10),new Point(12,16)});break;
                case "next":g.DrawLines(pen,new[]{new Point(8,4),new Point(14,10),new Point(8,16)});break;
                case "chart":g.DrawLines(pen,new[]{new Point(2,14),new Point(7,9),new Point(11,12),new Point(18,4)});break;
                case "check":g.DrawLines(pen,new[]{new Point(4,10),new Point(8,14),new Point(16,6)});break;
                case "grip":for(int j=0;j<3;j++)for(int i=0;i<2;i++)g.FillEllipse(brush,6+i*6,3+j*6,2.5f,2.5f);break;
            }
        }
        g.Restore(state);
    }
    void Btn(Graphics g,string id,string icon,int x,int y,int side=28,int glyph=17){
        bool hover=Zone(id,x,y,side,side);
        if(hover)Art.Round(g,Hover,R(x,y,side,side),P(5));
        Glyph(g,icon,x+(side-glyph)/2,y+(side-glyph)/2,glyph,hover?Ink:Sub);
    }
    void Header(Graphics g){
        if(!search.Visible&&Zone("office",5,4,33,32))Art.Round(g,Hover,R(7,5,31,30),P(5));
        Glyph(g,search.Visible?"find":"book",14,11,18,FocusColor);
        if(!search.Visible){
            bool on=Zone("group",38,4,IsMine?114:185,32);
            string title=Active==null?"工作表":TabTitle(group);
            int tw=Math.Min(IsMine?90:158,(int)Math.Ceiling(TextRenderer.MeasureText(g,title,titleFont,new Size(9999,999),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width/dpi)+3);
            T(g,title,titleFont,on?FocusColor:Ink,42,0,tw,40);
            Glyph(g,"down",46+tw,13,14,Sub);
            if(IsMine){
                bool edit=Zone("manage",153,7,65,26);
                Art.Round(g,edit?Hover:Band,R(153,7,65,26),P(5));
                T(g,"＋ 管理",small,FocusColor,153,7,65,26,1);
            }
            if(marked.Count>0){
                bool active=Zone("isolate",229,7,77,26);
                Art.Round(g,onlyMarked?FocusColor:active?Hover:Band,R(229,7,77,26),P(5));
                T(g,onlyMarked?"返回全组":"只看 "+marked.Count+" 项",small,onlyMarked?BackColor:FocusColor,229,7,77,26,1);
            }else if(!pref.office){
                bool over=Zone("library",224,7,80,26);
                Art.Round(g,over?Hover:Band,R(224,7,80,26),P(5));
                T(g,"自选来源",small,Sub,225,7,64,26,1);
                Glyph(g,"down",287,14,12,Sub);
            }
        }else{
            Line(g,FocusColor,41,33,221,33);
            bool select=Zone("lookup",229,7,78,26);
            Art.Round(g,select?Hover:Band,R(229,7,78,26),P(5));
            T(g,"搜全市场",small,FocusColor,229,7,78,26,1);
        }
        if(!search.Visible&&marked.Count==0){
            bool on=Zone("find",309,7,110,26);
            Art.Round(g,on?Hover:Band,R(309,7,110,26),P(5));
            Glyph(g,"find",317,12,16,Sub);
            T(g,"名称 / 代码",small,Sub,341,7,76,26);
        }else Btn(g,"find",search.Visible?"x":"find",311,6);
        Btn(g,"reload","reload",423,6);
        Line(g,Rule,458,12,458,28);
        Btn(g,"small","small",465,6);
        Btn(g,"more","more",496,6);
        Btn(g,"close","close",526,6);
    }
    void Column(Graphics g,int i,string label,int x,int w,int align){
        if(pref.office){label=((char)('A'+i-(pref.codeOnly?1:0))).ToString();align=1;}
        bool active=i==sort;
        bool hover=Zone("sort"+i,x,40,w,29);
        if(hover||active)Fill(g,Hover,x,40,w,29);
        T(g,label,small,active?Ink:Sub,x+7,40,w-14-(active?13:0),29,align);
        if(active)Glyph(g,desc?"down":"up",x+w-19,48,12,Ink);
    }
    void Rows(Graphics g){
        int end=69+30*pref.rows;
        Fill(g,Band,0,40,558,29);
        T(g,"#",serial,Muted,0,40,39,29,1);
        if(!pref.codeOnly){
            Column(g,0,pref.stockInitials?"首字母":"名称",39,pref.office?135:81,0);
            if(!pref.office){
                bool spell=Zone("spelling",120,40,54,29);
                Art.Round(g,spell?Hover:BackColor,R(123,44,46,21),P(4));
                T(g,pref.stockInitials?"原名":"拼音",small,FocusColor,123,44,46,21,1);
            }
            Column(g,1,"代码",174,67,0);
        }else Column(g,1,"代码",39,202,0);
        Column(g,2,"最新价",241,77,2);Column(g,3,"涨跌幅",318,76,2);Column(g,4,"换手率",394,76,2);Column(g,5,"成交额",470,80,2);
        Line(g,Rule,0,40,558,40);Line(g,Rule,0,68,558,68);
        if(view.Count==0){
            string msg=book==null?(localError!=""?localError:"正在连接本机自选库…"):search.Text!=""?"本组没有匹配项":"这个分组还没有标的";
            int y=69+(end-69)/2;
            T(g,msg,nameFont,Sub,10,y-22,538,25,1);
            if(book==null||search.Text!=""){
                Zone(book==null?"pickLibrary":"clear",183,y+3,192,26);
                T(g,book==null?"点击自选来源，或按 F5 重试":"清除筛选",small,FocusColor,20,y+4,518,24,1);
            }else if(IsMine){
                Zone("addStock",168,y+3,110,26);Zone("newGroup",286,y+3,104,26);
                Art.Round(g,FocusColor,R(168,y+3,110,26),P(5));
                T(g,"＋ 添加股票",small,BackColor,168,y+3,110,26,1);
                Art.Round(g,Band,R(286,y+3,104,26),P(5));
                T(g,"新建分组",small,FocusColor,286,y+3,104,26,1);
            }else T(g,"在"+LocalName+"中添加后会自动同步",small,Muted,20,y+4,518,24,1);
            return;
        }
        for(int i=0;i<pref.rows;i++){
            int y=69+i*30,index=first+i;
            if(index<view.Count){
                var s=view[index];Quote q=Q(s);
                bool markHover=Zone("mark:"+index,0,y,39,30);
                bool hover=Zone("r:"+index,39,y,511,30);
                if(s.Id==selectedId){Fill(g,Hover,1,y,550,30);Fill(g,FocusColor,1,y,3,30);}
                else if(hover)Fill(g,Band,1,y,550,30);
                if(marked.Contains(s.Id)){
                    Art.Round(g,FocusColor,R(12,y+7,16,16),P(3));Glyph(g,"check",12,y+7,16,BackColor);
                }else if(markHover){
                    using(var pen=new Pen(Muted))g.DrawRectangle(pen,R(13,y+8,14,14));
                }else T(g,(index+1).ToString(),serial,Muted,2,y,35,30,1);
                if(!pref.codeOnly){
                    T(g,ShortName(s),nameFont,Ink,46,y,123,30);
                    T(g,s.Code,serial,Sub,181,y,59,30);
                }else T(g,s.Code,dataFont,Ink,46,y,189,30);
                Number(g,q==null?"—":q.Value,q==null?Muted:Ink,243,y,68,30);
                Number(g,q==null?"—":q.Pct,q==null?Muted:Ink,320,y,67,30);
                Number(g,q==null?"—":q.Rate,q==null?Muted:Ink,396,y,67,30);
                Number(g,q==null?"—":Quote.Money(q.Amount),q==null?Muted:Ink,472,y,71,30);
            }
            if(pref.grid)Line(g,Rule,1,y+29,557,y+29);
        }
        if(pref.grid){
            foreach(int x in new[]{39,174,241,318,394,470})if(x!=174||!pref.codeOnly)Line(g,Rule,x,40,x,end-1);
        }
        if(view.Count>pref.rows){
            int track=end-76,thumb=Math.Max(16,track*pref.rows/view.Count);
            int top=72+(track-thumb)*first/(view.Count-pref.rows);
            bool over=Zone("scroll",550,69,8,end-69);
            Art.Round(g,over?Muted:Border,R(552,top,3,thumb),Math.Max(1,P(1)));
        }
    }
    void Tabs(Graphics g){
        int y=69+pref.rows*30;Fill(g,Band,0,y,558,35);
        Line(g,Rule,0,y,558,y);tabsVisible.Clear();
        Btn(g,"prev","prev",6,y+6,23,14);Btn(g,"next","next",30,y+6,23,14);
        Line(g,Border,58,y+10,58,y+25);
        if(book==null)return;
        int left=65;
        int[] widths=book.Groups.Select((a,idx)=>Math.Min(135,Math.Max(52,(int)Math.Ceiling(TextRenderer.MeasureText(g,TabTitle(idx),tag,new Size(9999,999),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width/dpi)+28))).ToArray();
        tabFirst=Math.Min(group,tabFirst);
        while(tabFirst<group&&widths.Skip(tabFirst).Take(group-tabFirst+1).Sum()>486)tabFirst++;
        while(tabFirst>0&&widths.Skip(tabFirst-1).Take(group-tabFirst+2).Sum()<=486)tabFirst--;
        for(int i=tabFirst;i<book.Groups.Count;i++){
            int w=widths[i];if(left+w>553)break;
            bool selected=i==group;
            bool hover=Zone("tab"+i,left,y,w,35);tabsVisible.Add(i);
            if(selected){
                Fill(g,BackColor,left,y,w,34);
                Line(g,Rule,left,y,left,y+34);Line(g,Rule,left+w,y,left+w,y+34);
                Fill(g,FocusColor,left+1,y+32,w-1,2);
            }else if(hover)Fill(g,Hover,left,y+1,w,33);
            T(g,TabTitle(i),selected?tag:small,selected?FocusColor:Sub,left+6,y,w-12,34,1);
            left+=w;
        }
    }
    void Footer(Graphics g){
        int y=104+pref.rows*30;
        Line(g,Rule,0,y,558,y);
        Btn(g,"up","up",5,y+1,23,13);Btn(g,"down","down",29,y+1,23,13);
        string count=view.Count>0?(first+1)+"–"+Math.Min(view.Count,first+N)+" / "+view.Count:"0 项";
        T(g,count,serial,Sub,56,y,75,26);
        foreach(string key in new[]{"boards","market"}){
            int x=key=="boards"?133:181;int w=key=="boards"?46:57;
            bool over=Zone(key,x,y,w,26);
            if(over)Fill(g,Hover,x,y+1,w,24);
            T(g,key=="boards"?"板块":"全市场",tag,FocusColor,x,y,w,26,1);
        }
        Line(g,Rule,131,y+6,131,y+20); Line(g,Rule,180,y+6,180,y+20);
        string status=localError!=""?"本机同步异常":book==null?"":hint!=""?hint:issue!=""?issue:onlineBusy&&fetched==DateTime.MinValue?"正在查询…":provider==0?"分时 / K 线":fetched==DateTime.MinValue?"":(Session.PreOpen(Session.Now)?Session.Stage(Session.Now)+" "+fetched.ToString("HH:mm:ss"):"查 "+fetched.ToString("HH:mm:ss")+" · "+WaitSeconds+"秒");
        if(provider!=0&&issue==""&&fetched!=DateTime.MinValue&&quotes.Items.Count<view.Count&&hint==""&&!onlineBusy)status="部分缺失 "+fetched.ToString("HH:mm:ss");
        T(g,status,caption,Sub,241,y,194,26,2);
        Line(g,Rule,442,y+6,442,y+20);
        bool on=Zone("source",445,y,113,26);
        if(on||provider==0)Fill(g,on?Hover:Band,445,y+1,112,24);
        T(g,SourceLabel,small,FocusColor,452,y,77,26,2);
        Glyph(g,"down",533,y+6,13,FocusColor);
    }
    void Mini(Graphics g){
        bool hover=Zone("group",1,1,24,32);
        Glyph(g,"grip",4,9,16,hover?Ink:Muted);
        int extra=(pref.slots-1)*271;
        if(view.Count==0)T(g,Active==null?"正在读取…":"空分组",nameFont,Muted,28,0,240,34);
        for(int k=0;k<pref.slots&&first+k<view.Count;k++){
            int offset=k*271,index=first+k;var stock=view[index];
            if(k>0)Line(g,Border,offset+16,6,offset+16,28);
            bool focus=Zone("r:"+index,offset+25,1,provider==0&&k==0?101:250,32);
            if(focus)Fill(g,Band,offset+25,1,250,32);
            string name=pref.codeOnly?stock.Code:ShortName(stock);
            T(g,name,nameFont,Ink,offset+30,0,91,34);
            Line(g,Rule,offset+127,8,offset+127,26);
            if(provider==0){
                if(k==0){
                    Zone("source",132,1,145,32);
                    T(g,"启用行情",small,FocusColor,139,0,133,34,1);
                }else T(g,"—",small,Muted,offset+139,0,133,34,1);
            }else{
                var q=Q(stock);
                if(q==null)T(g,onlineBusy?"查询中…":issue!=""?"查询失败":"暂无报价",small,Sub,offset+138,0,138,34,1);
                else{
                    Number(g,q.Value,Ink,offset+131,0,70,34);
                    Number(g,q.Pct,Ink,offset+203,0,71,34);
                }
            }
        }
        Btn(g,"small","expand",285+extra,4,26,16);
    }
    void Mirror(Graphics g){
        Glyph(g,"grip",1,(int)(Height/dpi/2)-7,13,Muted);
        if(mirror==null){Art.Text(g,mirrorStatus??"",new Rectangle(P(16),1,Width-P(22),Height-2),small,Sub,true);return;}
        double scale=Math.Min(mirrorZoom,Math.Min((Width-P(20)+.5)/mirror.Width,(Height-P(6)+.5)/mirror.Height));
        int iw=Math.Max(1,(int)Math.Round(mirror.Width*scale)),ih=Math.Max(1,(int)Math.Round(mirror.Height*scale));
        Art.Draw(g,mirror,new Rectangle(P(15),(Height-ih)/2,iw,ih));
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        hits.Clear();
        if(mirroring)Mirror(g);
        else if(pref.mini)Mini(g);
        else{Header(g);Rows(g);Tabs(g);Footer(g);}
        using(var pen=new Pen(Border))g.DrawRectangle(pen,0,0,Width-1,Height-1);
    }
}
}
