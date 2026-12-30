using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace InkBar {
internal sealed class Quote {
    internal string Name,Time;
    internal DepthSnapshot Depth;
    internal double AuctionPrice,PreviousPrice,OpenPrice;
    internal bool IsReference;
    internal void SetAuction(decimal? previous,decimal? open,decimal? bid,decimal? ask){
        AuctionPrice=0;IsReference=false;
        PreviousPrice=(double)(previous??0);OpenPrice=(double)(open??0);
        if(Time==null||Time.Length!=19||Time[11]!='0'||Time[12]!='9')return;
        int minute=(Time[14]-'0')*10+Time[15]-'0';
        if(minute<15||minute>=30)return;
        if(minute>=25&&open>0){AuctionPrice=OpenPrice;return;}
        if(bid>0&&bid==ask){AuctionPrice=(double)bid.Value;return;}
        if(Price>0&&previous>0&&Price!=previous){
            AuctionPrice=(double)Price.Value;IsReference=true;
        }
    }
    internal decimal? Price,Change,Turnover,Amount;
    internal static string Money(decimal? amount){
        if(!amount.HasValue||amount<0)return "—";
        decimal n=amount.Value;
        if(n>=1000000000000m)return (n/1000000000000m).ToString("0.00",CultureInfo.InvariantCulture)+"万亿";
        if(n>=100000000m)return (n/100000000m).ToString("0.00",CultureInfo.InvariantCulture)+"亿";
        if(n>=10000m)return (n/10000m).ToString("0.00",CultureInfo.InvariantCulture)+"万";
        return n.ToString("0.##",CultureInfo.InvariantCulture);
    }
    internal string ExactAmount(string id){
        string unit=id.StartsWith("116.")?"港元":id.StartsWith("105.")||id.StartsWith("106.")||id.StartsWith("107.")?"美元":id.StartsWith("0.")||id.StartsWith("1.")?"元":"";
        return Amount.HasValue?Amount.Value.ToString("#,##0.##",CultureInfo.InvariantCulture)+unit:"—";
    }
    internal static decimal? Metric(Quote q,int column){
        return q==null?null:column==2?q.Price:column==3?q.Change:column==4?q.Turnover:column==5?q.Amount:null;
    }
    internal string Rate{get{return Turnover.HasValue?Turnover.Value.ToString("0.00",CultureInfo.InvariantCulture)+"%":"—";}}
    internal string Value {get{return Price.HasValue?Price.Value.ToString("0.00####",CultureInfo.InvariantCulture):"—";}}
    internal string Pct {get{return Change.HasValue?Change.Value.ToString("+0.00;-0.00;0.00",CultureInfo.InvariantCulture)+"%":"—";}}
}
internal sealed class Result {
    internal Dictionary<string,Quote> Items=new Dictionary<string,Quote>(StringComparer.OrdinalIgnoreCase);
    internal int Failed,Unsupported;
    // Only compare valid records from the same provider and trading date.
    // A missing or suspended security must never be filled from a previous round.
    internal bool GuardOrder(Dictionary<string,Quote> prior){
        bool changed=false;
        foreach(var id in Items.Keys.ToArray()){
            Quote old,q=Items[id];
            if(q.Time==null||q.Time.Length!=19||!q.Price.HasValue||!q.Change.HasValue||
               !prior.TryGetValue(id,out old)||old.Time==null||old.Time.Length!=19||
               !old.Price.HasValue||!old.Change.HasValue)continue;
            if(string.CompareOrdinal(old.Time,0,q.Time,0,10)==0&&string.CompareOrdinal(old.Time,q.Time)>0)
                {Items[id]=old;changed=true;}
        }
        return changed;
    }
}
internal static class Feed {
    static readonly CultureInfo ci=CultureInfo.InvariantCulture;
    static string Val(Dictionary<string,object> row,string key){
        object x;
        return row.TryGetValue(key,out x)?Convert.ToString(x,ci):"";
    }
    static decimal? Num(string s){
        decimal d;return Decimal.TryParse(s,NumberStyles.Float,ci,out d)?(decimal?)d:null;
    }
    static decimal? RateOf(string field){
        decimal? n=Num(field);
        return n.HasValue&&n.Value>=0?n:null;
    }
    internal static decimal? AmountField(string field){
        var n=RateOf(field);
        return n.HasValue&&n.Value<=100000000000000000m?n:null;
    }
    internal static decimal? TencentAmount(string[] fields,bool mainland){
        if(mainland&&fields.Length>35&&!String.IsNullOrEmpty(fields[35])){
            // The embedded price/volume/value tuple supplies whole yuan without rounding to 万.
            var tuple=fields[35].Split('/');
            if(tuple.Length==3){
                var amount=AmountField(tuple[2]);
                if(amount.HasValue)return amount;
            }
        }
        // The fallback amount is in 万 for mainland quotes and local units for HK/US.
        return fields.Length>37?AmountField(fields[37])*(mainland?10000m:1m):null;
    }
    internal static string Map(string id,int provider){
        if(provider==2&&System.Text.RegularExpressions.Regex.IsMatch(id,@"^PT\.[A-Za-z0-9]{8}$"))return "pt"+id.Substring(3);
        if(!Book.Valid.IsMatch(id))return null;
        if(provider==1)return id;
        if(provider!=2)return null;
        int dot=id.IndexOf('.');string market=id.Substring(0,dot),c=id.Substring(dot+1);
        switch(market){
            case "0":
                if(c.Length!=6||!c.All(Char.IsDigit))return null;
                if(c.StartsWith("92")||c.StartsWith("8")||c.StartsWith("4"))return "bj"+c;
                return "sz"+c;
            case "1":return c.Length==6&&c.All(Char.IsDigit)?"sh"+c:null;
            case "105":case "106":case "107":return "us"+c;
            case "116":return c.Length==5&&c.All(Char.IsDigit)?"hk"+c:null;
            default:return null;
        }
    }
    internal static void East(string json,Result result,Dictionary<string,string> wanted){
        var root=new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string,object>;
        if(root==null || Val(root,"rc")!="0" || !root.ContainsKey("data"))throw new InvalidDataException();
        var data=root["data"] as Dictionary<string,object>;
        if(data==null||!data.ContainsKey("diff"))throw new InvalidDataException();
        var rows=data["diff"] as object[];
        if(rows==null)throw new InvalidDataException();
        foreach(var obj in rows){
            var row=obj as Dictionary<string,object>;if(row==null)continue;
            string id;
            if(!wanted.TryGetValue(Val(row,"f13")+"."+Val(row,"f12"),out id))continue;
            long sec;string time="";
            if(long.TryParse(Val(row,"f124"),out sec)&&sec>0&&sec<32503680000L)
                time=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(sec).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            result.Items[id]=new Quote{Name=Val(row,"f14"),Price=Num(Val(row,"f2")),Change=Num(Val(row,"f3")),Amount=AmountField(Val(row,"f6")),Turnover=RateOf(Val(row,"f8")),Time=time};
            result.Items[id].SetAuction(Num(Val(row,"f18")),Num(Val(row,"f17")),Num(Val(row,"f31")),Num(Val(row,"f32")));
        }
    }
    internal static void Tencent(string text,Result result,Dictionary<string,string> wanted,string depthId=null){
        foreach(string line in text.Split(';')){
            int eq=line.IndexOf('=');if(eq<3)continue;
            string key=line.Substring(0,eq).Trim(),id;
            if(!key.StartsWith("v_")||!wanted.TryGetValue(key.Substring(2),out id))continue;
            string[] f=line.Substring(eq+1).Trim().Trim('"').Split('~');
            if(f.Length<33)continue;
            string time=f[30];DateTime date;
            if(DateTime.TryParseExact(time,"yyyyMMddHHmmss",ci,DateTimeStyles.None,out date))time=date.ToString("yyyy-MM-dd HH:mm:ss");
            var price=Num(f[3]);if(price==0)price=null;
            bool mainland=key.StartsWith("v_sh")||key.StartsWith("v_sz")||key.StartsWith("v_bj");
            result.Items[id]=new Quote{Name=f[1],Price=price,Amount=TencentAmount(f,mainland||key.StartsWith("v_pt")),Change=price.HasValue?Num(f[32]):null,Turnover=price.HasValue&&f.Length>38&&mainland?RateOf(f[38]):null,Time=time};
            if(mainland&&id==depthId)result.Items[id].Depth=DepthSnapshot.Read(id,f);
            if(time.Length==19&&time[11]=='0'&&time[12]=='9'&&time[14]<'3')
                result.Items[id].SetAuction(Num(f[4]),Num(f[5]),Num(f[9]),Num(f[19]));
        }
    }
    internal static Result Fetch(IEnumerable<string> ids,int provider,CancellationToken token,int batchLimit=48,string depthId=null){
        if(provider!=1&&provider!=2)throw new ArgumentException();
        var mapped=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var result=new Result();
        foreach(string id in ids.Distinct()){
            string key=Map(id,provider);
            if(key==null){result.Unsupported++;continue;}
            mapped[key]=id;
        }
        string[] keys=mapped.Keys.ToArray();
        for(int i=0;i<keys.Length;i+=batchLimit){
            token.ThrowIfCancellationRequested();
            string[] batch=keys.Skip(i).Take(batchLimit).ToArray();
            string url=(provider==1?"https://push2.eastmoney.com/api/qt/ulist.np/get?fltt=2&fields=f12,f13,f14,f2,f3,f6,f8,f124,f17,f18,f31,f32&secids=":"https://qt.gtimg.cn/q=")+String.Join(",",batch);
            try{
                var req=(HttpWebRequest)WebRequest.Create(url);
                req.Method="GET";req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;
                req.UserAgent="InkBar/4.10";req.Timeout=6500;req.ReadWriteTimeout=6500;
                req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
                using(token.Register(req.Abort))
                using(var response=(HttpWebResponse)req.GetResponse())
                using(var reader=new StreamReader(response.GetResponseStream(),provider==1?Encoding.UTF8:Encoding.GetEncoding(936))){
                    if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>2097152)throw new InvalidDataException();
                    var buf=new char[8192];var body=new StringBuilder();int n;
                    while((n=reader.Read(buf,0,buf.Length))>0){
                        body.Append(buf,0,n);if(body.Length>2097152)throw new InvalidDataException();
                    }
                    if(provider==1)East(body.ToString(),result,mapped);else Tencent(body.ToString(),result,mapped,depthId);
                }
            }catch(Exception){token.ThrowIfCancellationRequested();result.Failed+=keys.Length-i;break;}
        }
        return result;
    }
}
}


