using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace InkBar {
internal struct BidPoint {
    internal int Second;
    internal double Price;
    internal bool Minute,Reference;
    internal string Stamp { get {return new TimeSpan(9,15,0).Add(TimeSpan.FromSeconds(Second)).ToString(Minute?@"hh\:mm":@"hh\:mm\:ss");} }
}
internal sealed class AuctionBook {
    // Only the current session is kept, in memory. All calls are on the UI thread.
    readonly Dictionary<string,List<BidPoint>> series=new Dictionary<string,List<BidPoint>>();
    string date="";
    readonly Dictionary<string,List<BidPoint>> history=new Dictionary<string,List<BidPoint>>();
    internal void Clear(){date="";series.Clear();history.Clear();}
    internal void Cache(string id,MinuteDay day){
        if(day==null||day.Auction.Count!=11||day.Auction[0].Second!=0||day.Auction[10].Second!=600)return;
        if(history.Count>=256)history.Clear();
        history[id+"|"+day.Date]=new List<BidPoint>(day.Auction);
    }
    internal List<BidPoint> Saved(string key){
        List<BidPoint> v;return history.TryGetValue(key,out v)?v:null;
    }
    internal List<BidPoint> Read(int source,string id,string stamp){
        List<BidPoint> list;
        return stamp==date&&series.TryGetValue(source+"|"+id,out list)?list:null;
    }
    internal void Add(int source,string id,Quote q,DateTime now){
        if(q==null||q.AuctionPrice<=0||q.Time==null||q.Time.Length!=19||!Session.PreOpen(now))return;
        if(!id.StartsWith("0.")&&!id.StartsWith("1."))return;
        DateTime time;
        if(!DateTime.TryParseExact(q.Time,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out time)||
           time.Date!=now.Date||time.Hour!=9||time.Minute<15||time.TimeOfDay>new TimeSpan(9,25,0))return;
        string day=q.Time.Substring(0,10);
        if(date!=day){series.Clear();date=day;}
        var key=source+"|"+id;List<BidPoint> list;
        if(!series.TryGetValue(key,out list))series[key]=list=new List<BidPoint>();
        int sec=(time.Minute-15)*60+time.Second;
        int i=list.Count-1;
        if(i>=0&&list[i].Second>sec)return;
        var p=new BidPoint{Second=sec,Price=q.AuctionPrice,Reference=q.IsReference};
        if(i>=0&&list[i].Second==sec){
            if(list[i].Reference||!p.Reference)list[i]=p;
        }else list.Add(p);
    }
    internal void Collect(int source,Result result,DateTime now){
        if(!Session.PreOpen(now))return;
        foreach(var pair in result.Items)Add(source,pair.Key,pair.Value,now);
    }
}
internal sealed partial class Sheet {
    internal readonly AuctionBook auctionBook=new AuctionBook();
}
internal sealed partial class Explorer {
    System.Threading.CancellationTokenSource backfill;
    string tried="",bidStatus="";
    List<BidPoint> extra;
    void ResetBackfill(){
        var old=backfill;backfill=null;if(old!=null)old.Cancel();
        tried="";extra=null;bidStatus="";
    }
    void SwitchBackfill(){
        if(period!=3||minuteSource!=2||current==null)return;
        if(!sheet.feeds.eastAuction){
            sheet.feeds.showAuction=true;
        }
        sheet.feeds.eastAuction=!sheet.feeds.eastAuction;
        sheet.SaveSources();ResetBackfill();TryBackfill();Invalidate();
    }
    bool Supplemental(string date){
        return minuteSource==2&&sheet.feeds.eastAuction&&extra!=null&&current!=null&&tried==current.Id+"|"+date;
    }
    async void TryBackfill(){
        if(disposed||page!=0||period!=3||current==null||minuteSource!=2||day==null||day.Ticks.Count==0||
           !sheet.feeds.eastAuction||!ShowAuction||Session.PreOpen(Session.Now)||!Visible)return;
        string date=day.Date,id=current.Id,key=id+"|"+date;
        if(tried==key)return;
        ResetBackfill();
        var own=Bids(date);
        if(own.Count>=11&&own.First().Second<=15&&own.Last().Second>=585)return;
        tried=key;
        extra=sheet.auctionBook.Saved(key);
        if(extra!=null){bidStatus="东财补竞价";Invalidate();return;}
        var c=new System.Threading.CancellationTokenSource();backfill=c;
        bidStatus="竞价补查中";Invalidate();
        try{
            MinuteDay data=null;
            try{data=await System.Threading.Tasks.Task.Run(()=>MinuteDay.Fetch(id,1,c.Token));}
            catch(System.Net.WebException ex){
                if(ex.Status!=System.Net.WebExceptionStatus.ConnectionClosed&&ex.Status!=System.Net.WebExceptionStatus.ReceiveFailure&&
                   ex.Status!=System.Net.WebExceptionStatus.KeepAliveFailure)throw;
            }
            if(data==null){
                await System.Threading.Tasks.Task.Delay(2200,c.Token);
                c.Token.ThrowIfCancellationRequested();
                data=await System.Threading.Tasks.Task.Run(()=>MinuteDay.Fetch(id,1,c.Token));
            }
            if(disposed||backfill!=c||current==null||current.Id!=id||day==null||day.Date!=date||minuteSource!=2)return;
            if(data.Date==date&&data.Auction.Count>0){
                sheet.auctionBook.Cache(id,data);extra=data.Auction;bidStatus="东财补竞价";
            }else bidStatus="东财暂无同日竞价";
        }catch(Exception){if(backfill==c)bidStatus="补查失败 · 可刷新";}
        finally{
            if(backfill==c){backfill=null;if(!disposed)Invalidate();}
            c.Dispose();
        }
    }

    bool ShowAuction{get{return sheet.feeds.showAuction;}}
    internal List<BidPoint> Bids(string date){
        var list=sheet.auctionBook.Read(minuteSource,current.Id,date);
        var fromDay=day!=null&&day.Date==date?day.Auction:null;
        if(Supplemental(date)){
            fromDay=fromDay==null||fromDay.Count==0?extra:fromDay.Concat(extra).GroupBy(b=>b.Second).Select(g=>g.First()).OrderBy(b=>b.Second).ToList();
        }
        if(list==null||list.Count==0)return fromDay??new List<BidPoint>();
        if(fromDay==null||fromDay.Count==0)return list;
        // Prefer second-level quotes to a minute summary for the same minute.
        var seconds=new HashSet<int>(list.Select(p=>p.Second/60));
        return list.Concat(fromDay.Where(p=>!seconds.Contains(p.Second/60))).OrderBy(p=>p.Second).ToList();
    }
    static bool JoinBids(BidPoint a,BidPoint b){
        return b.Second>a.Second&&b.Second-a.Second<=(a.Minute||b.Minute?60:15);
    }
    void DrawBids(Graphics g,List<BidPoint> bids,Func<int,int> x,Func<double,int> y,BidPoint? mark){
        var mode=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(accent,Math.Max(1.3f,d*1.45f)))
        using(var brush=new SolidBrush(accent)){
            for(int i=0;i<bids.Count;i++){
                var b=bids[i];int px=x(b.Second),py=y(b.Price);
                if(i>0&&JoinBids(bids[i-1],b)){
                    var a=bids[i-1];g.DrawLine(pen,x(a.Second),y(a.Price),px,py);
                }
                if(i==0||i==bids.Count-1||b.Minute||!JoinBids(bids[i-1],b))
                    g.FillEllipse(brush,px-P(1.6),py-P(1.6),P(3.2),P(3.2));
            }
            if(mark.HasValue){
                var p=mark.Value;int px=x(p.Second),py=y(p.Price);
                using(var cross=new Pen(secondary){DashStyle=DashStyle.Dot}){
                    g.DrawLine(cross,px,P(161),px,P(385));
                    g.DrawLine(cross,x(0),py,x(600),py);
                }
                g.FillEllipse(brush,px-P(3),py-P(3),P(6),P(6));
            }
        }
        g.SmoothingMode=mode;
    }
    void DrawEarly(Graphics g,DateTime now){
        string date=now.ToString("yyyy-MM-dd");var bids=Bids(date);
        var q=FocusQuote();
        if(q!=null&&(q.Time==null||!q.Time.StartsWith(date+" ")))q=null;
        double prev=day!=null&&day.Date==date?day.Previous:0;
        if(prev<=0&&q!=null)prev=q.PreviousPrice;
        if(bids.Count==0||!ShowAuction){
            Txt(g,date,16,94,193,32,normal,ink);
            Txt(g,Session.Stage(now),454,94,188,32,bold,ink,2);
            Art.Round(g,soft,R(16,157,627,175),P(8));
            Txt(g,!ShowAuction?"竞价分时已隐藏":now.Minute<25?"等待竞价报价":"暂无竞价记录",28,180,602,35,bold,ink,1);
            double price=q==null?0:q.AuctionPrice;
            if(price<=0&&q!=null&&q.Time.Substring(11,5).CompareTo("09:25")>=0)price=q.OpenPrice;
            Txt(g,price>0?"参考价   "+Price(price)+"     "+Percent(price,prev):"09:30 起显示盘中分时",28,224,602,35,normal,ink,1);
            Txt(g,"昨收   "+(prev>0?Price(prev):"—"),28,269,602,28,normal,secondary,1);
            Txt(g,!ShowAuction?"点击「显示竞价」查看已收到的记录":"只显示当日有效报价，上一交易日数据已隐藏",18,382,624,30,small,secondary,1);
        }else{
            var latest=bids.Last();bool over=R(73,158,514,231).Contains(cursor);
            double sec=(cursor.X/d-75)*600.0/507;
            var selected=over?bids.OrderBy(b=>Math.Abs(b.Second-sec)).First():latest;
            double mid=prev>0?prev:bids[0].Price;
            double span=Math.Max(Math.Max(0.01,mid*.003),bids.Max(b=>Math.Abs(b.Price-mid)))*1.08;
            Func<int,int> x=s=>P(75+s*507.0/600);
            Func<double,int> y=p=>P(273-(p-mid)*112/span);
            Txt(g,date+"  "+selected.Stamp,16,94,180,32,normal,ink);
            Txt(g,(selected.Reference?"参考   ":"竞价   ")+Price(selected.Price),197,94,163,32,bold,ink);
            Txt(g,Percent(selected.Price,prev),348,94,96,32,bold,ink,2);
            Txt(g,"昨收   "+(prev>0?Price(prev):"—"),455,94,187,32,normal,secondary,2);
            Txt(g,"最高  "+Price(bids.Max(b=>b.Price))+"      最低  "+Price(bids.Min(b=>b.Price)),16,125,420,27,small,secondary);
            Txt(g,"开盘竞价   ·   "+bids.Count+" 个采样点",430,125,211,27,small,secondary,2);
            for(int i=-2;i<=2;i++){
                double v=mid+span*i/2;int yy=273-i*56;
                Line(g,line,75,yy,582,yy);
                Txt(g,v.ToString(mid<10?"0.000":"0.00"),3,yy-12,65,24,small,secondary,2);
                Txt(g,Percent(v,prev),587,yy-12,69,24,small,secondary,1);
            }
            for(int i=0;i<=4;i++){
                int xx=(int)(x(i*150)/d);
                Line(g,line,xx,161,xx,385);
                Txt(g,new[]{"09:15","09:17:30","09:20","09:22:30","09:25"}[i],xx-42,392,84,24,small,secondary,1);
            }
            DrawBids(g,bids,x,y,over?(BidPoint?)selected:null);
            string note=Session.PreOpen(now)?"竞价参考走势   ·   09:30 自动接入盘中分时":"竞价参考走势   ·   等待盘中分时";
            if(now.Hour==9&&now.Minute>=25&&now.Minute<30&&q!=null&&q.OpenPrice>0&&String.CompareOrdinal(q.Time.Substring(11),"09:25:00")>=0)
                note="开盘价   "+Price(q.OpenPrice)+"      "+Percent(q.OpenPrice,prev)+"     ·     09:30 接入分时";
            Txt(g,note,16,444,627,32,normal,secondary,1);
        }
        Line(g,line,1,504,659,504);
        Txt(g,Series.Names[minuteSource]+"   ·   "+(quoteFailures>0?"最新报价重试中":"09:15–09:25  开盘竞价"),17,515,402,31,small,secondary);
        Txt(g,"参考报价可能延迟",425,515,217,31,small,secondary,2);
    }
}
}

