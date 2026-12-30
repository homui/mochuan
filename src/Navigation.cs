using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace InkBar {
internal partial class Universe {
    // Quote maps are replaced on refresh. Recount mutates All, so separate its statistics.
    internal Universe FrozenMarket(){
        var copy=(Universe)MemberwiseClone();
        copy.All=new Board{Rows=All.Rows,Name=All.Name,Kind=All.Kind,Id=All.Id};
        copy.Recount();
        return copy;
    }
}
internal sealed partial class Explorer {
    sealed class Visit {
        internal int Page,Kind,Trend,Sort,Offset,Period,Limit,Skip,ChartSource;
        internal bool Asc,Tier,Held;
        internal string Search,Selected,Caption,Notice,Message;
        internal Stock Current;
        internal Board Board;
        internal Universe Data;
        internal Universe.Snapshot Pending;
        internal List<Candle> Bars;
        internal MinuteDay Day;
    }
    readonly List<Visit> history=new List<Visit>();
    bool pageOpened,settingSearch;
    string selectedRow="";
    bool CanReturn {get{return Reviewing||history.Count!=0;}}
    void RememberPage(string selected){
        if(!pageOpened)return;
        var v=new Visit{Page=page,Current=current,Board=board,Kind=kind,Tier=level2,
            Trend=trend,Sort=sortCol,Asc=asc,Offset=offset,Search=filter.Text,
            Selected=selected??selectedRow,Held=rankHeld};
        if(page==0){
            v.Period=period;v.Limit=limit;v.Skip=skip;
            v.ChartSource=period==3?minuteSource:source;
            v.Bars=bars;v.Day=day;v.Caption=caption;v.Notice=notice;
        }else{
            v.Message=marketMessage;
            if(page==2){
                // Keep a pinned page independent of later visits to the shared market.
                if(rankHeld)v.Data=U.FrozenMarket();
            }else{
                v.Data=scope;v.Pending=pendingRank;
                pendingRank=null;
            }
        }
        if(history.Count==20)history.RemoveAt(0);
        history.Add(v);
    }
    void LeavePage(){
        ClosePicker();savedNotice="";StopDepth();StopTrades();
        CancelMarket();CancelChart();ResetBackfill();StopFocus();ReleaseRank();
        hot=down=selectedRow="";cursor=new Point(-1,-1);Cursor=Cursors.Default;
        buttons.Clear();paintedRows.Clear();
        marketDue=0;marketFailures=visibleFailures=minuteFailures=0;
    }
    void SetupSearch(string term){
        settingSearch=true;
        try{
            filter.Top=P(page==2?69:57);filter.Visible=page!=0;
            filter.Text=term??"";
            if(page!=0)SearchHint.Set(filter,page==1?"板块名称 / 代码":"股票名称 / 代码");
            Focus();
        }finally{settingSearch=false;}
    }
    internal void SetPage(int p,Stock s=null,Board target=null,bool fromSheet=false){
        if(p==0&&s==null&&current==null)return;
        if(pageOpened&&page==p&&target==null&&
          (p==0?(s==null||current==s):(!fromSheet||current==null)))return;
        if(pageOpened&&page==3&&p==1&&!fromSheet&&CanReturn){ReturnPage();return;}
        if(Reviewing)ExitReview(false);
        RememberPage(target!=null?target.Id:(page==2||page==3)&&s!=null?s.Id:null);
        LeavePage();pageOpened=true;
        if(fromSheet)current=null;
        if(s!=null){
            period=PreferredPeriod();current=s;
            if(!(s.Id.StartsWith("0.")||s.Id.StartsWith("1.")))period=0;
            limit=65;
        }
        page=p;scope=new Universe();board=target;
        offset=trend=skip=0;sortCol=3;asc=false;
        if(page==1)kind=current==null?1:0;
        SyncDetails();SetupSearch("");
        if(page==0)OpenChart();else{ListRows();EnterList();}
        Invalidate();
    }
    void ReturnPage(){
        if(Reviewing){ExitReview(true);return;}
        if(!CanReturn){Close();return;}
        var v=history[history.Count-1];history.RemoveAt(history.Count-1);
        LeavePage();
        page=v.Page;current=v.Current;board=v.Board;kind=v.Kind;level2=v.Tier;
        trend=v.Trend;sortCol=v.Sort;asc=v.Asc;offset=v.Offset;selectedRow=v.Selected;
        scope=new Universe();
        if(page==2&&v.Held){
            var newest=sheet.universe;
            sheet.universe=v.Data;
            if(String.CompareOrdinal(newest.QuoteAt,U.QuoteAt)>=0&&newest.Prices!=U.Prices)
                pendingRank=new Universe.Snapshot{data=newest};
        }else if(page==1||page==3){
            scope=v.Data;pendingRank=v.Pending;
        }
        rankHeld=v.Held;
        SyncDetails();SetupSearch(v.Search);
        if(page==0){
            period=v.Period;limit=v.Limit;
            if((period==3?minuteSource:source)!=v.ChartSource||
               (period==3?v.Day==null:v.Bars.Count==0))OpenChart();
            else{
                skip=v.Skip;bars=v.Bars;day=v.Day;caption=v.Caption;notice=v.Notice;chartMessage="";
                if(period==3){TryBackfill();OpenChart(true);}
            }
        }else{
            ListRows();
            if(U.QuoteAt=="")EnterList();
            else{
                marketMessage=v.Message;
                // Render the original page before resuming live refresh. A pinned page stays pinned.
                marketDue=liveClock.ElapsedMilliseconds+(rankHeld?0:MarketInterval);
                visibleDue=marketDue;
                if(rankHeld)EnterList();
            }
        }
        Invalidate();
    }
    void PaintNavigation(Graphics g){
        if(Reviewing){ReviewHeader(g);return;}
        if(page==0&&current!=null&&DepthSnapshot.Supported(current.Id)){
            int start=CanReturn?72:14;
            if(CanReturn)Button(g,"back","‹ 返回",12,10,54);
            Button(g,"p0","走势图",start,10,56,true);
            Button(g,"p1","板块",start+62,10,46);
            Button(g,"p2","全市场",start+114,10,58);
            string name=sheet.ShortName(current);
            Txt(g,name,start+175,8,322-start-175,32,name.Length>4?small:bold,ink,2);
            Txt(g,current.Code,324,8,56,32,num,ink,2);
            Button(g,"depth","腾讯五档",387,10,67,expanded);
            Button(g,"tape","成交明细",460,10,68,tapeOpen);
            bool inList=savedIds.Contains(current.Id);
            Button(g,"favorite",inList?"已自选":"＋ 自选",534,10,72,inList);
            Button(g,"close","×",616,10,30);
            return;
        }
        if(CanReturn)Button(g,"back","‹  返回",14,10,63);
        else if(current==null)Txt(g,"行情",16,9,64,29,bold,ink);
        int shift=CanReturn&&current!=null?68:0;
        if(current!=null)Button(g,"p0","走势图",14+shift,10,65,page==0);
        Button(g,"p1","板块",85+shift,10,68,page==1||page==3);
        Button(g,"p2","全市场",159+shift,10,78,page==2);
        bool canSave=page==0&&current!=null&&Personal.CanAdd(current.Id);
        if(current!=null&&page!=2)Txt(g,sheet.ShortName(current)+"   "+current.Code,250+shift,8,(canSave?273:349)-shift,32,bold,ink,2);
        if(canSave){
            bool saved=savedIds.Contains(current.Id);
            Button(g,"favorite",saved?"已自选":"＋ 自选",534,10,72,saved);
        }
        if(page==2||(page!=0&&current==null))PaintIndexes(g,shift);
        Button(g,"close","×",616,10,30);
    }
}
}
