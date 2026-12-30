using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Globalization;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace InkBar {
internal sealed class HistoryData {
    internal MinuteDay Day;
    internal int Interval;
    internal string Source;
    static readonly CultureInfo CI=CultureInfo.InvariantCulture;
    static string Field(object data,string field){return Convert.ToString(Series.Get(data,field),CI);}
    static double Number(object data,string field){
        double n;
        return Double.TryParse(Field(data,field),NumberStyles.Float,CI,out n)&&n>0&&!Double.IsInfinity(n)?n:0;
    }
    static object EastData(string id,string url,CancellationToken token){
        var data=Series.Get(Series.Json(url,token),"data");
        if(data!=null&&Field(data,"market")+"."+Field(data,"code")!=id)throw new InvalidDataException();
        return data;
    }
    internal static HistoryData Recent(string id,string date,int provider,CancellationToken token){
        MinuteDay day;
        if(provider==2){
            var key=Feed.Map(id,2);
            var root=Series.Json("https://web.ifzq.gtimg.cn/appstock/app/day/query?code="+key,token);
            var symbol=Series.Get(Series.Get(root,"data"),key);
            var days=Series.Get(symbol,"data") as object[];
            var detail=days==null?null:days.FirstOrDefault(x=>Field(x,"date")==date.Replace("-",""));
            if(detail==null)return null;
            day=MinuteDay.ParseTencentDay(detail);
            day.Previous=Number(detail,"prec");
            // Both fields here are cumulative. An unavailable turnover stays unknown.
            double lots=0;
            foreach(var tick in day.Ticks){
                lots+=tick.Volume;
                if(lots>0&&tick.TotalAmount>0){
                    double avg=(double)tick.TotalAmount.Value/(lots*100);
                    if(avg>0)tick.Average=avg;
                }
            }
        }else{
            var data=EastData(id,"https://push2his.eastmoney.com/api/qt/stock/trends2/get?secid="+id+
                "&fields1=f1,f2,f3,f4,f5,f6,f7,f8,f9,f10,f11,f12,f13&fields2=f51,f52,f53,f54,f55,f56,f57,f58&ndays=5&iscr=1&iscca=0",token);
            var all=Series.Get(data,"trends") as object[];
            if(all==null)return null;
            var rows=all.Where(x=>(""+x).StartsWith(date+" ",StringComparison.Ordinal)).ToArray();
            if(rows.Length==0)return null;
            day=MinuteDay.ParseRows(new MinuteDay(),rows,1);
            // The multi-day header's preClose belongs to the most recent session only.
            var previous=all.LastOrDefault(x=>String.CompareOrdinal(""+x,date)<0);
            double close;
            if(previous!=null){
                var fields=(""+previous).Split(',');
                if(fields.Length>2&&Double.TryParse(fields[2],NumberStyles.Float,CI,out close)&&close>0)day.Previous=close;
            }
            if((""+all.Last()).StartsWith(date+" ",StringComparison.Ordinal)&&Number(data,"preClose")>0)
                day.Previous=Number(data,"preClose");
        }
        if(day.Date!=date||day.Ticks.Count==0)return null;
        if(day.Previous<=0){
            string key=date.Replace("-","");
            try{
                var daily=EastData(id,"https://push2his.eastmoney.com/api/qt/stock/kline/get?secid="+id+
                    "&fields1=f1,f2,f3,f4,f5,f6,f7,f8&fields2=f51,f52,f53,f54,f55,f56&klt=101&fqt=0&beg="+key+"&end="+key,token);
                var bars=Series.Get(daily,"klines") as object[];
                if(bars!=null&&bars.Length==1&&(""+bars[0]).StartsWith(date+",",StringComparison.Ordinal))
                    day.Previous=Number(daily,"preKPrice");
            }catch{token.ThrowIfCancellationRequested();}
        }
        return new HistoryData{Day=day,Source=Series.Names[provider],Interval=1};
    }
    internal static HistoryData EastFive(string id,string date,CancellationToken token){
        string key=date.Replace("-","");
        var data=EastData(id,"https://push2his.eastmoney.com/api/qt/stock/kline/get?secid="+id+
            "&fields1=f1,f2,f3,f4,f5,f6,f7,f8&fields2=f51,f52,f53,f54,f55,f56,f57&klt=5&fqt=0&beg="+key+"&end="+key,token);
        var raw=Series.Get(data,"klines") as object[];
        if(raw==null||raw.Length==0)return null;
        return Aggregate(date,5,Number(data,"preKPrice"),raw.Select(o=>Candle.WithMetrics((""+o).Split(','),1,true)),"东方财富");
    }
    internal static HistoryData Sina(string id,string date,int step,CancellationToken token){
        var key=Feed.Map(id,2);
        var raw=Series.Json("https://money.finance.sina.com.cn/quotes_service/api/json_v2.php/CN_MarketData.getKLineData?symbol="+key+
            "&scale="+step+"&ma=no&datalen=5000",token) as object[];
        if(raw==null)return null;
        double previous=0;
        var list=new List<Candle>();
        foreach(var row in raw){
            string stamp=Field(row,"day");
            if(String.CompareOrdinal(stamp,date)<0){previous=Number(row,"close");continue;}
            if(!stamp.StartsWith(date+" ",StringComparison.Ordinal))continue;
            var b=Candle.Parse(new[]{stamp,Field(row,"open"),Field(row,"close"),Field(row,"high"),Field(row,"low"),Field(row,"volume")});
            if(b==null)throw new InvalidDataException();
            b.Vol/=100;list.Add(b);
        }
        return Aggregate(date,step,previous,list,"新浪");
    }
    // Preserve the actual sampling interval. Never synthesize one-minute trades.
    internal static HistoryData Aggregate(string date,int step,double previous,IEnumerable<Candle> rows,string source){
        var day=new MinuteDay{Date=date,Previous=previous};
        decimal? total=0;
        int last=0;
        foreach(var b in rows){
            DateTime end;
            if(b==null||b.Close<=0||b.Open<=0||b.Low<=0||b.VolumeMissing||
                !DateTime.TryParseExact(b.Date,new[]{"yyyy-MM-dd HH:mm","yyyy-MM-dd HH:mm:ss"},CI,DateTimeStyles.None,out end)||
                end.ToString("yyyy-MM-dd",CI)!=date)throw new InvalidDataException();
            int m=end.Hour*60+end.Minute;
            int slot=m>570&&m<=690?m-570:m>780&&m<=900?m-780+121:-1;
            if(slot<=last)throw new InvalidDataException();
            if(last==0){
                // A provider may truncate its oldest day in the middle of a session.
                if(slot!=step)return null;
                day.Ticks.Add(new MinuteDay.Tick{Time="09:30",Price=b.Open});
            }
            if(slot-last!=step+(last==120?1:0))total=null;
            total+=b.Amount;
            day.High=Math.Max(day.High,b.High);day.Low=day.Low==0?b.Low:Math.Min(day.Low,b.Low);
            day.Ticks.Add(new MinuteDay.Tick{Time=end.ToString("HH:mm",CI),Slot=slot,Price=b.Close,Volume=b.Vol,Amount=b.Amount,TotalAmount=total});
            last=slot;
        }
        if(last==0)return null;
        return new HistoryData{Day=day,Interval=step,Source=source};
    }
    internal static HistoryData Fetch(string id,string date,int preferred,CancellationToken token){
        if(!DepthSnapshot.Supported(id))throw new NotSupportedException();
        var age=(Session.Now.Date-DateTime.ParseExact(date,"yyyy-MM-dd",CI)).Days;
        if(age<0)return null;
        var sources=new List<Func<HistoryData>>();
        if(age<=20){
            sources.Add(()=>Recent(id,date,preferred==1?1:2,token));
            sources.Add(()=>Recent(id,date,preferred==1?2:1,token));
        }
        if(age<=90)sources.Add(()=>EastFive(id,date,token));
        if(age<=200)sources.Add(()=>Sina(id,date,5,token));
        sources.Add(()=>Sina(id,date,15,token));
        Exception failure=null;
        foreach(var fetch in sources){
            token.ThrowIfCancellationRequested();
            try{
                var data=fetch();
                if(data!=null&&data.Day.Date==date)return data;
            }catch(Exception e){token.ThrowIfCancellationRequested();failure=e;}
        }
        if(failure!=null)throw failure;
        return null;
    }
}


internal sealed partial class Explorer {
    int reviewIndex=-1,pressedBar=-1;
    HistoryData review;
    string reviewMessage="";
    readonly Dictionary<string,HistoryData> recentHistory=new Dictionary<string,HistoryData>();
    bool Reviewing{get{return reviewIndex>=0;}}
    bool CanReview{get{return !disposed&&page==0&&!Reviewing&&period!=3&&current!=null&&DepthSnapshot.Supported(current.Id)&&bars.Count>0;}}
    int CandleIndex(Point point){
        if(!CanReview||!(R(20,162,545,220).Contains(point)||R(20,418,545,48).Contains(point)))return -1;
        int end=bars.Count-skip,start=Math.Max(0,end-limit);
        return Math.Max(start,Math.Min(end-1,start+(int)((point.X/d-20)*(end-start)/545)));
    }
    string PeriodName{get{return period==0?"日 K":period==1?"周 K":"月 K";}}
    async void ReviewCandle(int index,bool reload=false){
        if(index<0||index>=bars.Count||(!Reviewing&&!CanReview))return;
        CancelChart();
        if(!Reviewing){
            StopDepth();StopTrades();ResizeDetails(false,false);
        }
        reviewIndex=index;review=null;reviewMessage="正在读取历史分时…";
        down=hot="";cursor=new Point(-1,-1);buttons.Clear();Invalidate();
        string id=current.Id,date=bars[index].Date;
        int preferred=minuteSource>0?minuteSource:source;
        string key=id+"|"+date+"|"+preferred;
        if(reload)recentHistory.Remove(key);
        else if(recentHistory.TryGetValue(key,out review))return;
        var c=new CancellationTokenSource();chart=c;
        try{
            var result=await Task.Run(()=>HistoryData.Fetch(id,date,preferred,c.Token));
            if(disposed||chart!=c||index!=reviewIndex||current.Id!=id)return;
            if(result==null){reviewMessage="公开行情源没有提供这一天的分时";return;}
            if(result.Day.Date!=date)throw new InvalidDataException();
            review=result;
            if(result.Day.Ticks.Last().Slot==241&&date!=Session.Now.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)){
                if(recentHistory.Count>=32)recentHistory.Clear();
                recentHistory[key]=result;
            }
        }catch(Exception ex){
            if(!disposed&&chart==c)reviewMessage="历史分时"+Series.Problem(ex)+"，请点刷新重试";
        }finally{
            if(chart==c)chart=null;c.Dispose();if(!disposed)Invalidate();
        }
    }
    void ExitReview(bool restore){
        CancelChart();reviewIndex=-1;pressedBar=-1;review=null;
        down=hot="";cursor=new Point(-1,-1);buttons.Clear();
        if(restore){SyncDetails();Invalidate();}
    }
    void ReviewHeader(Graphics g){
        Button(g,"back","‹ 返回"+PeriodName,14,10,92);
        Txt(g,"分时回看",120,8,84,30,bold,accent);
        Txt(g,sheet.ShortName(current)+"   "+current.Code,211,8,186,30,bold,ink,2);
        Button(g,"favorite",savedIds.Contains(current.Id)?"已自选":"＋ 自选",410,10,79);
        Button(g,"reviewLive","最新分时",499,10,100);
        Button(g,"close","×",615,10,30);
    }
    void DrawReview(Graphics g){
        string unit=period==0?"日":period==1?"周":"月";
        if(reviewIndex>0)Button(g,"reviewPrev","‹ 上一"+unit,16,57,80);
        Txt(g,bars[reviewIndex].Date,98,56,124,30,bold,ink,1);
        if(reviewIndex+1<bars.Count)Button(g,"reviewNext","下一"+unit+" ›",224,57,80);
        Txt(g,review==null?"按交易日期查询":review.Source+"  ·  "+review.Interval+" 分钟  ·  不复权",311,57,258,28,small,secondary,2);
        Button(g,"reviewReload","刷新",583,57,60);
        if(review==null){
            Txt(g,reviewMessage,20,206,620,42,bold,ink,1);
            Txt(g,"可用左右键切换日期，按 Esc 返回原来的 K 线位置",20,254,620,30,normal,secondary,1);
            return;
        }
        PaintMinute(g,review.Day);
    }
    void ReviewFooter(Graphics g){
        string title=review.Interval==1?"1 分钟分时":review.Interval+" 分钟收盘价连线";
        if(review.Day.Ticks.Last().Slot!=241)title+="  ·  截至 "+review.Day.Ticks.Last().Time;
        if(review.Day.Ticks.Any(x=>x.Average>0))title+="  ·  虚线均价";
        Txt(g,title,16,509,380,21,small,ink);
        Txt(g,review.Interval==1?"仅显示所选交易日行情":"该日期未取得 1 分钟数据，量柱按 "+review.Interval+" 分钟汇总",16,530,392,21,small,secondary);
        Txt(g,"左右键切换  ·  Esc 返回"+PeriodName,401,514,242,30,small,secondary,2);
    }
}
}

