using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace InkBar {
internal sealed class TradePrint {
    internal string Time;
    internal decimal Price,Lots;
    internal int Count,Side;
    internal string Direction{get{return Side==2?"主动买入":Side==1?"主动卖出":Side==3?"竞价":Side==0?"中性":"未明";}}
    internal static TradePrint Parse(string text){
        if(String.IsNullOrEmpty(text))throw new InvalidDataException();
        var fields=text.Split(',');
        DateTime stamp;
        var ci=CultureInfo.InvariantCulture;
        if(fields.Length<5||!DateTime.TryParseExact(fields[0],"HH:mm:ss",ci,DateTimeStyles.None,out stamp))
            throw new InvalidDataException();
        int t=stamp.Hour*10000+stamp.Minute*100+stamp.Second;
        // The stream includes indicative prices/volumes before the auction actually matches.
        if(t<92500||fields[4]=="4"||(t>145700&&t<150000))return null;
        decimal price,lots;int count;
        if(!Decimal.TryParse(fields[1],NumberStyles.AllowDecimalPoint,ci,out price)||
           !Decimal.TryParse(fields[2],NumberStyles.AllowDecimalPoint,ci,out lots))throw new InvalidDataException();
        if(price<=0||lots<=0)return null;
        if(!Int32.TryParse(fields[3],NumberStyles.None,ci,out count)||count<=0)count=0;
        int side=t<93000||t==150000?3:fields[4]=="2"?2:fields[4]=="1"?1:fields[4]=="0"?0:-1;
        return new TradePrint{Time=fields[0],Price=price,Lots=lots,Count=count,Side=side};
    }
}
internal sealed class TradeTape {
    internal string Symbol,Day;
    internal List<TradePrint> Rows=new List<TradePrint>(); // chronological and immutable after publication
    internal string Last{get{return Rows.Count==0?"":Rows[Rows.Count-1].Time;}}
    static string Field(object obj,string name){return Convert.ToString(Series.Get(obj,name),CultureInfo.InvariantCulture);}
    internal static TradeTape Parse(string id,string date,object root){
        var data=Series.Get(root,"data");var details=Series.Get(data,"details") as object[];
        if(Field(root,"rc")!="0"||Field(data,"market")+"."+Field(data,"code")!=id||details==null)throw new InvalidDataException();
        var tape=new TradeTape{Day=date,Symbol=id};
        foreach(var entry in details){
            var row=TradePrint.Parse(entry as string);
            if(row==null)continue;
            if(String.CompareOrdinal(row.Time,tape.Last)<0)throw new InvalidDataException();
            tape.Rows.Add(row);
        }
        return tape;
    }
    // Discard the first (possibly partial) second of an overlapping tail. Never
    // deduplicate by price or timestamp: equal prints can be distinct records.
    internal static TradeTape Merge(TradeTape prior,TradeTape tail){
        if(prior==null||prior.Symbol!=tail.Symbol||prior.Day!=tail.Day||prior.Rows.Count==0)return null;
        if(String.CompareOrdinal(tail.Last,prior.Last)<0)throw new InvalidDataException();
        if(tail.Rows.Count<2||String.CompareOrdinal(tail.Rows[0].Time,prior.Last)>=0)return null;
        var boundary=tail.Rows[0].Time;
        if(!prior.Rows.Any(x=>x.Time==boundary))return null;
        var merged=new TradeTape{Symbol=tail.Symbol,Day=tail.Day};
        merged.Rows.AddRange(prior.Rows.TakeWhile(x=>String.CompareOrdinal(x.Time,boundary)<=0));
        merged.Rows.AddRange(tail.Rows.Where(x=>String.CompareOrdinal(x.Time,boundary)>0));
        return merged;
    }
    static string QuoteDate(string id,CancellationToken token){
        try{
            var data=Series.Get(Series.Json("https://push2.eastmoney.com/api/qt/stock/get?secid="+id+"&fields=f57,f86",token),"data");
            long seconds;
            if(Field(data,"f57")==id.Substring(2)&&Int64.TryParse(Field(data,"f86"),out seconds)&&seconds>0&&seconds<32503680000L)
                return new DateTime(1970,1,1,8,0,0).AddSeconds(seconds).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        }catch{token.ThrowIfCancellationRequested();}
        return "";
    }
    internal static TradeTape Load(string id,TradeTape previous,string today,CancellationToken token,bool fullHistory=true){
        if(!DepthSnapshot.Supported(id))throw new NotSupportedException();
        string url="https://push2.eastmoney.com/api/qt/stock/details/get?secid="+id+
            "&fields1=f1,f2,f3,f4,f5&fields2=f51,f52,f53,f54,f55&iscca=1&pos=";
        string date=previous!=null&&previous.Symbol==id&&previous.Day==today?today:QuoteDate(id,token);
        // The embedded view only needs the latest trades. A short tail never qualifies
        // as a full history for incremental merging when the user expands the panel.
        if(!fullHistory)return Parse(id,date,Series.Json(url+"-12",token));
        if(previous!=null&&previous.Symbol==id&&previous.Day==date&&date!=""&&previous.Rows.Count>120){
            var tail=Parse(id,date,Series.Json(url+"-120",token));
            var merged=Merge(previous,tail);if(merged!=null)return merged;
        }
        return Parse(id,date,Series.Json(url+"0",token));
    }
}
internal sealed partial class Explorer {
    const int TradeWidth=322,TradeCount=14;
    bool tapeOpen;
    int tradeOffset,tradeFilter,tradeFailures;
    long tradeDue;
    string tradeError="";
    CancellationTokenSource tradeRequest;
    TradeTape trades;
    List<TradePrint> tradeRows=new List<TradePrint>();
    int TradeX{get{return expanded?888:660;}}
    bool WantsTrades{get{return !disposed&&page==0&&current!=null&&(expanded||tapeOpen);}}
    void CancelTradeRequest(){
        if(tradeRequest!=null){var old=tradeRequest;tradeRequest=null;old.Cancel();}
    }
    void StopTrades(){
        CancelTradeRequest();
        trades=null;tradeRows.Clear();tradeOffset=tradeFailures=tradeFilter=0;tradeDue=0;tradeError="";
    }
    void SwitchTrades(){
        if(page!=0||current==null||!DepthSnapshot.Supported(current.Id))return;
        if(disposed)return;
        sheet.feeds.showTrades=!tapeOpen;sheet.SaveSources();
        ResizeDetails(expanded,!tapeOpen);
        if(!WantsTrades){StopTrades();return;}
        CancelTradeRequest();
        FilterTrades(0);
        if(tapeOpen||trades==null)TickTrades(liveClock.ElapsedMilliseconds,Session.Now,true);
    }
    void FilterTrades(int mode){
        tradeFilter=mode;tradeOffset=0;
        tradeRows=trades==null?new List<TradePrint>():trades.Rows.AsEnumerable().Reverse().Where(r=>
            mode==0||mode==3&&r.Count==1||(mode==1||mode==2)&&r.Side==mode).ToList();
        Invalidate();
    }
    void ScrollTrades(int amount){
        if(!tapeOpen||tradeRows.Count==0)return;
        int n=Math.Max(0,Math.Min((tradeRows.Count-1)/TradeCount*TradeCount,tradeOffset+amount));
        if(n==0)FilterTrades(tradeFilter);
        else{tradeOffset=n;Invalidate();}
    }
    bool UpdateTrades(TradeTape next){
        if(!WantsTrades||next.Symbol!=current.Id)return false;
        bool reset=trades==null||next.Day!=trades.Day;
        if(trades!=null){
            if(trades.Day!=""&&String.CompareOrdinal(next.Day,trades.Day)<0)return false;
            if(!reset&&String.CompareOrdinal(next.Last,trades.Last)<0)return false;
        }
        trades=next;tradeError="";tradeFailures=0;
        if(reset||tradeOffset==0)FilterTrades(tradeFilter);
        return true;
    }
    void TickTrades(long ms,DateTime now,bool force=false){
        if(!WantsTrades||tradeRequest!=null)return;
        if(!force&&(!Session.Trading(now,true)||ms<tradeDue))return;
        var date=now.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        if(trades!=null&&trades.Day!=""&&String.CompareOrdinal(trades.Day,date)<0&&Session.Trading(now,true)){
            trades=null;tradeRows.Clear();tradeOffset=0;Invalidate();
        }
        tradeDue=ms+3000;FetchTrades(current.Id,date,ms);
    }
    async void FetchTrades(string id,string today,long start){
        var c=new CancellationTokenSource();tradeRequest=c;var prior=trades;bool fullHistory=tapeOpen;
        try{
            var data=await Task.Run(()=>TradeTape.Load(id,prior,today,c.Token,fullHistory));
            if(disposed||tradeRequest!=c)return;
            if(!UpdateTrades(data))throw new InvalidDataException();
            tradeDue=Math.Max(start+3000,liveClock.ElapsedMilliseconds+600);
        }catch(Exception err){
            if(!disposed&&tradeRequest==c){
                tradeFailures=Math.Min(4,tradeFailures+1);
                tradeError=Series.Problem(err);tradeDue=liveClock.ElapsedMilliseconds+(2000<<tradeFailures);
            }
        }finally{
            if(tradeRequest==c){tradeRequest=null;if(!disposed)Invalidate();}
            c.Dispose();
        }
    }
    void DrawTradePreview(Graphics g){
        // Always show the unfiltered tail, even when the full panel is browsing history.
        Line(g,line,661,374,886,374);
        Txt(g,"分时成交",674,375,67,29,bold,ink);
        string label=tradeError!=""?"更新失败":trades!=null&&trades.Day!=""&&trades.Day!=Session.Now.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)?
            "东财 "+trades.Day.Substring(5):"东财 · 合并";
        Txt(g,label,742,375,76,29,small,secondary);
        Button(g,"tapePreview",tapeOpen?"收起":"展开 ›",820,378,54,tapeOpen,23);
        Fill(g,soft,661,405,226,19);
        Txt(g,"时间",672,405,62,19,small,secondary);
        Txt(g,"价格",734,405,55,19,small,secondary,2);
        Txt(g,"手数",789,405,51,19,small,secondary,2);
        Txt(g,"方向",845,405,36,19,small,secondary,1);
        int count=trades==null?0:trades.Rows.Count;
        if(count==0){
            Txt(g,tradeError!=""?"获取失败，请点下方刷新":trades==null?"正在读取分时成交…":"暂无成交记录",668,442,212,32,normal,secondary,1);
            return;
        }
        int start=Math.Max(0,count-4);
        for(int i=start;i<count;i++){
            var r=trades.Rows[i];int y=424+(i-start)*20;
            bool latest=i==count-1;
            if(latest)Fill(g,hover,661,y,226,20);
            string price=r.Price.ToString("0.00##",CultureInfo.InvariantCulture);
            string lots=DepthSnapshot.Volume(r.Lots);
            string side=r.Side==2?"主买":r.Side==1?"主卖":r.Direction;
            Txt(g,r.Time,672,y,62,20,num,latest?accent:secondary);
            Txt(g,price,734,y,55,20,price.Length>6?small:num,ink,2);
            Txt(g,lots,789,y,51,20,lots.Length>6?small:num,ink,2);
            Txt(g,side,845,y,36,20,small,accent,1);
        }
    }
    void DrawTrades(Graphics g){
        int x=TradeX;
        Line(g,line,x,0,x,559);
        Txt(g,"成交明细",x+14,8,77,30,bold,ink);
        Txt(g,"东财 · 合并成交",x+95,8,145,30,small,secondary);
        Button(g,"tapeFold","收起",x+252,10,56);
        Line(g,line,x+1,46,x+TradeWidth-1,46);
        Button(g,"tapeAll","全部",x+14,55,61,tradeFilter==0);
        Button(g,"tapeBuy","主动买入",x+81,55,77,tradeFilter==2);
        Button(g,"tapeSell","主动卖出",x+164,55,77,tradeFilter==1);
        Button(g,"tapeOne","单笔",x+247,55,61,tradeFilter==3);
        Fill(g,soft,x+1,91,TradeWidth-2,28);
        Txt(g,"时间",x+14,91,65,28,small,secondary);
        Txt(g,"价格",x+78,91,65,28,small,secondary,2);
        Txt(g,"手数",x+143,91,59,28,small,secondary,2);
        Txt(g,"笔数",x+203,91,40,28,small,secondary,2);
        Txt(g,"方向",x+248,91,64,28,small,secondary,1);
        for(int k=0;k<TradeCount&&tradeOffset+k<tradeRows.Count;k++){
            var r=tradeRows[tradeOffset+k];int y=120+24*k;
            if(k%2==1)Fill(g,soft,x+1,y,TradeWidth-2,24);
            Txt(g,r.Time,x+14,y,66,24,num,secondary);
            Txt(g,r.Price.ToString("0.00##",CultureInfo.InvariantCulture),x+78,y,65,24,num,ink,2);
            string size=DepthSnapshot.Volume(r.Lots);
            Txt(g,size,x+143,y,59,24,size.Length>7?small:num,ink,2);
            Txt(g,r.Count>0?r.Count.ToString():"—",x+203,y,40,24,small,secondary,2);
            Txt(g,r.Direction,x+248,y,64,24,small,r.Side==1||r.Side==2?accent:secondary,1);
        }
        if(tradeRows.Count==0){
            string msg=trades==null?(tradeError!=""?tradeError:"正在读取成交明细…"):trades.Rows.Count==0?"暂无成交记录":
                tradeFilter==3?"暂无明确标为 1 笔的记录":"暂无匹配记录";
            Txt(g,msg,x+12,252,298,32,normal,secondary,1);
        }
        Line(g,line,x+14,460,x+308,460);
        Button(g,"tapeNewer","‹",x+14,468,34);
        Txt(g,(tradeRows.Count==0?0:tradeOffset/TradeCount+1)+" / "+((tradeRows.Count+TradeCount-1)/TradeCount),x+48,468,94,28,small,ink,1);
        Button(g,"tapeOlder","›",x+142,468,34);
        Button(g,"tapeLive",tradeOffset>0?"回到最新":"最新在上",x+185,468,123,tradeOffset>0);
        Line(g,line,x+1,504,x+TradeWidth-1,504);
        string when=trades==null?"东方财富":(trades.Day==""?"日期未提供":trades.Day)+"  "+(tradeOffset>0?"翻页已固定":trades.Last);
        Txt(g,when,x+14,509,232,21,small,ink);
        string status=tradeError!=""?(trades==null?"暂不可用，请刷新":"更新失败 · 保留上次记录"):
            tradeOffset>0?"滚轮翻页 · 点「回到最新」恢复":
            tradeFilter==3?"仅显示笔数为 1 的记录":"按来源标记方向 · 笔数缺失显示 —";
        Txt(g,status,x+14,531,236,21,small,secondary);
        Button(g,"tapeRefresh","刷新",x+254,517,54);
    }
    void TradeAction(string key){
        switch(key){
            case "tape":case "tapePreview":case "tapeFold":SwitchTrades();break;
            case "tapeBuy":FilterTrades(2);break;
            case "tapeSell":FilterTrades(1);break;
            case "tapeAll":FilterTrades(0);break;
            case "tapeOne":FilterTrades(3);break;
            case "tapeOlder":ScrollTrades(TradeCount);break;
            case "tapeNewer":ScrollTrades(-TradeCount);break;
            case "tapeLive":FilterTrades(tradeFilter);break;
            case "tapeRefresh":FilterTrades(tradeFilter);TickTrades(liveClock.ElapsedMilliseconds,Session.Now,true);break;
        }
    }
}
}
