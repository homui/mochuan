using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace InkBar {
internal sealed partial class Sheet {
    internal Explorer explorer;
    internal Universe universe;
    internal bool marketAllowed;
    internal string DbPath{get{return book==null?null:book.FilePath;}}
    internal void ShowData(Stock s,int page){
        if(s!=null){selectedId=s.Id;ResetRotation();Invalidate();}
        if(explorer==null||explorer.IsDisposed){
            explorer=new Explorer(this);if(demo)explorer.Opacity=0;explorer.Show(this);
        }
        explorer.SetPage(page,s,null,true);explorer.Activate();
    }
    void EndData(){
        if(explorer!=null&&!explorer.IsDisposed)explorer.Close();
        explorer=null;
    }
}
internal sealed partial class Explorer:Form {
    readonly Sheet sheet;
    readonly Dictionary<string,Rectangle> buttons=new Dictionary<string,Rectangle>();
    TextBox filter=new TextBox();
    Font normal,bold,small,num,large;
    float d;
    int P(double n){return (int)Math.Round(n*d);}
    Rectangle R(int x,int y,int w,int h){return Rectangle.FromLTRB(P(x),P(y),P(x+w),P(y+h));}
    Color ink,secondary,bg,line,soft,accent,hover;
    internal int page,period,source,limit=65,skip,offset,kind,trend,sortCol=3;
    internal bool asc;
    internal Stock current;
    internal Board board;
    internal List<Board> groups=new List<Board>();
    internal List<Stock> rows=new List<Stock>();
    internal List<Candle> bars=new List<Candle>();
    Universe scope=new Universe();
    internal Universe U{get{return page==2?sheet.universe:scope;}}
    bool busyMarket,disposed;
    string chartMessage="",marketMessage="",hot="",down="";
    CancellationTokenSource mkt,chart;
    Point cursor=new Point(-1,-1),anchor;
    bool dragging;
    const int Count=12;
    int Total{get{return page==1?groups.Count:rows.Count;}}
    internal Explorer(Sheet owner){
        sheet=owner;Icon=owner.Icon;Text="墨窗  ·  数据明细";ShowInTaskbar=false;TopMost=sheet.TopMost;
        AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
        DoubleBuffered=true;KeyPreview=true;StartPosition=FormStartPosition.Manual;
        var a=Screen.FromControl(owner).WorkingArea;
        d=Math.Min(sheet.dpi,Math.Min((a.Width-16)/660f,(a.Height-16)/560f));
        ClientSize=new Size(P(660),P(560));
        int x=owner.Left-Width-P(8);if(x<a.Left)x=owner.Right+P(8);
        Location=new Point(Math.Max(a.Left,Math.Min(a.Right-Width,x)),Math.Max(a.Top,Math.Min(a.Bottom-Height,owner.Top)));
        SetChartScale(d);
        bg=BackColor=sheet.BackColor;bool light=sheet.pref.white;
        ink=light?Color.FromArgb(32,39,47):Color.WhiteSmoke;
        secondary=light?Color.FromArgb(89,103,119):Color.FromArgb(191,200,212);
        accent=light?Color.FromArgb(42,66,88):Color.FromArgb(211,225,240);
        line=light?Color.FromArgb(220,227,233):Color.FromArgb(66,74,83);
        soft=light?Color.FromArgb(244,247,249):Color.FromArgb(40,45,50);
        hover=light?Color.FromArgb(228,237,244):Color.FromArgb(56,70,81);
        filter.Font=normal;filter.BorderStyle=BorderStyle.None;filter.BackColor=bg;filter.ForeColor=ink;
        filter.SetBounds(P(494),P(57),P(142),P(20));filter.Visible=false;
        filter.TextChanged+=delegate{if(settingSearch)return;selectedRow="";ReleaseRank();offset=0;ListRows();};Controls.Add(filter);
        RestoreChart();ReadSaved();StartTimer();
        if(sheet.universe==null)sheet.universe=new Universe();
    }
    void SectorTab(int type){
        CancelMarket();ReleaseRank();selectedRow="";kind=type;scope=new Universe();marketDue=0;offset=0;
        filter.Clear();ListRows();EnterList();
    }
    internal void SearchFor(string term){filter.Text=term;filter.Focus();filter.SelectAll();}
    internal void NameModeChanged(){
        if((page==2||page==3)&&sortCol==0)ListRows();else Invalidate();
    }
    string MarketLabel(Stock s){
        Quote q;string name=s.Name;
        if(String.IsNullOrWhiteSpace(name))name=U.Prices.TryGetValue(s.Id,out q)?q.Name:"名称待查";
        return sheet.DisplayName(s,name);
    }
    internal void ListRows(){
        if(disposed)return;
        if(U==null||page==0){Invalidate();return;}
        string term=filter.Text.Trim();
        if(page==1){
            var all=U.Boards.AsEnumerable();
            if(term!="")all=all.Where(b=>(b.Name+" "+b.Id).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);
            groups=all.ToList();
            groups.Sort(delegate(Board a,Board b){
                int comp;
                if(sortCol==0)comp=string.Compare(a.Name,b.Name);
                else if(sortCol==1)comp=kind==0?String.CompareOrdinal(a.Kind,b.Kind):a.Size.CompareTo(b.Size);
                else if(sortCol==2)comp=kind==0?String.CompareOrdinal(a.Id,b.Id):a.Up.CompareTo(b.Up);
                else{
                    var x=sortCol==4?a.Amount:a.Rate;var y=sortCol==4?b.Amount:b.Rate;
                    if(x.HasValue!=y.HasValue)return x.HasValue?-1:1;
                    comp=Nullable.Compare(x,y);
                }
                if(comp==0)return String.CompareOrdinal(a.Id,b.Id);
                return asc?comp:-comp;
            });
        }else{
            var pool=U.All;
            var list=pool.Rows.AsEnumerable();
            if(term!="")list=list.Where(s=>s.Matches(term,s.Name??(QuoteOf(s)==null?"":QuoteOf(s).Name)));
            if(trend!=0)list=list.Where(s=>{var q=QuoteOf(s);return trend==4?q==null:q!=null&&(trend==1?q.Change>0:trend==2?q.Change==0:q.Change<0);});
            rows=list.ToList();
            rows.Sort(delegate(Stock a,Stock b){
                int comp;
                if(sortCol==0)comp=string.Compare(MarketLabel(a),MarketLabel(b));
                else if(sortCol==1)comp=string.CompareOrdinal(a.Code,b.Code);
                else{
                    Quote qa=QuoteOf(a),qb=QuoteOf(b);
                    decimal? x=Quote.Metric(qa,sortCol),y=Quote.Metric(qb,sortCol);
                    if(x.HasValue!=y.HasValue)return x.HasValue?-1:1;
                    comp=Nullable.Compare(x,y);
                }
                if(comp==0)return String.CompareOrdinal(a.Code,b.Code);
                return asc?comp:-comp;
            });
        }
        offset=Math.Min(offset,Math.Max(0,Total-1)/Count*Count);Invalidate();
    }
    Quote QuoteOf(Stock s){Quote q;return U.Prices.TryGetValue(s.Id,out q)?q:null;}
    internal void CancelChart(){if(chart!=null){chart.Cancel();chart=null;}}
    void Txt(Graphics g,string text,int x,int y,int w,int h,Font font,Color color,int align=0){
        TextRenderer.DrawText(g,text??"",font,R(x,y,w,h),color,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis|(align==2?TextFormatFlags.Right:align==1?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
    }
    void Fill(Graphics g,Color c,int x,int y,int w,int h){using(var b=new SolidBrush(c))g.FillRectangle(b,R(x,y,w,h));}
    void Line(Graphics g,Color c,int x,int y,int x2,int y2){using(var p=new Pen(c))g.DrawLine(p,P(x),P(y),P(x2),P(y2));}
    void Button(Graphics g,string id,string label,int x,int y,int w,bool active=false,int height=28){
        var rect=R(x,y,w,height);buttons[id]=rect;
        Art.Round(g,active?accent:hot==id?hover:soft,rect,P(5));
        Txt(g,label,x+2,y,w-4,height,small,active?bg:ink,1);
    }
    protected override void OnPaint(PaintEventArgs e){
        buttons.Clear();paintedRows.Clear();var g=e.Graphics;
        if(sheet.IsMine&&sheet.book!=indexedBook)IndexSaved(sheet.book);
        PaintNavigation(g);
        Line(g,line,1,46,659,46);
        if(page==0&&current!=null)Chart(g);else Table(g);
        if(expanded)DrawDepth(g);
        if(tapeOpen)DrawTrades(g);
        PaintSaveLayer(g);
        using(var pen=new Pen(line))g.DrawRectangle(pen,0,0,Width-1,Height-1);
    }
    void Table(Graphics g){
        int extra=page==2?24:0,step=page==2?27:29;
        Txt(g,"搜索",448,50+extra/2,42,29,small,secondary);
        Line(g,line,491,79+extra/2,638,79+extra/2);

        if(page==1){
            var types=new[]{"所属板块","行业","概念","地域","风格"};
            for(int i=current==null?1:0;i<5;i++)Button(g,"type"+i,types[i],16+i*79,53,72,kind==i);
            Txt(g,kind==0&&current!=null?sheet.ShortName(current)+" 的板块":"板块  "+groups.Count,16,89,173,30,bold,ink);
            if(kind==1){
                Button(g,"tier1","一级",183,91,56,!level2,26);Button(g,"tier2","二级",245,91,56,level2,26);
            }
            string guide=U.QuoteAt==""?"在线板块":U.Origin+"板块涨跌幅  ·  点击查看成分股";
            Txt(g,guide,312,89,332,30,small,secondary,2);
        }else{
            var b=U.All;
            if(page==3){Txt(g,board.Name,18,50,189,32,bold,ink);Txt(g,"成分股",211,50,62,32,small,secondary);}
            else PaintFlow(g);
            if(page==3&&b.Amount.HasValue)Txt(g,"成交额  "+Quote.Money(b.Amount),280,50,142,32,small,secondary,2);
            int n=b.Rows.Count-b.Up-b.Down-b.Even;
            string[] labels={"全部  "+b.Rows.Count,"上涨  "+b.Up,"平盘  "+b.Even,"下跌  "+b.Down,"缺报价  "+n};
            for(int i=0;i<5;i++)Button(g,"filter"+i,U.Prices.Count==0&&i>0?labels[i].Split(' ')[0]+"  —":labels[i],16+127*i,89+extra,120,trend==i);
        }
        Fill(g,soft,1,127+extra,658,30);
        string[] cols=page==1?new[]{"板块名称",kind==0?"类别":"成分股",kind==0?"板块代码":"上涨家数","涨跌幅","成交额"}:new[]{"股票名称","代码","最新价","涨跌幅","换手率","成交额"};
        int[] pos=page==1?new[]{47,210,282,431,532,643}:new[]{47,170,238,315,400,481,602};
        if(page!=1)Txt(g,"自选",603,127+extra,46,30,small,secondary,1);
        for(int i=0;i<cols.Length;i++){
            int colWidth=pos[i+1]-pos[i];
            if(page!=1&&i==0){
                colWidth=74;
                if(sheet.pref.stockInitials)cols[0]="首字母";
                Button(g,"spelling",sheet.pref.stockInitials?"原名":"拼音",122,131+extra,44,sheet.pref.stockInitials,22);
            }
            buttons["sort"+i]=R(pos[i],127+extra,colWidth,30);
            Txt(g,cols[i]+(sortCol==i?(asc?"  ↑":"  ↓"):""),pos[i],127+extra,colWidth-4,30,small,secondary,i<2?0:2);
        }
        for(int i=0;i<Count&&offset+i<Total;i++){
            int idx=offset+i,y=157+extra+step*i;string id="row"+idx;
            buttons[id]=R(3,y,page==1?653:599,step);
            paintedRows[id]=RowIdentity(id);
            bool selected=selectedRow!=""&&paintedRows[id]==selectedRow;
            if(hot==id||selected)Fill(g,hot==id?hover:soft,3,y,653,step);
            if(selected)Fill(g,accent,4,y+4,3,step-8);
            Txt(g,(idx+1).ToString(),2,y,37,step,small,secondary,1);
            if(page==1){
                var b=groups[idx];Txt(g,b.Name,47,y,157,step,normal,ink);
                Txt(g,kind==0?b.Kind:b.Size<0?"—":b.Size.ToString(),210,y,66,step,kind==0?normal:num,secondary);
                Txt(g,kind==0?b.Id:b.Up<0?"—":b.Up.ToString(),282,y,143,step,num,ink,2);
                Txt(g,b.Rate.HasValue?(b.Direct.HasValue?"":"≈ ")+b.Rate.Value.ToString("+0.00;-0.00;0.00")+"%":"—",431,y,95,step,num,ink,2);
                Txt(g,Quote.Money(b.Amount),532,y,105,step,num,ink,2);
            }else{
                var s=rows[idx];var q=ScreenQuote(s);
                Txt(g,MarketLabel(s),47,y,117,step,normal,ink);Txt(g,s.Code,170,y,62,step,num,secondary);
                string price=q==null?"—":q.Value;
                Txt(g,price,238,y,71,step,price.Length>8?small:num,ink,2);Txt(g,q==null?"—":q.Pct,315,y,79,step,num,ink,2);
                Txt(g,q==null?"—":q.Rate,400,y,75,step,num,ink,2);
                Txt(g,q==null?"—":Quote.Money(q.Amount),481,y,115,step,num,ink,2);
                string add="add"+idx;buttons[add]=R(603,y,48,step);paintedRows[add]=s.Id;
                bool saved=savedIds.Contains(s.Id);
                Art.Round(g,hot==add?hover:soft,R(611,y+3,30,step-6),P(4));
                Txt(g,saved?"✓":"＋",604,y-1,44,step,bold,accent,1);
            }
            Line(g,line,16,y+step-1,644,y+step-1);
        }
        if(Total==0){
            string message=!sheet.marketAllowed?"点击左下角开启在线行情":marketMessage!=""?marketMessage:busyMarket?"正在读取在线行情…":
                sheet.marketPaused?"已暂停，点击继续加载":page==1&&kind==0&&filter.Text.Length==0?"腾讯暂未提供该股票的所属板块":"没有匹配项，请更换分类或清空搜索。";
            Txt(g,message,18,265,625,64,normal,secondary,1);
        }
        Line(g,line,1,512,659,512);
        PaintLiveFooter(g);
        Button(g,"prev","‹",463,523,32);Txt(g,(Total==0?0:offset/Count+1)+" / "+((Total+Count-1)/Count),499,521,109,32,small,ink,1);Button(g,"next","›",612,523,32);
    }
}
}

