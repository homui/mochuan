using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Linq;
using System.Globalization;
using System.Web.Script.Serialization;

namespace InkBar {
internal class Board {
    internal string Name,Kind,Id;
    internal List<Stock> Rows=new List<Stock>();
    internal int Up,Down,Even;
    internal decimal? Mean,Amount,Direct;
    internal decimal? Rate{get{return Direct??Mean;}}
    internal int Size=-1;
    internal string Lead;
    internal void Calc(Dictionary<string,Quote> data){
        Up=Down=Even=0;decimal sum=0;Amount=null;
        foreach(var s in Rows){
            Quote q;if(!data.TryGetValue(s.Id,out q)||!q.Change.HasValue)continue;
            if(q.Amount.HasValue)Amount=(Amount??0)+q.Amount.Value;
            decimal v=q.Change.Value;sum+=v;
            if(v>0)Up++;else if(v<0)Down++;else Even++;
        }
        int n=Up+Down+Even;Mean=n==0?(decimal?)null:sum/n;
    }
}
internal partial class Universe {
    internal static readonly string[] IndexCodes={"1.000001","0.399001","0.399006"};
    internal Dictionary<string,Quote> Indexes=new Dictionary<string,Quote>();
    internal Board All=new Board{Name="沪深北 A 股",Kind="市场"};
    internal List<Board> Boards=new List<Board>();
    internal Dictionary<string,Stock> Names=new Dictionary<string,Stock>();
    internal Dictionary<string,Quote> Prices=new Dictionary<string,Quote>();
    internal string Date="";
    internal DateTime Checked;
    internal string QuoteAt="";
    internal string Origin="腾讯";
    internal DateTime CatalogAt;
    internal bool EastFailed;
    internal void Apply(Result result){
        var aligned=new Dictionary<string,Quote>();
        var dates=result.Items.Values.Where(q=>q.Price.HasValue&&q.Change.HasValue&&q.Time!=null&&q.Time.Length>=10).GroupBy(q=>q.Time.Substring(0,10)).OrderByDescending(g=>g.Count()).FirstOrDefault();
        if(dates==null||String.CompareOrdinal(dates.Key,Date)<0)throw new InvalidDataException();
        var indices=new Dictionary<string,Quote>();
        foreach(var kv in result.Items){
            var q=kv.Value;
            if(q.Price.HasValue&&q.Change.HasValue&&q.Time!=null&&q.Time.StartsWith(dates.Key)){
                if(IndexCodes.Contains(kv.Key))indices[kv.Key]=q;
                else if(Names.ContainsKey(kv.Key))aligned[kv.Key]=q;
            }
        }
        if(All.Rows.Count>20&&aligned.Count<All.Rows.Count*0.85)throw new InvalidDataException();
        var stamps=aligned.Values.Select(v=>v.Time).Where(t=>t.Length==19).OrderBy(t=>t,StringComparer.Ordinal).ToList();
        var stamp=stamps.Count==0?dates.Key:stamps[stamps.Count/2];
        if(String.CompareOrdinal(stamp,QuoteAt)<0)throw new InvalidDataException();
        QuoteAt=stamp;Indexes=indices;Prices=aligned;Date=dates.Key;Checked=DateTime.Now;
        Recount();
    }
    internal void Recount(){
        All.Calc(Prices);
    }
}
internal sealed class Candle {
    internal string Date;
    internal double Open,Close,High,Low,Vol;
    internal bool VolumeMissing;
    internal decimal? Amount,Turnover;
    internal static Candle WithMetrics(string[] fields,int provider,bool mainland){
        var b=Parse(fields);
        if(b==null)return null;
        if(provider==1){
            if(fields.Length>6)b.Amount=Feed.AmountField(fields[6]);
            if(fields.Length>10)b.Turnover=Feed.AmountField(fields[10]);
        }else if(provider==2&&mainland&&fields.Length>=9){
            // newfqkline returns mainland turnover as a percentage and amount in ten-thousand yuan.
            b.Turnover=Feed.AmountField(fields[7]);
            b.Amount=Feed.AmountField(fields[8])*10000m;
        }
        return b;
    }
    internal static Candle Parse(string[] f){
        double o,c,h,l,v;
        if(f.Length<6||!Number(f[1],out o)||!Number(f[2],out c)||!Number(f[3],out h)||!Number(f[4],out l)||h<Math.Max(o,c)||l>Math.Min(o,c))return null;
        bool missing=!Number(f[5],out v)||v<0;
        return new Candle{Date=f[0],Open=o,Close=c,High=h,Low=l,Vol=missing?0:v,VolumeMissing=missing};
    }
    static bool Number(string s,out double n){return Double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&!Double.IsNaN(n)&&!Double.IsInfinity(n);}
    static object Get(object root,string key){
        var d=root as Dictionary<string,object>;object val;
        return d!=null&&d.TryGetValue(key,out val)?val:null;
    }
    internal static List<Candle> Read(string id,int period,int provider,CancellationToken cancel){
        string key=Feed.Map(id,provider);if(key==null)throw new NotSupportedException();
        if(provider==2&&id.StartsWith("105."))key+=".OQ";
        else if(provider==2&&id.StartsWith("106."))key+=".N";
        bool mainland=id.StartsWith("0.")||id.StartsWith("1.");
        string step=new[]{"day","week","month"}[period];
        string url=provider==1?
            "https://push2his.eastmoney.com/api/qt/stock/kline/get?secid="+key+"&klt="+(101+period)+"&fqt=1&end=20500101&lmt=240&fields1=f1,f2,f3,f4,f5,f6&fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61":
            "https://web.ifzq.gtimg.cn/appstock/app/"+(mainland?"newfqkline":"fqkline")+"/get?param="+key+","+step+",,,240,qfq";
        var request=(HttpWebRequest)WebRequest.Create(url);
        request.Method="GET";request.AllowAutoRedirect=false;request.Timeout=request.ReadWriteTimeout=6800;
        request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        request.UserAgent="InkBar/4.10";
        object root;
        using(cancel.Register(request.Abort))
        using(var resp=request.GetResponse())
        using(var reader=new StreamReader(resp.GetResponseStream(),Encoding.UTF8)){
            if(resp.ContentLength>2097152)throw new InvalidDataException();
            root=new JavaScriptSerializer().DeserializeObject(reader.ReadToEnd());
        }
        var d=Get(root,"data");object[] raw;
        if(provider==1){
            if(Get(d,"market")+"."+Get(d,"code")!=key)throw new InvalidDataException();
            raw=Get(d,"klines") as object[];
        }else{
            var row=Get(d,key);raw=(Get(row,"qfq"+step)??Get(row,step)) as object[];
        }
        var bars=new List<Candle>();
        if(raw!=null)foreach(var r in raw){
            var arr=r as object[];
            if(arr==null&&!(r is string))continue;
            var fields=arr==null?((string)r).Split(','):arr.Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture)).ToArray();
            var b=WithMetrics(fields,provider,mainland);
            if(b!=null)bars.Add(b);
        }
        if(bars.Count==0)throw new InvalidDataException();
        if(provider==2&&period==0&&(id.StartsWith("0.")||id.StartsWith("1."))){
            var q=Get(Get(Get(d,key),"qt"),key) as object[];DateTime when;
            if(q!=null&&q.Length>35&&DateTime.TryParseExact(""+q[30],"yyyyMMddHHmmss",CultureInfo.InvariantCulture,DateTimeStyles.None,out when)){
                var last=bars.FirstOrDefault(x=>x.Date==when.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                if(last!=null){
                    var fields=q.Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture)).ToArray();
                    double volume;
                    if(fields.Length>36&&Number(fields[36],out volume)&&!last.VolumeMissing&&Math.Abs(volume-last.Vol)<1){
                        last.Amount=Feed.TencentAmount(fields,true)??last.Amount;
                        if(fields.Length>38)last.Turnover=Feed.AmountField(fields[38])??last.Turnover;
                    }
                }
            }
        }
        return bars.OrderBy(b=>b.Date,StringComparer.Ordinal).ToList();
    }
}
}
