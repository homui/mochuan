using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Globalization;

namespace InkBar {
internal static class Session {
    internal static DateTime Now { get{return DateTime.UtcNow.AddHours(8);} }
    internal static bool Trading(DateTime t,bool auction){
        if(t.DayOfWeek==DayOfWeek.Saturday||t.DayOfWeek==DayOfWeek.Sunday)return false;
        int m=t.Hour*60+t.Minute;
        return m>=(auction?555:570)&&m<=691||m>=780&&m<=902;
    }
    internal static bool PreOpen(DateTime t){return Trading(t,true)&&t.Hour==9&&t.Minute<30;}
    internal static string Stage(DateTime t){return t.Minute<25?"开盘竞价":"开盘前";}
    internal static int Delay(int size,int fallback,bool fast,DateTime now){
        if(!fast||!Trading(now,true))return fallback;
        return Math.Min(fallback,size<=96?1:size<=300?2:4);
    }
}
internal sealed partial class Sheet {
    internal bool marketPaused;
    internal int WaitSeconds{get{return Session.Delay(Active==null?0:Active.Rows.Count,pref.seconds,pref.fast,Session.Now);}}
}
internal sealed partial class Explorer {
    readonly Stopwatch liveClock=Stopwatch.StartNew();
    long marketDue,minuteDue,roundStart;
    int marketFailures,minuteFailures;
    bool wasMarketOpen,wasMinuteOpen;
    internal const int MarketInterval=4000,MinuteInterval=2500;
    internal void StartTimer(){
        wasMarketOpen=Session.Trading(Session.Now,true);wasMinuteOpen=Session.Trading(Session.Now,false);

        minuteTimer.Interval=100;
        minuteTimer.Tick+=delegate{TickLive(Session.Now);};
        minuteTimer.Start();
    }
    internal void TickLive(DateTime now){
        if(disposed||!Visible||WindowState==FormWindowState.Minimized)return;
        long ms=liveClock.ElapsedMilliseconds;
        if(savedNotice!=""&&ms>=noticeUntil){savedNotice="";Invalidate();}
        bool active=Session.Trading(now,true),minute=Session.Trading(now,false);
        if(active!=wasMarketOpen){wasMarketOpen=active;if(active&&marketFailures==0)marketDue=0;Invalidate();}
        if(minute!=wasMinuteOpen){wasMinuteOpen=minute;if(minute){minuteFailures=0;minuteDue=0;quoteDue=0;}Invalidate();}
        if(Reviewing)return;
        if(page==0){
            if(expanded)TickDepth(ms,now);
            if(WantsTrades)TickTrades(ms,now);
            if(active)RefreshFocused(ms);
            if(active&&period==3&&chart==null&&minuteSource!=0&&current!=null&&
              (current.Id.StartsWith("0.")||current.Id.StartsWith("1."))&&ms>=minuteDue)OpenChart(true);
        }else if(active&&sheet.marketAllowed&&!sheet.marketPaused&&U!=null){
            if(!busyMarket&&ms>=marketDue){Market(true);return;}
            if(page==1)return;
            if((!busyMarket&&marketDue-ms<450)||(busyMarket&&ms-roundStart<400))return;
            RefreshVisible(ms);
        }
    }
    internal void CancelMarket(){
        StopFlow();
        StopVisible();
        if(mkt!=null){var c=mkt;mkt=null;c.Cancel();}
        busyMarket=false;marketMessage="";
    }
    void EnterList(){
        if(page==2&&sheet.marketAllowed&&!sheet.marketPaused&&U!=null&&U.QuoteAt!=""&&U.Flow==null)StartFlow(false);
        if(sheet.marketAllowed&&!sheet.marketPaused&&!busyMarket&&U!=null&&liveClock.ElapsedMilliseconds>=marketDue&&
          (U.Prices.Count==0||Session.Trading(Session.Now,true)&&(DateTime.Now-U.Checked).TotalMilliseconds>=MarketInterval))
            Market(true);
    }
    long boardRetryAt;
    void SwitchMarket(){
        if(!sheet.marketAllowed){Market();return;}
        sheet.marketPaused=!sheet.marketPaused;sheet.SaveSources();
        if(sheet.marketPaused){CancelMarket();Invalidate();}else{RestartRank();Market();}
    }
    internal async void Market(bool automatic=false){
        if(U==null||busyMarket||disposed||page==0)return;
        if(!sheet.marketAllowed){
            if(automatic)return;
            if(disposed||page==0)return;
            sheet.marketAllowed=true;sheet.marketPaused=false;sheet.SaveSources();
        }
        var c=new CancellationTokenSource();mkt=c;busyMarket=true;marketMessage="";Invalidate();
        long start=liveClock.ElapsedMilliseconds;roundStart=start;
        var view=U;
        int targetPage=page;
        if(targetPage==2)StartFlow(!automatic);
        try{
            Universe.Snapshot result;
            if(targetPage==1){
                string id=current==null?"":current.Id;int category=kind;bool tier=level2;
                bool east=!automatic||start>=boardRetryAt;
                var sectors=await Task.Run(()=>OnlineMarket.Boards(category,tier,id,east,c.Token));
                if(disposed||mkt!=c||view!=U)return;
                if(sectors.EastFailed)boardRetryAt=liveClock.ElapsedMilliseconds+60000;
                if(current==null){
                    var ix=await Task.Run(()=>Feed.Fetch(Universe.IndexCodes,2,c.Token));
                    sectors.Indexes=ix.Items.Where(p=>Valid(p.Value)).ToDictionary(p=>p.Key,p=>p.Value);
                }
                result=new Universe.Snapshot{data=sectors};
            }else{
                var data=view;
                if(data.All.Rows.Count==0||data.CatalogAt.Date!=Session.Now.Date||Session.Now-data.CatalogAt>TimeSpan.FromMinutes(30)){
                    var chosen=targetPage==3?board:null;
                    IProgress<string> loading=new Progress<string>(msg=>{
                        if(!disposed&&mkt==c){marketMessage=msg;Invalidate();}
                    });
                    marketMessage="正在获取腾讯在线名单…";
                    data=await Task.Run(()=>OnlineMarket.Stocks(chosen,c.Token,(got,total)=>loading.Report("在线名单  "+got+" / "+total)));
                    if(disposed||mkt!=c||view!=U)return;
                }
                var priority=VisibleCodes();
                var ids=priority.Concat(Universe.IndexCodes).Concat(data.All.Rows.Select(s=>s.Id)).Distinct().ToArray();
                IProgress<Tuple<int,Result>> progress=new Progress<Tuple<int,Result>>(part=>{
                    if(disposed||mkt!=c||U!=view)return;
                    if(part.Item2!=null&&priority.SequenceEqual(VisibleCodes()))RememberPreview(part.Item2,liveClock.ElapsedMilliseconds);
                    if(view.Prices.Count==0){
                        marketMessage="正在汇总  "+Math.Min(part.Item1,data.All.Rows.Count)+" / "+data.All.Rows.Count;
                        Invalidate();
                    }
                });
                IProgress<Result> collect=null;
                if(Session.PreOpen(Session.Now))collect=new Progress<Result>(batch=>{
                    if(!disposed&&mkt==c&&U==view)sheet.auctionBook.Collect(2,batch,Session.Now);
                });
                result=await Task.Run(()=>data.Scan(ids,(n,r)=>{if(r!=null||n%1200==0)progress.Report(Tuple.Create(n,r));},c.Token,collect));
            }
            if(disposed||mkt!=c||U!=view||c.IsCancellationRequested)return;
            if(targetPage==2)UpdateFlow(result.data,true);
            PublishRank(result);scanCount++;lastFullDuration=liveClock.ElapsedMilliseconds-start;
            marketFailures=0;marketMessage="";
            marketDue=Math.Max(start+MarketInterval,liveClock.ElapsedMilliseconds+900);
        }catch(Exception){
            if(disposed||mkt!=c||c.IsCancellationRequested)return;
            marketFailures=Math.Min(3,marketFailures+1);
            marketDue=liveClock.ElapsedMilliseconds+(6000<<(marketFailures-1));
            marketMessage=view.QuoteAt!=""?"在线更新失败 · 保留上次数据":"在线名单或报价未取齐，请点刷新";
        }finally{
            if(mkt==c){busyMarket=false;mkt=null;if(!disposed)Invalidate();}
            c.Dispose();
        }
    }
    void PaintIndexes(Graphics g,int shift){
        if(U==null)return;
        for(int i=0;i<3;i++){
            Quote q=ScreenIndex(Universe.IndexCodes[i]);if(q==null)continue;
            int width=shift==0?120:100,x=247+shift+width*i;
            Txt(g,new[]{"上证","深证","创业板"}[i]+"  "+q.Pct,x,2,width-4,22,small,ink,1);
            Txt(g,q.Price.Value.ToString("0.00",CultureInfo.InvariantCulture),x,21,width-4,22,num,secondary,1);
        }
    }
    void PaintLiveFooter(Graphics g){
        bool active=Session.Trading(Session.Now,true),has=U.QuoteAt!="";
        bool auto=sheet.marketAllowed&&!sheet.marketPaused;
        if(rankHeld){
            Button(g,"latestRank",auto?"回到实时":"回到首页",14,523,85,true);
            Button(g,"live",auto?"暂停":"继续",105,523,50);
            Txt(g,"翻页已固定  ·  "+U.QuoteAt,166,514,290,21,small,ink);
            string status=sheet.marketPaused?"已暂停":marketMessage!=""?marketMessage:pendingRank!=null?"最新行情  "+pendingRank.data.QuoteAt.Substring(11):"名单与报价同步固定";
            Txt(g,status+"   ·   点击左侧返回首页",166,534,290,21,small,secondary);
            return;
        }
        if(!sheet.marketAllowed){
            Button(g,"live","开启盘中行情",14,523,114,true);
            Txt(g,"腾讯行情  ·  优先更新当前页，约 4 秒更新全市场",139,521,311,32,small,secondary);
        }else{
            Button(g,"live",auto?"暂停":"继续",14,523,57,auto);
            Button(g,"update",busyMarket?"刷新中":"刷新",76,523,64);
            string state=sheet.marketPaused?"已暂停":Session.PreOpen(Session.Now)?Session.Stage(Session.Now)+" 4 秒":active?"盘中 4 秒":"非交易时段";
            if(!has){
                Txt(g,marketMessage!=""?marketMessage:sheet.marketPaused?"已暂停 · 点击继续获取行情":"正在加载全市场…",149,521,308,32,small,secondary);
            }else{
                Txt(g,(page==1?U.Origin+"板块查询  ":"腾讯报价中位数  ")+U.QuoteAt,150,514,307,21,small,ink);
                string query=marketMessage!=""?marketMessage:visibleFailures>0&&page!=1?"当前页重试中":(page==1?"在线板块 ":page==3?"成分股 ":"全市场 ")+U.Checked.ToString("HH:mm:ss")+(busyMarket?"  ·  更新中":"");
                Txt(g,state+"   ·   "+query,150,534,307,21,small,secondary);
            }
        }
    }
}
}

