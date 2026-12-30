using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
namespace InkBar {
internal sealed partial class Explorer {
    internal MinuteDay day;
    internal int minuteSource;
    string caption="",notice="";
    readonly System.Windows.Forms.Timer minuteTimer=new System.Windows.Forms.Timer();
    internal async void OpenChart(bool updating=false){
        CancelChart();
        if(!updating){ResetBackfill();StopFocus();minuteFailures=0;bars=new List<Candle>();day=null;skip=0;notice="";caption="";}
        int t=period,pr=t==3?minuteSource:source;
        if(t==3&&!(current.Id.StartsWith("0.")||current.Id.StartsWith("1."))){chartMessage="分时目前支持沪深北市场，请切换到日 K 查看其他品种。";Invalidate();return;}
        if(t!=3&&pr==0){chartMessage="选择在线 K 线来源";Invalidate();return;}
        if(t==3&&pr==0){chartMessage="选择分时来源，查看最近交易日";Invalidate();return;}
        var c=new CancellationTokenSource();chart=c;
        long started=liveClock.ElapsedMilliseconds;
        string id=current.Id;
        chartMessage=t==3?"正在读取分时…":"正在读取 K 线…";Invalidate();
        try{
            var result=await Task.Run(()=>Series.Load(id,pr,t,c.Token));
            if(!disposed&&chart==c){
                if(t==3){
                    if(day!=null&&(String.CompareOrdinal(result.Day.Date,day.Date)<0||
                       result.Day.Date==day.Date&&day.Ticks.Count!=0&&(result.Day.Ticks.Count==0||result.Day.Ticks.Last().Slot<day.Ticks.Last().Slot)))throw new System.IO.InvalidDataException();
                    if(day!=null&&result.Day.Date==day.Date&&day.Auction.Count!=0){
                        result.Day.Auction=result.Day.Auction.Concat(day.Auction).GroupBy(p=>p.Second)
                          .Select(g=>g.First()).OrderBy(p=>p.Second).ToList();
                    }
                    if(day!=null&&result.Day.Date==day.Date&&result.Day.Ticks.Count>0&&day.QuoteTime!=null&&
                       String.CompareOrdinal(day.QuoteTime,result.Day.QuoteTime)>0&&
                       QuoteSlot(day.QuoteTime)>=result.Day.Ticks.Last().Slot){
                        result.Day.QuoteTime=day.QuoteTime;
                        result.Day.LatestPrice=day.LatestPrice;result.Day.LatestAmount=day.LatestAmount;
                    }
                    minuteCount++;minuteFailures=0;minuteDue=Math.Max(started+MinuteInterval,liveClock.ElapsedMilliseconds+650);
                }
                bars=result.Bars;day=result.Day;caption=result.Caption;notice=result.Notice;chartMessage=notice;
                if(t==3){
                    if(pr==1)sheet.auctionBook.Cache(id,day);
                    TryBackfill();
                }
            }
        }catch(Exception err){
            if(!disposed&&chart==c){
                if(t==3){
                    minuteFailures=Math.Min(3,minuteFailures+1);
                    minuteDue=liveClock.ElapsedMilliseconds+(5000<<(minuteFailures-1));
                }
                chartMessage=Series.Names[pr]+Series.Problem(err);
                if(t==3)chartMessage+=pr==1?"，可切换到腾讯分时":"，可重试或切换分时来源";
                if(updating&&day!=null)notice="刷新失败，保留上次数据";
            }
        }finally{
            if(chart==c)chart=null;c.Dispose();if(!disposed)Invalidate();
        }
    }
    bool ChartHeader(Graphics g){
        Button(g,"time3","分时",16,57,56,period==3);
        for(int j=0;j<3;j++)Button(g,"time"+j,new[]{"日 K","周 K","月 K"}[j],78+62*j,57,56,j==period);
        bool minute=period==3;
        int pr=minute?minuteSource:source;
        if(!minute)Txt(g,"来源",296,57,53,28,small,secondary,2);
        Button(g,"src2","腾讯",359,57,55,pr==2);
        Button(g,"src1","东方财富",420,57,78,pr==1);
        if(!minute)Button(g,"src3","新浪",504,57,55,source==3);
        Button(g,"again","刷新",583,57,60);
        if(minute&&pr==2)Button(g,"bidSource","东财补竞价",266,57,86,sheet.feeds.eastAuction);
        if(minute)Button(g,"auction","显示竞价",504,57,72,ShowAuction);
        if(minute&&pr!=0&&current!=null&&(current.Id.StartsWith("0.")||current.Id.StartsWith("1."))){
            var now=Session.Now;
            if(Session.PreOpen(now)){DrawEarly(g,now);return true;}
            bool todayBids=ShowAuction&&(day==null||day.Ticks.Count==0||day.Date!=now.ToString("yyyy-MM-dd"))&&Bids(now.ToString("yyyy-MM-dd")).Count>0;
            if(day!=null&&day.Ticks.Count>0&&(!todayBids||day.Date==now.ToString("yyyy-MM-dd"))){PaintMinute(g,day);return true;}
            if(todayBids){
                DrawEarly(g,now);return true;
            }
            if(day!=null&&day.Ticks.Count==0)chartMessage="等待盘中分时数据";
        }
        if(!minute&&bars.Count!=0)return false;
        Txt(g,chartMessage,14,191,632,58,bold,ink,1);
        if(chart==null){
            if(minute&&!(current.Id.StartsWith("0.")||current.Id.StartsWith("1.")))return true;
            if(minute){
                Button(g,"pick2","用腾讯看分时",172,257,152,true,36);
                Button(g,"pick1","用东财看分时",336,257,152,false,36);
                Txt(g,"支持沪深北 A 股。盘中约 1 秒查价、2.5 秒查分时，实际更新以行情源为准。",16,345,628,26,small,secondary,1);
            }else{
                Button(g,"pick3","新浪日线数据",113,257,141,true,36);
                Button(g,"pick2","用腾讯查看",260,257,141,false,36);
                Button(g,"pick1","用东财查看",407,257,141,false,36);
            }
            Txt(g,"选择后会记住来源，以后打开该类图表时向它查询当前代码。",13,311,634,26,small,secondary,1);
        }
        return true;
    }
    string Percent(double p,double basis){
        if(basis<=0)return "—";return ((p/basis-1)*100).ToString("+0.00;-0.00;0.00")+"%";
    }
    // The intraday feed labels the unfinished minute by its end. Quote timestamps use actual seconds.
    internal static int QuoteSlot(string stamp){
        TimeSpan t;
        if(!TimeSpan.TryParseExact(stamp,@"hh\:mm\:ss",System.Globalization.CultureInfo.InvariantCulture,out t))return -1;
        int m=(int)Math.Ceiling(t.TotalMinutes);
        if(m>=570&&m<=690)return m-570;
        if(m>=780&&m<=900)return m-780+121;
        return -1;
    }
    void PaintMinute(Graphics g,MinuteDay day){
        int interval=Reviewing?review.Interval:1;
        bool aggregate=interval>1;
        var now=Session.Now;
        var bids=!Reviewing&&ShowAuction?Bids(day.Date):null;
        bool bidArea=bids!=null&&bids.Count>0;
        int left=bidArea?193:75;
        Func<int,int> bx=k=>P(75+k*94.0/600);
        bool onBid=bidArea&&R(73,158,100,308).Contains(cursor);
        double target=(cursor.X/d-75)*600/94;
        var chosen=onBid?bids.OrderBy(b=>Math.Abs(b.Second-target)).First():new BidPoint();
        if(bidArea)using(var fill=new SolidBrush(soft)){
            g.FillRectangle(fill,R(75,161,95,224));g.FillRectangle(fill,R(75,415,95,50));
        }
        var list=day.Ticks;var latest=list.Last();
        double prev=day.Previous,mid=prev>0?prev:list[0].Price;
        double hi=day.High,lo=day.Low;
        bool hasHighLow=hi>=list.Max(t=>t.Price)&&lo>0&&lo<=list.Min(t=>t.Price);
        if(!hasHighLow){hi=list.Max(t=>t.Price);lo=list.Min(t=>t.Price);}
        double span=Math.Max(Math.Max(hi-mid,mid-lo),Math.Max(.01,mid*.003))*1.07;
        bool hasAmounts=list.Any(t=>t.Amount.HasValue);
        bool byAmount=sheet.feeds.amountBars&&(!Reviewing||hasAmounts);
        double maxVol=Math.Max(1,list.Max(t=>byAmount?(double)(t.Amount??0):t.Volume));
        if(bidArea)span=Math.Max(span,bids.Max(b=>Math.Abs(b.Price-mid))*1.07);
        Func<int,int> X=k=>P(left+k*(582.0-left)/241);
        Func<double,int> Y=p=>P(273-(p-mid)*112/span);
        bool over=R(left-1,158,585-left,308).Contains(cursor);
        double slot=(cursor.X/d-left)/(582.0-left)*241;
        var point=over?list.OrderBy(t=>Math.Abs(slot-t.Slot)).First():latest;
        decimal? cumulative=point.TotalAmount;
        if(!Reviewing&&!over&&!onBid){
            if(day.LatestAmount.HasValue&&day.QuoteTime!=null&&QuoteSlot(day.QuoteTime)>=latest.Slot&&(!cumulative.HasValue||day.LatestAmount>=cumulative))
                cumulative=day.LatestAmount;
            var fresh=FocusQuote();
            if(fresh!=null&&fresh.Amount.HasValue&&fresh.Time!=null&&fresh.Time.Length==19&&fresh.Time.StartsWith(day.Date+" ")&&
               (!cumulative.HasValue||fresh.Amount>=cumulative)&&QuoteSlot(fresh.Time.Substring(11))>=latest.Slot&&String.CompareOrdinal(fresh.Time.Substring(11),day.QuoteTime)>=0)
                cumulative=fresh.Amount;
        }
        double displayPrice=point.Price;
        string time=point.Time; bool live=false;
        if(onBid){time=chosen.Stamp;displayPrice=chosen.Price;}
        if(!Reviewing&&!over&&!onBid&&day.Date==now.ToString("yyyy-MM-dd")&&Session.Trading(now,false)){
            if(day.LatestPrice>0&&day.QuoteTime!=null&&QuoteSlot(day.QuoteTime)>=latest.Slot){
                time=day.QuoteTime;displayPrice=day.LatestPrice;live=true;
            }
            var watch=FocusQuote();
            if(watch!=null&&watch.Price.HasValue&&watch.Time!=null&&watch.Time.Length==19&&
               watch.Time.StartsWith(day.Date+" ")&&QuoteSlot(watch.Time.Substring(11))>=latest.Slot&&
               (!live||String.CompareOrdinal(watch.Time.Substring(11),time)>0)){
                displayPrice=(double)watch.Price.Value;time=watch.Time.Substring(11);live=true;
            }
        }
        int dot=point.Slot;double dotPrice=point.Price;
        if(live){
            span=Math.Max(span,Math.Abs(displayPrice-mid)*1.07);
            int k=QuoteSlot(time);
            if(k==latest.Slot||k==latest.Slot+1){dot=k;dotPrice=displayPrice;}
        }
        Txt(g,day.Date+"  "+time,16,94,181,32,live||onBid?normal:bold,ink);
        Txt(g,(onBid?(chosen.Reference?"参考   ":"竞价   "):live?"最新   ":"价格   ")+Price(displayPrice),197,94,163,32,bold,ink);
        Txt(g,Percent(displayPrice,prev),348,94,96,32,bold,ink,2);
        Txt(g,"昨收   "+(prev>0?Price(prev):"—"),455,94,187,32,normal,secondary,2);
        if(live&&(displayPrice>hi||displayPrice<lo))hasHighLow=false;
        if(onBid)Txt(g,"竞价最高  "+Price(bids.Max(b=>b.Price))+"      竞价最低  "+Price(bids.Min(b=>b.Price)),16,125,450,27,small,secondary);
        else Txt(g,(hasHighLow?"最高  "+Price(hi)+"      最低  "+Price(lo):"分时区间   "+Price(list.Min(t=>t.Price))+" – "+Price(list.Max(t=>t.Price)))+(point.Average>0?"      均价  "+Price(point.Average):""),16,125,450,27,small,secondary);
        string stage=day.Date==now.ToString("yyyy-MM-dd")?"当日分时":"历史分时";
        Txt(g,Reviewing?"分时回看  ·  "+interval+" 分钟":ShowAuction&&bidStatus!=""?bidStatus:onBid?"开盘竞价":ShowAuction&&!bidArea?stage+"  ·  暂无竞价记录":stage,455,125,186,27,small,secondary,2);
        for(int j=-2;j<=2;j++){
            double v=mid+j*span/2;int yy=Y(v);
            using(var pen=new Pen(j==0?secondary:line)){
                if(j==0)pen.DashStyle=DashStyle.Dash;
                g.DrawLine(pen,P(75),yy,X(241),yy);
            }
            Txt(g,v.ToString(mid<10?"0.000":"0.00"),3,261-56*j,65,24,small,j==0?ink:secondary,2);
            Txt(g,Percent(v,prev),586,261-56*j,70,24,small,j==0?ink:secondary,1);
        }
        for(int j=0;j<5;j++){
            int k=new[]{0,60,120,181,241}[j],x=X(k);
            using(var pen=new Pen(line)){g.DrawLine(pen,x,P(161),x,P(385));g.DrawLine(pen,x,P(415),x,P(465));}
            Txt(g,new[]{"09:30","10:30","11:30 / 13:00","14:00","15:00"}[j],(int)(x/d)-51,468,102,25,small,secondary,1);
        }
        if(bidArea){
            Line(g,line,122,161,122,385);
            Txt(g,"09:15",51,468,48,25,small,secondary,1);
            Txt(g,"竞价",99,468,46,25,small,secondary,1);
            Txt(g,bids.Count+" 个点",75,426,95,24,small,secondary,1);
            DrawBids(g,bids,bx,Y,onBid?(BidPoint?)chosen:null);
        }
        Button(g,"volumeBars","成交量",14,389,55,!byAmount,22);
        if(Reviewing&&!hasAmounts)Txt(g,"成交额 —",74,389,59,22,small,secondary,1);
        else Button(g,"amountBars","成交额",74,389,55,byAmount,22);
        if(onBid)Txt(g,"开盘竞价    09:15 – 09:25    ·    参考报价",145,388,492,25,small,secondary);
        else{
            Txt(g,aggregate&&point.Slot==0?"开盘价":(aggregate?interval+" 分钟量  ":"分钟量  ")+point.Volume.ToString("#,##0.##")+" 手",143,388,154,25,small,secondary);
            Txt(g,(aggregate?interval+" 分钟额  ":"分钟额  ")+Quote.Money(point.Amount),302,388,151,25,small,byAmount?ink:secondary);
            Txt(g,(Reviewing?"截至 "+point.Time+"  ":over?"截至该分钟  ":"当日成交额  ")+Quote.Money(cumulative),455,388,189,25,small,ink,2);
        }
        if(byAmount&&!hasAmounts){
            if(minuteSource==2){
                Txt(g,"腾讯未提供分钟额",left,422,582-left-149,32,small,secondary,2);
                Button(g,"pick1","切到东方财富",582-136,425,111,false,26);
            }else Txt(g,"来源暂无分钟成交额",left,422,582-left,32,small,secondary,1);
        }
        using(var b=new SolidBrush(secondary)){
            foreach(var t in list){
                int vh=P(49*(byAmount?(double)(t.Amount??0):t.Volume)/maxVol);
                int w=Math.Max(1,P(interval*1.35));
                if(vh>0)g.FillRectangle(b,X(t.Slot)-(aggregate?w/2:0),P(465)-vh,w,vh);
            }
        }
        Line(g,line,75,465,583,465);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(accent,Math.Max(1.3f,d*1.45f)))
        using(var average=new Pen(secondary,Math.Max(1,d))){average.DashStyle=DashStyle.Dash;
            for(int i=1;i<list.Count;i++){
                var a=list[i-1];var b=list[i];
                if(b.Slot-a.Slot>interval+1)continue;
                g.DrawLine(pen,X(a.Slot),Y(a.Price),X(b.Slot),Y(live&&b.Slot==dot?dotPrice:b.Price));
                if(a.Average>0&&b.Average>0)g.DrawLine(average,X(a.Slot),Y(a.Average),X(b.Slot),Y(b.Average));
            }
        }
        if(live&&dot==latest.Slot+1)using(var pen=new Pen(accent,Math.Max(1.3f,d*1.45f))){
            pen.DashStyle=DashStyle.Dot;g.DrawLine(pen,X(latest.Slot),Y(latest.Price),X(dot),Y(dotPrice));
        }
        if(over)using(var p=new Pen(secondary){DashStyle=DashStyle.Dot}){
            g.DrawLine(p,X(point.Slot),P(161),X(point.Slot),P(385));
            g.DrawLine(p,X(point.Slot),P(415),X(point.Slot),P(465));
            g.DrawLine(p,X(0),Y(point.Price),X(241),Y(point.Price));
        }
        if(!onBid)using(var brush=new SolidBrush(accent))g.FillEllipse(brush,X(dot)-P(3),Y(dotPrice)-P(3),P(6),P(6));
        g.SmoothingMode=SmoothingMode.None;
        Line(g,line,1,504,659,504);
        if(Reviewing){ReviewFooter(g);return;}
        Txt(g,caption+"  ·  分钟线 "+day.Date+" "+latest.Time+(point.Average>0?"  ·  虚线均价":""),17,515,327,31,small,secondary);
        Txt(g,notice!=""?notice:quoteFailures>0?"报价重试中  ·  请核对时间":Session.Trading(Session.Now,true)?"价格 1 秒  ·  分时 2.5 秒":"非交易时段   ·   悬停查看明细",343,515,299,31,small,secondary,2);
    }
}
}

