using System;
using System.Drawing;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace InkBar {
internal sealed class DepthSnapshot {
    // Tencent's mainland quote contains 5 bid pairs followed by 5 ask pairs, best first.
    internal readonly decimal?[] prices=new decimal?[10],lots=new decimal?[10];
    internal readonly string id;
    internal readonly DateTime stamp;
    DepthSnapshot(string symbol,DateTime time){id=symbol;stamp=time;}
    internal static bool Supported(string id){
        return id!=null&&System.Text.RegularExpressions.Regex.IsMatch(id,@"\A(?:1\.6[0-9]{5}|0\.(?:00|30|92|4[0-9]|8[0-9])[0-9]{4})\z");
    }
    static decimal? Positive(string s){
        decimal value;
        return Decimal.TryParse(s,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value)&&value>0&&value<100000000000m?(decimal?)value:null;
    }
    internal static DepthSnapshot Read(string id,string[] fields){
        DateTime time;
        if(!Supported(id)||fields.Length<=30||id.Substring(2)!=fields[2]||
           !DateTime.TryParseExact(fields[30],"yyyyMMddHHmmss",CultureInfo.InvariantCulture,DateTimeStyles.None,out time))return null;
        var snapshot=new DepthSnapshot(id,time);
        for(int i=0;i<10;i++){
            var p=Positive(fields[9+2*i]);
            if(!p.HasValue)continue;
            snapshot.prices[i]=p;snapshot.lots[i]=Positive(fields[10+2*i]);
        }
        return snapshot;
    }
    internal decimal? Gap{get{return prices[5]-prices[0];}}
    internal string Total(int start){
        var side=lots.Skip(start).Take(5);
        if(!side.Any(x=>x.HasValue)||Enumerable.Range(start,5).Any(i=>prices[i].HasValue&&!lots[i].HasValue))return "—";
        return Volume(side.Sum());
    }
    internal static string Volume(decimal? n){return n.HasValue?n.Value.ToString("#,##0.##",CultureInfo.InvariantCulture):"—";}
}
internal sealed partial class Explorer {
    bool expanded;
    int depthShift,depthFailures;
    long depthDue,lastDepth=-1,nextDepthPaint;
    Quote depthQuote;
    CancellationTokenSource depthRequest;
    internal string DepthId{get{return expanded&&page==0&&current!=null?current.Id:null;}}
    void SetChartScale(float value){
        if(d==value&&normal!=null)return;
        d=value;
        var old=new[]{normal,bold,small,num,large};
        normal=Art.FontAt(P(13));bold=Art.FontAt(P(14),true);small=Art.FontAt(P(12));
        num=new Font("Segoe UI",P(14),FontStyle.Regular,GraphicsUnit.Pixel);large=Art.FontAt(P(18),true);
        filter.Font=normal;
        filter.SetBounds(P(494),P(page==2?69:57),P(142),P(20));
        foreach(var f in old)if(f!=null)f.Dispose();
    }
    void ResizeDetails(bool show,bool showTape){
        if(expanded==show&&tapeOpen==showTape)return;
        Rectangle work=Screen.FromControl(this).WorkingArea;
        int w=660+(show?228:0)+(showTape?TradeWidth:0);
        int baseX=Left+depthShift;
        bool onLeft=baseX+P(660)<=sheet.Left;
        SetChartScale(Math.Min(sheet.dpi,Math.Min((work.Width-16)/((float)w),(work.Height-16)/560f)));
        int x=baseX;
        if((show||showTape)&&onLeft)x=Math.Min(x,sheet.Left-P(w)-P(8));
        x=Math.Max(work.Left,Math.Min(work.Right-P(w),x));
        depthShift=show||showTape?baseX-x:0;expanded=show;tapeOpen=showTape;
        Bounds=new Rectangle(x,Math.Max(work.Top,Math.Min(work.Bottom-P(560),Top)),P(w),P(560));
        buttons.Clear();cursor=new Point(-1,-1);hot=down="";Invalidate();
    }
    void StopDepth(){
        if(depthRequest!=null){var c=depthRequest;depthRequest=null;c.Cancel();}
        depthQuote=null;lastDepth=-1;depthDue=nextDepthPaint=0;depthFailures=0;
    }
    void SyncDetails(){
        bool eligible=page==0&&current!=null&&DepthSnapshot.Supported(current.Id);
        bool show=eligible&&sheet.feeds.showDepth;
        ResizeDetails(show,eligible&&sheet.feeds.showTrades);
        if(WantsTrades)TickTrades(liveClock.ElapsedMilliseconds,Session.Now,true);
        if(show)TickDepth(liveClock.ElapsedMilliseconds,Session.Now,true);
    }
    void SwitchDepth(){
        if(page!=0||current==null||!DepthSnapshot.Supported(current.Id))return;
        if(disposed)return;
        sheet.feeds.showDepth=!expanded;sheet.SaveSources();
        if(period==3&&minuteSource==2)StopFocus();
        StopDepth();ResizeDetails(sheet.feeds.showDepth,tapeOpen);
        if(!WantsTrades)StopTrades();
        else if(!tapeOpen)TickTrades(liveClock.ElapsedMilliseconds,Session.Now,true);
        if(expanded)TickDepth(liveClock.ElapsedMilliseconds,Session.Now,true);
    }
    internal bool AcceptDepth(Quote q,long ms){
        if(q==null||q.Depth==null||q.Depth.id!=DepthId)return false;
        if(depthQuote!=null&&q.Depth.stamp<depthQuote.Depth.stamp)return false;
        depthQuote=q;lastDepth=ms;depthFailures=0;nextDepthPaint=ms+1000;
        Invalidate();return true;
    }
    void TickDepth(long ms,DateTime now,bool force=false){
        string id=DepthId;if(id==null||disposed)return;
        if(ms>=nextDepthPaint){nextDepthPaint=ms+1000;Invalidate();}
        bool trading=Session.Trading(now,true);
        if(!force&&(!trading||ms<depthDue))return;
        if(depthRequest!=null)return;
        // A one-second watchlist refresh already contains the same snapshot.
        if(!force&&sheet.Covers(id,2)&&lastDepth>=0&&ms-lastDepth<2200)return;
        depthDue=ms+1000;FetchDepth(id,ms);
    }
    async void FetchDepth(string id,long start){
        var c=new CancellationTokenSource();depthRequest=c;
        try{
            var data=await Task.Run(()=>Feed.Fetch(new[]{id},2,c.Token,48,id));
            if(disposed||depthRequest!=c||DepthId!=id)return;
            Quote q;
            if(!data.Items.TryGetValue(id,out q)||!AcceptDepth(q,liveClock.ElapsedMilliseconds)){
                if(lastDepth<start)throw new System.IO.InvalidDataException();
                return;
            }
            if(period==3&&minuteSource==2)sheet.auctionBook.Add(2,id,q,Session.Now);
            depthDue=Math.Max(start+1000,lastDepth+450);
        }catch{
            if(!disposed&&depthRequest==c&&lastDepth<start){
                depthFailures=Math.Min(4,depthFailures+1);
                depthDue=liveClock.ElapsedMilliseconds+(1000<<depthFailures);
            }
        }finally{
            if(c==depthRequest){depthRequest=null;if(!disposed)Invalidate();}
            c.Dispose();
        }
    }
    internal void SharedDepth(Quote q){
        if(DepthId!=null)AcceptDepth(q,liveClock.ElapsedMilliseconds);
    }
    string DepthStatus(DateTime now){
        if(depthFailures!=0)return depthQuote==null?"获取失败，请刷新":"更新失败 · 保留上次快照";
        if(depthQuote==null)return "正在读取盘口…";
        var data=depthQuote.Depth;
        if(!Session.Trading(now,true))return "休市时段 · 最近快照";
        if((now-data.stamp).TotalSeconds>12||liveClock.ElapsedMilliseconds-lastDepth>12000)return "快照较旧 · 请核对时间";
        if(!data.prices.Any(x=>x.HasValue))return "暂无有效挂单";
        return "腾讯行情 · 约 1 秒查询";
    }
    void DrawDepth(Graphics g){
        var data=depthQuote==null?null:depthQuote.Depth;
        Line(g,line,660,0,660,559);
        Txt(g,"五档盘口",675,8,107,30,bold,ink);
        Button(g,"foldDepth","收起",818,10,56);
        Line(g,line,661,46,886,46);
        Txt(g,"最新",675,47,40,33,small,secondary);
        Txt(g,depthQuote==null?"—":depthQuote.Value,713,47,85,33,large,accent,2);
        Txt(g,depthQuote==null?"—":depthQuote.Pct,798,47,75,33,num,ink,2);
        Fill(g,soft,661,80,226,22);
        Txt(g,"档位",675,80,42,22,small,secondary);
        Txt(g,"价格",716,80,64,22,small,secondary,2);
        Txt(g,"挂单（手）",782,80,94,22,small,secondary,2);
        decimal peak=data==null?0:data.lots.Max()??0;
        for(int j=0;j<10;j++){
            int i=j<5?9-j:j-5,y=102+j*22+(j<5?0:24);
            decimal? p=data==null?null:data.prices[i],v=data==null?null:data.lots[i];
            bool first=i==5||i==0;
            if(v.HasValue&&peak>0){
                int width=Math.Max(2,(int)Math.Round(82*v.Value/peak));
                Fill(g,first?hover:soft,876-width,y+2,width,18);
            }
            Txt(g,(j<5?"卖":"买")+"一二三四五"[i%5],675,y,41,22,first?bold:normal,first?accent:secondary);
            Txt(g,p.HasValue?p.Value.ToString("0.00##",CultureInfo.InvariantCulture):"—",711,y,69,22,num,ink,2);
            string volume=DepthSnapshot.Volume(v);
            Txt(g,volume,783,y,90,22,volume.Length>9?small:num,ink,2);
        }
        Line(g,line,674,212,874,212);Line(g,line,674,235,874,235);
        Txt(g,"买卖价差",675,213,103,22,small,secondary);
        Txt(g,data!=null&&data.Gap>=0?data.Gap.Value.ToString("0.00##",CultureInfo.InvariantCulture):"—",778,213,95,22,num,accent,2);
        Fill(g,soft,661,346,226,28);
        Txt(g,"委买",674,346,32,28,small,secondary);
        Txt(g,data==null?"—":data.Total(0),706,346,64,28,small,ink,2);
        Txt(g,"委卖",784,346,32,28,small,secondary);
        Txt(g,data==null?"—":data.Total(5),816,346,62,28,small,ink,2);
        DrawTradePreview(g);
        Line(g,line,661,504,886,504);
        Txt(g,data==null?"腾讯行情":data.stamp.ToString("yyyy-MM-dd HH:mm:ss"),674,509,150,21,small,ink);
        Txt(g,DepthStatus(Session.Now),674,531,161,21,small,secondary);
        Button(g,"depthRefresh","刷新",824,517,51);
    }
}
}
