using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading;
namespace InkBar {
internal static class OnlineMarket {
    const string Rank="https://proxy.finance.qq.com/cgi/cgi-bin/rank/";
    static string Field(object row,string key){return Convert.ToString(Series.Get(row,key),CultureInfo.InvariantCulture)??"";}
    static int CountOf(string s){int n;return Int32.TryParse(s,out n)&&n>=0?n:-1;}
    static decimal? Signed(string s){
        decimal value;
        return decimal.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out value)?(decimal?)value:null;
    }
    static void CheckCode(string code){if(!Regex.IsMatch(code,@"^pt[A-Za-z0-9]{8}$"))throw new InvalidDataException();}
    static string StockKey(string symbol){
        if(!Regex.IsMatch(symbol,@"^(sh|sz|bj)[0-9]{6}$"))throw new InvalidDataException();
        return (symbol.StartsWith("sh")?"1.":"0.")+symbol.Substring(2);
    }
    static List<object> Pages(string path,CancellationToken token,Action<int,int> progress=null){
        // Price ties and trades can move a name across a boundary between two requests.
        // Overlap slices and require a complete unique set before publishing any of it.
        for(int attempt=0;attempt<2;attempt++){
            var unique=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            int expected=-1,offset=0;
            while(true){
                token.ThrowIfCancellationRequested();
                var url=Rank+path+"&_appver=11.17.0&sort_type=price&direct=down&count=200&offset="+offset;
                var root=Series.Json(url,token);
                var data=Series.Get(root,"data");var list=Series.Get(data,"rank_list") as object[];
                int total=CountOf(Field(data,"total"));
                if(Field(root,"code")!="0"||total<1||total>15000||list==null||list.Length==0||CountOf(Field(data,"offset"))!=offset)throw new InvalidDataException();
                if(expected!=-1&&total!=expected)break;
                expected=total;
                foreach(object item in list){
                    string symbol=Field(item,"code");
                    if(symbol.Length>0)unique[symbol]=item;
                }
                if(progress!=null)progress(unique.Count,total);
                if(offset+list.Length>=total){
                    if(unique.Count==expected)return unique.Values.ToList();
                    break;
                }
                offset+=Math.Max(1,list.Length*(attempt==0?7:5)/8);
                if(token.WaitHandle.WaitOne(35))token.ThrowIfCancellationRequested();
            }
        }
        throw new InvalidDataException("在线名单不完整");
    }
    internal static Universe Stocks(Board sector,CancellationToken token,Action<int,int> progress){
        bool east=sector!=null&&sector.Id.StartsWith("90.BK");
        var u=new Universe();
        if(sector!=null){u.All.Name=sector.Name;u.All.Id=sector.Id;}
        if(sector!=null&&!east)CheckCode(sector.Id);
        var records=east?EastPages("b:"+sector.Id.Substring(3)+"+f:!50",token):
            Pages("hs/getBoardRankList?board_code="+(sector==null?"aStock":sector.Id),token,progress);
        foreach(var item in records){
            var id=east?Field(item,"f13")+"."+Field(item,"f12"):StockKey(Field(item,"code"));
            if(!Regex.IsMatch(id,@"^[01]\.\d{6}$"))throw new InvalidDataException();
            var stock=new Stock(id,u.Names.Count){Name=Field(item,east?"f14":"name")};
            if(stock.Name.Length==0||u.Names.ContainsKey(id))throw new InvalidDataException();
            stock.Initials=Initials(stock.Name);
            u.Names.Add(id,stock);u.All.Rows.Add(stock);
        }
        if(u.Names.Count<(sector==null?4000:1))throw new InvalidDataException();
        u.CatalogAt=Session.Now;
        return u;
    }
    internal static string Initials(string name){return StockSpelling.Get(name);}
    static List<object> EastPages(string filter,CancellationToken token){
        var all=new Dictionary<string,object>();
        int total=0;
        for(int p=1;p<=100;p++){
            var root=Series.Json("https://push2.eastmoney.com/api/qt/clist/get?fltt=2&invt=2&np=1&fid=f12&po=0&pz=100&pn="+p+"&fs="+filter+"&fields=f2,f3,f6,f12,f13,f14,f104,f105,f106,f124,f128",token);
            var data=Series.Get(root,"data");var items=Series.Get(data,"diff") as object[];
            int n=CountOf(Field(data,"total"));
            if(items==null||items.Length==0||n<1||p!=1&&n!=total)throw new InvalidDataException();
            total=n;
            foreach(var row in items)all.Add(Field(row,"f13")+"."+Field(row,"f12"),row);
            if(all.Count>=total)break;
        }
        if(total!=all.Count)throw new InvalidDataException();
        return all.Values.ToList();
    }
    static List<Board> EastBoards(int kind,bool level2,CancellationToken token){
        var filter=kind==1?(level2?"s:3":"s:2"):kind==2?"t:3":"t:1";
        var data=EastPages("m:90+"+filter+"+f:!50",token);
        var boards=new List<Board>();
        foreach(var item in data){
            string id=Field(item,"f12");long seconds;
            if(!Regex.IsMatch(id,"^BK[0-9]+$")||!Int64.TryParse(Field(item,"f124"),out seconds)||seconds<1||seconds>32503680000L)throw new InvalidDataException();
            var stamp=new DateTime(1970,1,1).AddSeconds(seconds).AddHours(8);
            if(Session.Trading(Session.Now,true)&&Math.Abs((Session.Now-stamp).TotalSeconds)>90)throw new InvalidDataException();
            int up=CountOf(Field(item,"f104")),even=CountOf(Field(item,"f106")),down=CountOf(Field(item,"f105"));
            boards.Add(new Board{Id="90."+id,Name=Field(item,"f14"),Direct=Signed(Field(item,"f3")),Amount=Feed.AmountField(Field(item,"f6")),
                Size=up<0||even<0||down<0?-1:up+even+down,Up=up,Lead=Field(item,"f128")});
        }
        if(!boards.Any(b=>b.Direct.HasValue))throw new InvalidDataException();
        return boards;
    }
    static List<Board> Related(string stock,CancellationToken token){
        string code=Feed.Map(stock,2);
        if(code==null||!Regex.IsMatch(code,"^(sh|sz|bj)[0-9]{6}$"))throw new NotSupportedException();
        var obj=Series.Json("https://proxy.finance.qq.com/ifzqgtimg/appstock/app/stockinfo/plateNew?code="+code+"&app=wzq&zdf=1",token);
        if(Field(obj,"code")!="0")throw new InvalidDataException();
        var source=Series.Get(obj,"data");
        var boards=new Dictionary<string,Board>();
        foreach(string field in new[]{"plate","industry","area","concept"}){
            foreach(var item in Series.Get(source,field) as object[]??new object[0]){
                string id="pt"+Field(item,"id");CheckCode(id);
                boards[id]=new Board{Id=id,Kind=field=="area"?"地域":field=="concept"?"概念":"行业",Name=Field(item,"name"),Up=-1,Size=-1,Direct=Signed(Field(item,"zdf"))};
            }
        }
        var quote=Feed.Fetch(boards.Keys.Select(k=>"PT."+k.Substring(2)),2,token,80);
        foreach(var b in boards.Values){
            Quote q;
            if(quote.Items.TryGetValue("PT."+b.Id.Substring(2),out q)&&q.Change.HasValue){b.Direct=q.Change;b.Amount=q.Amount;}
        }
        return boards.Values.ToList();
    }
    internal static Universe Boards(int kind,bool level2,string current,bool tryEast,CancellationToken token){
        var u=new Universe{Origin="腾讯"};
        if(kind==0)u.Boards=Related(current,token);
        else{
            if(tryEast&&kind<=3){
                using(var cut=CancellationTokenSource.CreateLinkedTokenSource(token)){
                    cut.CancelAfter(1600);
                    try{u.Boards=EastBoards(kind,level2,cut.Token);u.Origin="东方财富";}
                    catch(Exception){token.ThrowIfCancellationRequested();u.EastFailed=true;}
                }
            }
            if(u.Boards.Count==0){
                string key=kind==1?(level2?"hy2":"hy"):kind==3?"dy":"gn";
                foreach(var item in Pages("pt/getRank?board_type="+key,token)){
                    string id=Field(item,"code");CheckCode(id);
                    bool style=Field(item,"stock_type")=="BK-GN-FG";
                    if(kind==4&&!style||kind==2&&style)continue;
                    string[] ratio=Field(item,"zgb").Split('/');
                    var b=new Board{Id=id,Name=Field(item,"name"),Direct=Signed(Field(item,"zdf")),
                        Amount=Feed.AmountField(Field(item,"turnover"))*10000m,Lead=Field(Series.Get(item,"lzg"),"name"),
                        Size=ratio.Length==2?CountOf(ratio[1]):-1,Up=ratio.Length==2?CountOf(ratio[0]):-1};
                    u.Boards.Add(b);
                }
                if(u.Boards.Count==0)throw new InvalidDataException();
            }
        }
        u.Checked=DateTime.Now;u.QuoteAt=Session.Now.ToString("yyyy-MM-dd HH:mm:ss");u.Date=u.QuoteAt.Substring(0,10);
        return u;
    }
}
}
