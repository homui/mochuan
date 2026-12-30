using System; using System.Linq; using System.Drawing; using System.Drawing.Drawing2D; using System.Globalization; using System.Windows.Forms; namespace InkBar { internal sealed partial class Explorer:Form {
    string Price(double x){return x.ToString("0.00##",CultureInfo.InvariantCulture);}
    double MA(int index,int size){
        double value=0;for(int j=index-size+1;j<=index;j++)value+=bars[j].Close;
        return value/size;
    }
    void CandleStats(Graphics g,Candle b){
        bool mainland=current.Id.StartsWith("0.")||current.Id.StartsWith("1.");
        string volume=b.VolumeMissing?"—":b.Vol.ToString("#,##0.##",CultureInfo.InvariantCulture)+(mainland?" 手":"");
        string amount=Quote.Money(b.Amount)+(mainland&&b.Amount.HasValue?"元":"");
        string rate=b.Turnover.HasValue?b.Turnover.Value.ToString("0.00",CultureInfo.InvariantCulture)+"%":"—";
        Art.Round(g,soft,R(16,123,628,30),P(5));
        Txt(g,"成交量",26,123,46,30,normal,secondary);
        Txt(g,volume,78,123,170,30,bold,ink);
        Line(g,line,252,130,252,146);
        Txt(g,"成交额",270,123,48,30,normal,secondary);
        Txt(g,amount,322,123,142,30,bold,ink);
        Line(g,line,470,130,470,146);
        Txt(g,"换手率",488,123,48,30,normal,secondary);
        Txt(g,rate,540,123,94,30,bold,ink,2);
    }
    void Chart(Graphics g){
        if(Reviewing){DrawReview(g);return;}
        if(ChartHeader(g))return;
        int stop=bars.Count-skip,start=Math.Max(0,stop-limit),n=stop-start;
        var subset=bars.GetRange(start,n);
        double max=subset.Max(b=>b.High),min=subset.Min(b=>b.Low);
        for(int j=start;j<stop;j++)foreach(int size in new[]{5,20})if(j>=size-1){
            double v=MA(j,size);max=Math.Max(max,v);min=Math.Min(min,v);
        }
        bool byAmount=sheet.feeds.candleAmountBars;
        Func<Candle,double> metric=b=>byAmount?(double)(b.Amount??0):b.Vol;
        bool available=subset.Any(b=>byAmount?b.Amount.HasValue:!b.VolumeMissing);
        double peak=subset.Max(metric),pad=Math.Max(.001,(max-min)*.07);max+=pad;min-=pad;
        double width=545.0/n;
        Func<int,int> x=i=>P(20+(i-start+.5)*width);
        Func<double,int> y=v=>P(162+219*(max-v)/(max-min));
        bool over=(R(20,162,545,220).Contains(cursor)||R(20,418,545,48).Contains(cursor));
        int at=over?Math.Max(start,Math.Min(stop-1,start+(int)((cursor.X/d-20)/width))):stop-1;
        var chosen=bars[at];string change="";
        if(at>0&&bars[at-1].Close!=0)change=((chosen.Close/bars[at-1].Close-1)*100).ToString("+0.00;-0.00;0.00")+"%";
        Txt(g,chosen.Date,18,92,104,32,bold,ink);
        string values="开 "+Price(chosen.Open)+"    高 "+Price(chosen.High)+"    低 "+Price(chosen.Low)+"    收 "+Price(chosen.Close);
        Txt(g,values,126,92,420,32,normal,ink);
        Txt(g,change,543,92,100,32,bold,ink,2);
        CandleStats(g,chosen);
        Button(g,"volumeBars","成交量",18,388,63,!byAmount,24);
        Button(g,"amountBars","成交额",87,388,63,byAmount,24);
        Txt(g,at>=4?"实线 MA5  "+MA(at,5).ToString("0.00#"):"",169,387,146,26,small,secondary);
        Txt(g,at>=19?"虚线 MA20  "+MA(at,20).ToString("0.00#"):"",315,387,153,26,small,secondary);
        Txt(g,"空心阳线  /  实心阴线",469,387,174,26,small,secondary,2);
        for(int k=0;k<=4;k++){
            int yp=y(max-(max-min)*k/4);
            using(var pen=new Pen(line))g.DrawLine(pen,P(20),yp,P(565),yp);
            Txt(g,(max-(max-min)*k/4).ToString(max-min<1?"0.000":"0.00"),567,150+(int)Math.Round(219*k/4.0),77,24,small,secondary,2);
        }
        Line(g,line,20,417,565,417);
        if(available){
            string topLabel=byAmount?Quote.Money(subset.Max(b=>b.Amount)):Quote.Money((decimal)Math.Min(peak,1e20));
            Txt(g,topLabel,567,410,77,22,small,secondary,2);
            Txt(g,"0",567,452,77,22,small,secondary,2);
        }else{
            string why="当前区间暂无"+(byAmount?"成交额":"成交量");
            if(source!=2&&(current.Id.StartsWith("0.")||current.Id.StartsWith("1."))){
                Txt(g,why,22,423,305,36,small,secondary,2);
                Button(g,"pick2","切到腾讯",342,428,86,false,26);
            }else Txt(g,why,20,423,545,36,small,secondary,1);
        }
        using(var pen=new Pen(ink,Math.Max(1,d*.8f)))
        using(var fill=new SolidBrush(ink))using(var clear=new SolidBrush(bg))
        using(var gray=new SolidBrush(secondary))using(var focus=new SolidBrush(accent)){
            int w=Math.Max(1,P(Math.Min(22,width*.62)));
            for(int i=start;i<stop;i++){
                var b=bars[i];int cx=x(i),top=Math.Min(y(b.Open),y(b.Close)),h=Math.Abs(y(b.Open)-y(b.Close));
                g.DrawLine(pen,cx,y(b.High),cx,y(b.Low));
                var r=new Rectangle(cx-w/2,top,w,Math.Max(1,h));
                if(b.Close>=b.Open&&w>2){g.FillRectangle(clear,r);g.DrawRectangle(pen,r);}else g.FillRectangle(fill,r);
                double value=metric(b);
                if(value>0&&peak>0){
                    int vh=Math.Max(1,P(46*value/peak));
                    g.FillRectangle(i==at?focus:gray,cx-w/2,P(465)-vh,w,vh);
                }
            }
        }
        g.SmoothingMode=SmoothingMode.AntiAlias;
        foreach(int size in new[]{5,20})using(var pen=new Pen(size==5?accent:secondary,d*1.2f)){
            if(size==20)pen.DashStyle=DashStyle.Dash;
            for(int i=Math.Max(start+1,size);i<stop;i++)g.DrawLine(pen,x(i-1),y(MA(i-1,size)),x(i),y(MA(i,size)));
        }
        g.SmoothingMode=SmoothingMode.None;
        if(over)using(var p=new Pen(secondary){DashStyle=DashStyle.Dot}){
            g.DrawLine(p,x(at),P(158),x(at),P(381));
            if(available)g.DrawLine(p,x(at),P(418),x(at),P(466));
            g.DrawLine(p,P(20),y(chosen.Close),P(565),y(chosen.Close));
        }
        Line(g,line,19,466,565,466);
        if(CanReview)Txt(g,period==0?"点击 K 线或量柱查看当天分时":"点击查看该"+(period==1?"周":"月")+"末交易日分时",158,468,250,26,small,accent,1);
        Txt(g,bars[start].Date,20,468,135,26,small,secondary);
        Txt(g,bars[stop-1].Date,411,468,154,26,small,secondary,2);
        Line(g,line,1,504,659,504);
        Txt(g,caption+"  ·  截至 "+bars.Last().Date,16,507,383,24,small,ink);
        string tip=chosen.Amount.HasValue?"滚轮缩放  ·  左右键平移  ·  悬停查看量价":"该周期缺少成交额，可切换行情来源";
        Txt(g,notice!=""?notice:tip,16,530,383,24,small,secondary);
        Button(g,"older","‹",407,517,40);Button(g,"newer","›",454,517,40);Button(g,"latest","回到最新",510,517,128);
    }
    void Shift(int dir){
        if(Reviewing){ReviewCandle(reviewIndex+dir);return;}
        if(page==0&&period==3)return;
        if(page==0)skip=Math.Max(0,Math.Min(Math.Max(0,bars.Count-limit),skip-dir*Math.Max(1,limit/4)));
        else{
            int next=Math.Max(0,Math.Min(Math.Max(0,Total-1)/Count*Count,offset+dir*Count));
            if(next==offset)return;
            if(page!=1&&U.Prices.Count==0&&busyMarket)return;
            if(U.QuoteAt!="")HoldRank();
            offset=next;hot="";
        }
        Invalidate();
    }
    void Zoom(int delta){
        limit=Math.Min(160,Math.Max(15,limit+delta));skip=Math.Min(skip,Math.Max(0,bars.Count-limit));Invalidate();
    }
    internal void Act(string key){
        if(chooser!=null)return;
        if(Reviewing){
            if(key=="reviewPrev"||key=="reviewNext"){Shift(key=="reviewPrev"?-1:1);return;}
            if(key=="reviewReload"){ReviewCandle(reviewIndex,true);return;}
            if(key=="reviewLive"){ExitReview(true);Act("time3");return;}
        }
        if(key=="spelling"){sheet.ToggleInitials();return;}
        if(key.StartsWith("tape")){TradeAction(key);return;}
        if(key=="depth"||key=="foldDepth"){SwitchDepth();return;}
        if(key=="depthRefresh"){
            TickDepth(liveClock.ElapsedMilliseconds,Session.Now,true);
            TickTrades(liveClock.ElapsedMilliseconds,Session.Now,true);return;
        }
        if(key=="favorite"&&page==0){ChooseTargets(current);return;}
        if(key.StartsWith("add")&&(page==2||page==3)){
            int index=Int32.Parse(key.Substring(3));if(index<rows.Count)ChooseTargets(rows[index]);return;
        }
        if(key=="close"){Close();return;}
        if(key=="p0"||key=="p1"||key=="p2"){SetPage(key[1]-'0');return;}
        if(key=="live"){SwitchMarket();return;}
        if(key=="latestRank"){RestartRank();EnterList();return;}
        if(key=="tier1"||key=="tier2"){level2=key=="tier2";SectorTab(1);return;}
        if(key=="update"){RestartRank();Market();return;}
        if(key=="prev"||key=="older"){Shift(-1);return;}
        if(key=="next"||key=="newer"){Shift(1);return;}
        if(key=="latest"){skip=0;Invalidate();return;}
        if(key=="back"){ReturnPage();return;}
        if(page==0&&(key=="amountBars"||key=="volumeBars")){
            if(Reviewing||period==3)sheet.feeds.amountBars=key=="amountBars";
            else sheet.feeds.candleAmountBars=key=="amountBars";
            sheet.SaveSources();
            cursor=new Point(-1,-1);Invalidate();return;
        }
        if(key=="bidSource"){SwitchBackfill();return;}
        if(key=="auction"&&period==3){
            sheet.feeds.showAuction=!sheet.feeds.showAuction;sheet.SaveSources();
            if(ShowAuction)TryBackfill();else if(backfill!=null)ResetBackfill();
            cursor=new Point(-1,-1);Invalidate();return;
        }
        if(key=="again"){OpenChart();return;}
        if(key.StartsWith("src")||key.StartsWith("pick")){
            int choice=key[key.Length-1]-'0';
            PickSource(choice);
            OpenChart();return;
        }
        if(key.StartsWith("time")){period=key[4]-'0';sheet.feeds.period=period;sheet.SaveSources();OpenChart();return;}
        if(key.StartsWith("type")||key.StartsWith("filter")||key.StartsWith("sort"))ReleaseRank();
        if(key.StartsWith("type")){SectorTab(key[4]-'0');return;}
        if(key.StartsWith("filter")){trend=key[6]-'0';offset=0;ListRows();return;}
        if(key.StartsWith("sort")){
            int col=key[4]-'0';asc=col==sortCol?!asc:col==0;
            sortCol=col;offset=0;ListRows();return;
        }
        if(key.StartsWith("row")){
            int i=Int32.Parse(key.Substring(3));if(i>=Total)return;
            if(page==1){SetPage(3,null,groups[i]);}
            else if(page==2||page==3){
                if(sheet.marketAllowed&&minuteSource==0)minuteSource=2;
                if(sheet.marketAllowed&&source==0)source=2;
                SetPage(0,rows[i]);
            }
        }
    }
    string Hit(Point p){foreach(var b in buttons)if(b.Value.Contains(p))return b.Key;return "";}
    string sameItem;
    string RowIdentity(string key){
        if(key=="favorite")return current==null?"":current.Id;
        if(!key.StartsWith("row")&&!key.StartsWith("add"))return "";
        int i=Int32.Parse(key.Substring(3));if(i>=Total)return "";
        return page==1?groups[i].Id:rows[i].Id;
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(chooser!=null||e.Button!=MouseButtons.Left)return;
        anchor=e.Location;down=Hit(anchor);pressedBar=down==""?CandleIndex(anchor):-1;sameItem=RowIdentity(down);
        if((down.StartsWith("row")||down.StartsWith("add"))&&(!paintedRows.ContainsKey(down)||paintedRows[down]!=sameItem))down="";
        dragging=down==""&&e.Y<P(46);Capture=true;Focus();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(chooser!=null)return;
        if(dragging&&Capture){Location=new Point(Cursor.Position.X-anchor.X,Cursor.Position.Y-anchor.Y);return;}
        cursor=e.Location;hot=Hit(cursor);
        Cursor=hot!=""?Cursors.Hand:(page==0&&(Reviewing||period==3?R(74,158,510,308).Contains(cursor):R(20,162,545,220).Contains(cursor)||R(20,418,545,48).Contains(cursor))?Cursors.Cross:Cursors.Default);Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e){hot="";cursor=new Point(-1,-1);Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){
        if(chooser!=null){ClosePicker();return;}
        if(CanReturn&&(e.Button==MouseButtons.XButton1||e.Button==MouseButtons.Right)){
            dragging=false;Capture=false;ReturnPage();return;
        }
        dragging=false;Capture=false;
        int index=pressedBar;pressedBar=-1;
        if(e.Button==MouseButtons.Left&&index>=0&&CandleIndex(e.Location)==index){ReviewCandle(index);return;}
        string k=Hit(e.Location);if(e.Button==MouseButtons.Left&&k!=""&&k==down&&sameItem==RowIdentity(k))Act(k);down="";
    }
    protected override void OnMouseWheel(MouseEventArgs e){if(chooser!=null)return;
        if(Reviewing){Shift(e.Delta>0?-1:1);return;}
        if(tapeOpen&&e.X>=P(TradeX)){ScrollTrades(e.Delta>0?-TradeCount:TradeCount);return;}
        if(e.X>=P(660))return;if(page==0)Zoom(e.Delta>0?-10:10);else Shift(e.Delta>0?-1:1);}
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(chooser!=null){
            if(key==Keys.Escape){ClosePicker();return true;}
            if(key==Keys.Enter&&!(ActiveControl is Button)){ConfirmAdd();return true;}
            return base.ProcessCmdKey(ref msg,key);
        }
        if(key==Keys.F3){sheet.ToggleInitials();return true;}
        if(key==Keys.Escape){ReturnPage();return true;}
        if(CanReturn&&(key==(Keys.Alt|Keys.Left)||key==Keys.BrowserBack||key==Keys.Back&&!filter.Focused)){
            ReturnPage();return true;
        }
        if(Reviewing&&key==Keys.F5){ReviewCandle(reviewIndex,true);return true;}
        if(key==Keys.Enter&&CanReview&&CandleIndex(cursor)>=0){ReviewCandle(CandleIndex(cursor));return true;}
        if(key==Keys.F5){if(page==0){OpenChart();if(expanded)TickDepth(liveClock.ElapsedMilliseconds,Session.Now,true);if(WantsTrades)TickTrades(liveClock.ElapsedMilliseconds,Session.Now,true);}else{RestartRank();Market();}return true;}
        if(key==(Keys.Control|Keys.F)&&page!=0){filter.Focus();filter.SelectAll();return true;}
        if(!filter.Focused&&key==Keys.Left){Shift(-1);return true;}
        if(!filter.Focused&&key==Keys.Right){Shift(1);return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void OnFormClosed(FormClosedEventArgs e){
        history.Clear();ReleaseRank();disposed=true;StopDepth();StopTrades();ResetBackfill();minuteTimer.Stop();minuteTimer.Dispose();StopFocus();CancelChart();CancelMarket();
        normal.Dispose();bold.Dispose();small.Dispose();num.Dispose();large.Dispose();
        base.OnFormClosed(e);
    }
}
}

