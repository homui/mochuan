using System;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;

namespace InkBar {
internal sealed class FlowPair {
    internal DateTime Date,Previous;
    internal decimal Current,Prior;
    internal bool All;
    internal string Change {
        get {
            if(Prior<=0)return "—";
            decimal delta=Current-Prior;
            if(delta==0)return "持平   0.00%";
            string value=Math.Abs(delta)<1000000m?"不足 0.01 亿":Billions(Math.Abs(delta));
            return (delta>0?"放量  ":"缩量  ")+value+"   "+(delta*100m/Prior).ToString("+0.00;-0.00;0.00",CultureInfo.InvariantCulture)+"%";
        }
    }
    internal static string Billions(decimal n){return (n/100000000m).ToString("#,##0.00",CultureInfo.InvariantCulture)+" 亿";}
}
internal sealed class FlowSeries {
    // Minute labels refer to the END of each interval. Never use the last, unfinished point.
    internal Dictionary<DateTime,decimal> Points=new Dictionary<DateTime,decimal>();
    internal DateTime Day,Previous;
    static DateTime ParseDate(object date){
        DateTime d;
        return DateTime.TryParseExact(date as string,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out d)?d:DateTime.MinValue;
    }
    internal static bool Slot(int m){return (m>=570&&m<=690)||(m>=780&&m<=900);}
    internal static FlowSeries Read(object root,string code){
        var quote=Series.Get(Series.Get(root,"data"),code);
        var source=Series.Get(quote,"data") as object[];
        var qt=Series.Get(Series.Get(quote,"qt"),code) as object[];
        DateTime cutoff;
        if(qt==null||qt.Length<=30||!DateTime.TryParseExact(qt[30] as string,"yyyyMMddHHmmss",CultureInfo.InvariantCulture,DateTimeStyles.None,out cutoff))throw new InvalidDataException();
        if(source==null||source.Length<2)throw new InvalidDataException();
        var s=new FlowSeries{Day=ParseDate(Series.Get(source[0],"date")),Previous=ParseDate(Series.Get(source[1],"date"))};
        if(s.Day!=cutoff.Date||s.Previous==DateTime.MinValue||s.Day<=s.Previous)throw new InvalidDataException();
        foreach(var day in source.Take(2)){
            var date=ParseDate(Series.Get(day,"date"));
            decimal last=0;
            foreach(var item in Series.Get(day,"data") as object[]??new object[0]){
                var f=(item as string??"").Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                DateTime stamp;
                if(f.Length<4||!DateTime.TryParseExact(f[0],"HHmm",CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp)||!Slot(stamp.Hour*60+stamp.Minute))continue;
                decimal? value=Feed.AmountField(f[3]);
                if(!value.HasValue||value<=0||value<last)continue;
                DateTime point=date+stamp.TimeOfDay;
                if(point>cutoff)continue;
                last=value.Value;s.Points[point]=last;
            }
        }
        return s;
    }
    internal static FlowSeries Fetch(string code,CancellationToken token){
        return Read(Series.Json("https://web.ifzq.gtimg.cn/appstock/app/day/query?code="+code,token),code);
    }
    internal static FlowSeries Merge(FlowSeries sh,FlowSeries sz){
        if(sh.Day!=sz.Day||sh.Previous!=sz.Previous)throw new InvalidDataException();
        var both=new FlowSeries{Day=sh.Day,Previous=sh.Previous};
        foreach(var kv in sh.Points){
            decimal n;if(sz.Points.TryGetValue(kv.Key,out n))both.Points.Add(kv.Key,kv.Value+n);
        }
        return both;
    }
    internal static DateTime Minute(DateTime stamp){
        int m=stamp.Hour*60+stamp.Minute;
        return stamp.Date.AddMinutes(m>690&&m<780?690:Math.Min(900,m));
    }
    internal FlowPair Match(DateTime stamp){
        if(stamp.Date!=Day)return null;
        DateTime t=Minute(stamp);
        for(int i=0;i<=2;i++,t=t.AddMinutes(-1)){
            if(!Slot(t.Hour*60+t.Minute))continue;
            decimal a,b;var prev=Previous+t.TimeOfDay;
            if(Points.TryGetValue(t,out a)&&Points.TryGetValue(prev,out b)&&b>0)
                return new FlowPair{Date=t,Previous=prev,Current=a,Prior=b};
        }
        return null;
    }
}
// Only save public market-wide totals. A missing previous session must never turn into a comparison with an arbitrary older day.
internal sealed class FlowHistory {
    readonly Dictionary<DateTime,decimal> totals=new Dictionary<DateTime,decimal>();
    readonly string file;
    internal FlowHistory(string path){
        file=path;if(file==null)return;
        try{
            if(!File.Exists(file)||new FileInfo(file).Length>150000)return;
            foreach(string row in File.ReadLines(file)){
                var f=row.Split('|');DateTime d;
                if(f.Length!=2||!DateTime.TryParseExact(f[0],"yyyyMMddHHmm",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))continue;
                var n=Feed.AmountField(f[1]);if(n>0)totals[d]=n.Value;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal void Sample(DateTime stamp,decimal amount){
        var t=FlowSeries.Minute(stamp);
        if(amount<=0||!FlowSeries.Slot(t.Hour*60+t.Minute)||totals.ContainsKey(t))return;
        // Accept the first complete scan in the first few seconds. During recess use the final close.
        if(stamp-t>TimeSpan.FromSeconds(5)&&t.Hour!=15&&t.TimeOfDay!=new TimeSpan(11,30,0))return;
        totals[t]=amount;
        if(file==null)return;
        var keep=totals.Keys.Select(x=>x.Date).Distinct().OrderByDescending(x=>x).Take(5).ToArray();
        foreach(var old in totals.Keys.Where(k=>!keep.Contains(k.Date)).ToArray())totals.Remove(old);
        var lines=totals.Select(kv=>kv.Key.ToString("yyyyMMddHHmm",CultureInfo.InvariantCulture)+"|"+kv.Value.ToString(CultureInfo.InvariantCulture)).ToArray();
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file+".tmp",lines);
            if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal FlowPair Compare(FlowSeries online,DateTime stamp){
        if(online==null||online.Day!=stamp.Date)return null;
        var t=FlowSeries.Minute(stamp);
        var prev=online.Previous+t.TimeOfDay;
        decimal a,b;
        for(int i=0;i<2;i++,t=t.AddMinutes(-1),prev=prev.AddMinutes(-1)){
            if(t.Hour*60+t.Minute>570&&totals.TryGetValue(t,out a)&&totals.TryGetValue(prev,out b)&&b>0)
                return new FlowPair{Date=t,Previous=prev,Current=a,Prior=b,All=true};
        }
        return online.Match(stamp);
    }
}
internal partial class Universe {
    internal FlowPair Flow;
    internal bool Incomplete;
}
internal sealed partial class Explorer {
    FlowSeries flowSeries;
    FlowHistory flowHistory;
    CancellationTokenSource flowFetch;
    DateTime nextFlow;
    void StopFlow(){
        if(flowFetch!=null){var old=flowFetch;flowFetch=null;old.Cancel();nextFlow=DateTime.MinValue;}
    }
    async void StartFlow(bool force){
        DateTime now=Session.Now;
        if(flowFetch!=null||!force&&now<nextFlow)return;
        var c=new CancellationTokenSource();flowFetch=c;
        // Allow the provider to finalize its minute bar before requesting the next pair.
        nextFlow=now.Date.AddHours(now.Hour).AddMinutes(now.Minute+1).AddSeconds(7);
        try{
            var pair=await Task.WhenAll(new[]{"sh000002","sz399107"}.Select(k=>Task.Run(()=>FlowSeries.Fetch(k,c.Token),c.Token)));
            if(disposed||flowFetch!=c||page!=2)return;
            var combined=FlowSeries.Merge(pair[0],pair[1]);
            if(combined.Day==now.Date&&now.TimeOfDay>=new TimeSpan(9,30,0)&&!combined.Points.ContainsKey(FlowSeries.Minute(now)))
                nextFlow=now.AddSeconds(12);
            if(flowSeries==null||combined.Day>flowSeries.Day||combined.Day==flowSeries.Day&&combined.Points.Count>=flowSeries.Points.Count)
                flowSeries=combined;
            var target=rankHeld?(pendingRank==null?null:pendingRank.data):U;
            if(target!=null&&target.QuoteAt!=""){UpdateFlow(target,false);Invalidate();}
        }catch(Exception){if(flowFetch==c)nextFlow=now.AddSeconds(20);}
        finally{if(flowFetch==c){flowFetch=null;if(!disposed)Invalidate();}c.Dispose();}
    }
    void UpdateFlow(Universe u,bool sample){
        DateTime stamp;
        if(!DateTime.TryParseExact(u.QuoteAt,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp))return;
        if(flowHistory==null)flowHistory=new FlowHistory(sheet.demo?null:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"InkBar","market-totals.txt"));
        u.Incomplete=u.Prices.Count!=u.All.Rows.Count||u.Prices.Values.Any(q=>!q.Amount.HasValue);
        if(sample&&!u.Incomplete&&u.All.Amount.HasValue)flowHistory.Sample(stamp,u.All.Amount.Value);
        var pair=flowHistory.Compare(flowSeries,stamp);
        if(sample||u.Flow==null||pair!=null&&pair.Date>=u.Flow.Date)u.Flow=pair;
    }
    void PaintFlow(Graphics g){
        var pair=U.Flow;
        string label=U.Incomplete?"沪深京成交额 · 部分":"沪深京成交额"+(U.QuoteAt.Length==19?"   "+U.QuoteAt.Substring(11):"");
        Txt(g,label,18,49,167,19,small,secondary);
        Txt(g,U.All.Amount.HasValue?FlowPair.Billions(U.All.Amount.Value):"—",18,68,168,23,bold,ink);
        Line(g,line,183,54,183,86);
        string scope=pair==null?"较昨同期":(pair.All?"沪深京":"沪深")+"较昨同期   "+pair.Date.ToString("HH:mm");
        Txt(g,scope,200,49,242,19,small,secondary);
        string state=flowFetch!=null||U.QuoteAt==""&&busyMarket?"正在获取同期数据…":U.QuoteAt==""?"—":U.QuoteAt.Length>=16&&String.CompareOrdinal(U.QuoteAt.Substring(11,5),"09:30")<0?"开盘后显示":"暂无同期数据";
        Txt(g,pair==null?state:pair.Change,200,68,244,23,pair==null?small:bold,ink);
        if(pair!=null){
            string details=pair.Date.ToString("MM/dd",CultureInfo.InvariantCulture)+"  "+FlowPair.Billions(pair.Current)+"    /    "+pair.Previous.ToString("MM/dd",CultureInfo.InvariantCulture)+"  "+FlowPair.Billions(pair.Prior);
            Txt(g,(pair.All?"沪深京同期约  ":"沪深同期  ")+details,18,90,425,20,small,secondary);
        }
    }
}
}
