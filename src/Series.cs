using System;
using System.Linq;
using System.Text;
using System.IO;
using System.Net;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Web.Script.Serialization;

namespace InkBar {
internal sealed class Series {
    internal string Caption="",Notice="";
    internal List<Candle> Bars=new List<Candle>();
    internal MinuteDay Day;
    internal static string[] Names={"未选","东方财富","腾讯","新浪"};
    internal static string Problem(Exception ex){
        if(ex is NotSupportedException)return "不支持该品种";
        var net=ex as WebException;
        if(net!=null){
            if(net.Status==WebExceptionStatus.Timeout)return "连接超时";
            if(net.Status==WebExceptionStatus.ProtocolError)return "接口暂不可用";
            return "网络连接中断";
        }
        if(ex is InvalidDataException)return "未返回有效行情";
        return "读取失败";
    }
    internal static Series Load(string id,int source,int period,CancellationToken token){
        var r=new Series();
        if(period==3){
            if(source!=1&&source!=2)throw new NotSupportedException();
            r.Day=MinuteDay.Fetch(id,source,token);r.Caption=Names[source];
            return r;
        }
        if(source<1||source>3)throw new NotSupportedException();
        r.Bars=source==3?Sina(id,period,token):Candle.Read(id,period,source,token);
        r.Caption=Names[source]+(source==3?" · 不复权":"");
        if(r.Bars.Count==1)r.Notice=Names[source]+"仅返回一根，可切换来源";
        return r;
    }
    internal static List<Candle> Group(List<Candle> daily,int period){
        if(period==0)return daily;
        return daily.GroupBy(b=>{
            DateTime t=DateTime.ParseExact(b.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture);
            return period==1?t.AddDays(-((int)t.DayOfWeek+6)%7):new DateTime(t.Year,t.Month,1);
        }).Select(g=>new Candle{Date=g.Last().Date,Open=g.First().Open,Close=g.Last().Close,Low=g.Min(x=>x.Low),High=g.Max(x=>x.High),Vol=g.Sum(x=>x.Vol),VolumeMissing=g.Any(x=>x.VolumeMissing),Amount=g.All(x=>x.Amount.HasValue)?g.Sum(x=>x.Amount):null}).ToList();
    }
    static List<Candle> Sina(string id,int period,CancellationToken token){
        string key=Feed.Map(id,2);
        if(key==null||!(id.StartsWith("0.")||id.StartsWith("1.")))throw new NotSupportedException();
        var obj=Json("https://money.finance.sina.com.cn/quotes_service/api/json_v2.php/CN_MarketData.getKLineData?symbol="+key+"&scale=240&ma=no&datalen="+(period==0?240:1023),token) as object[];
        var daily=new List<Candle>();
        if(obj!=null)foreach(var item in obj){
            var fields=new[]{"day","open","close","high","low","volume"}.Select(x=>Convert.ToString(Get(item,x),CultureInfo.InvariantCulture)).ToArray();
            DateTime date;var bar=Candle.Parse(fields);
            if(bar==null||!DateTime.TryParseExact(fields[0],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date))continue;
            bar.Amount=Feed.AmountField(Convert.ToString(Get(item,"amount"),CultureInfo.InvariantCulture));bar.Vol/=100;daily.Add(bar);
        }
        if(daily.Count==0)throw new InvalidDataException();
        return Group(daily.OrderBy(z=>z.Date).ToList(),period);
    }
    internal static object Get(object root,string key){
        var d=root as Dictionary<string,object>;object value;
        return d!=null&&d.TryGetValue(key,out value)?value:null;
    }
    internal static object Json(string url,CancellationToken token){
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.AllowAutoRedirect=false;req.UserAgent="InkBar/4.10";req.Timeout=req.ReadWriteTimeout=7500;
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        using(token.Register(req.Abort))using(var resp=req.GetResponse())
        using(var reader=new StreamReader(resp.GetResponseStream(),Encoding.UTF8)){
            if(resp.ContentLength>2097152)throw new InvalidDataException();
            var buffer=new char[8192];int n;var sb=new StringBuilder();
            while((n=reader.Read(buffer,0,buffer.Length))>0){
                sb.Append(buffer,0,n);if(sb.Length>2097152)throw new InvalidDataException();
            }
            return new JavaScriptSerializer().DeserializeObject(sb.ToString());
        }
    }
}
internal sealed class MinuteDay {
    internal sealed class Tick {
        internal int Slot;
        internal string Time;
        internal double Price,Volume,Average;
        internal decimal? Amount,TotalAmount;
    }
    internal string Date;
    internal double Previous,High,Low,LatestPrice;
    internal string QuoteTime;
    internal decimal? LatestAmount;
    internal List<BidPoint> Auction=new List<BidPoint>();
    internal List<Tick> Ticks=new List<Tick>();
    static double Num(object val){
        double d;
        if(!Double.TryParse(Convert.ToString(val,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out d)||Double.IsNaN(d)||Double.IsInfinity(d))return 0;
        return d;
    }
    internal static MinuteDay Fetch(string id,int source,CancellationToken token){
        var key=Feed.Map(id,source);
        if(key==null||!(id.StartsWith("0.")||id.StartsWith("1.")))throw new NotSupportedException();
        string url=source==1?
        "https://push2his.eastmoney.com/api/qt/stock/trends2/get?secid="+key+"&fields1=f1,f2,f3,f4,f5,f6,f7,f8,f9,f10,f11,f12,f13&fields2=f51,f52,f53,f54,f55,f56,f57,f58&ndays=1&iscr=1&iscca=0":
        "https://web.ifzq.gtimg.cn/appstock/app/minute/query?code="+key;
        return Parse(Series.Json(url,token),source,key);
    }
    internal static MinuteDay Parse(object root,int source,string key){
        var day=new MinuteDay();
        var data=Series.Get(root,"data"); object[] rows=null;
        if(source==1){
            if(Series.Get(data,"market")+"."+Series.Get(data,"code")!=key)throw new InvalidDataException();
            day.Previous=Num(Series.Get(data,"preClose"));
            rows=Series.Get(data,"trends") as object[];
        }else{
            var row=Series.Get(data,key);var detail=Series.Get(row,"data");
            var qt=Series.Get(Series.Get(row,"qt"),key) as object[];
            
            DateTime date;
            if(!DateTime.TryParseExact(""+Series.Get(detail,"date"),"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date))throw new InvalidDataException();
            day.Date=date.ToString("yyyy-MM-dd");rows=Series.Get(detail,"data") as object[];
            if(qt!=null&&qt.Length>34&&(""+qt[30]).StartsWith(date.ToString("yyyyMMdd"))){
                DateTime timestamp;
                if(DateTime.TryParseExact(""+qt[30],"yyyyMMddHHmmss",CultureInfo.InvariantCulture,DateTimeStyles.None,out timestamp)&&Num(qt[3])>0){
                    day.LatestAmount=Feed.TencentAmount(qt.Select(o=>Convert.ToString(o,CultureInfo.InvariantCulture)).ToArray(),true);
                    day.LatestPrice=Num(qt[3]);day.QuoteTime=timestamp.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
                }
                day.Previous=Num(qt[4]);day.High=Num(qt[33]);day.Low=Num(qt[34]);
            }
        }
        return ParseRows(day,rows,source);
    }
    internal static MinuteDay ParseTencentDay(object detail){
        var date=DateTime.ParseExact(""+Series.Get(detail,"date"),"yyyyMMdd",CultureInfo.InvariantCulture);
        return ParseRows(new MinuteDay{Date=date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)},Series.Get(detail,"data") as object[],2);
    }
    internal static MinuteDay ParseRows(MinuteDay day,object[] rows,int source){
        double prior=0;
        decimal? priorAmount=0,opening=null;
        if(rows!=null)foreach(var raw in rows){
            string[] f=(""+raw).Split(new[]{source==1?',':' '},StringSplitOptions.RemoveEmptyEntries);
            if(f.Length<(source==1?6:3))continue;
            DateTime time;double price,volume,avg=0;
            if(source==1){
                if(!DateTime.TryParseExact(f[0],"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out time))continue;
                string date=time.ToString("yyyy-MM-dd");
                if(day.Date!=null&&day.Date!=date)throw new InvalidDataException();
                day.Date=date;price=Num(f[2]);volume=Num(f[5]);if(f.Length>=8)avg=Num(f[7]);
                var top=Num(f[3]);var bottom=Num(f[4]);
                if((time.Hour>9||time.Hour==9&&time.Minute>=30)&&top>=price&&bottom>0&&bottom<=price){
                    day.High=Math.Max(day.High,top);day.Low=day.Low<=0?bottom:Math.Min(day.Low,bottom);
                }
            }else{
                if(!DateTime.TryParseExact(f[0],"HHmm",CultureInfo.InvariantCulture,DateTimeStyles.None,out time))continue;
                price=Num(f[1]);double total=Num(f[2]);volume=Math.Max(0,total-prior);if(time.Hour>9||time.Hour==9&&time.Minute>=30)prior=total;
            }
            int t=time.Hour*60+time.Minute;
            if(source==1&&t==566&&f.Length>=7)opening=Feed.AmountField(f[6]);
            if(t>=555&&t<=565&&price>0){
                int sec=(t-555)*60;
                if(day.Auction.Count==0||day.Auction.Last().Second<sec)
                    day.Auction.Add(new BidPoint{Second=sec,Minute=true,Price=price,Reference=true});
            }
            if(t<570||t>900||(t>690&&t<780)||price<=0)continue;
            int slot=t<=690?t-570:t-780+121;
            if(day.Ticks.Count!=0&&day.Ticks.Last().Slot>=slot)continue;
            // Eastmoney reports minute values. Tencent minute rows, where present,
            // contain cumulative amounts. Do not allocate a gap to the next minute.
            decimal? minute=null,totalAmount=null;
            bool contiguous=slot==0||day.Ticks.Count!=0&&(day.Ticks.Last().Slot+1==slot||
                slot==122&&day.Ticks.Last().Slot==120);
            if(source==1){
                if(f.Length>=7)minute=Feed.AmountField(f[6]);
                if(slot==0&&opening>0&&(!minute.HasValue||minute==0))minute=opening;
                if(slot==1&&day.Ticks.Count==0&&opening.HasValue){priorAmount=opening;contiguous=true;}
                if(contiguous)totalAmount=priorAmount+minute;
            }else if(f.Length>=4){
                totalAmount=Feed.AmountField(f[3]);
                if(contiguous&&totalAmount>=priorAmount)minute=totalAmount-priorAmount;
                if(totalAmount<priorAmount)totalAmount=null;
            }
            priorAmount=totalAmount;
            day.Ticks.Add(new Tick{Slot=slot,Time=time.ToString("HH:mm"),Price=price,Average=avg,Volume=Math.Max(0,volume),Amount=minute,TotalAmount=totalAmount});
        }
        if(day.Ticks.Count==0&&day.Auction.Count==0)throw new InvalidDataException();
        return day;
    }
}
}
