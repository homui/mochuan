using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace InkBar {
internal static class TongHua {
    internal const string DefaultList="SelfStockInfo.json", Blocks="custom_block", Legacy="StockBlock.ini";
    static readonly Encoding Utf8=new UTF8Encoding(false,true), Chinese=Encoding.GetEncoding(936);
    internal static bool IsEast(string path){return !String.IsNullOrEmpty(path)&&String.Equals(Path.GetFileName(path),"self_stock.db",StringComparison.OrdinalIgnoreCase);}
    internal static string Client(string file){return Personal.Is(file)?"我的自选":IsEast(file)?"东方财富":"同花顺";}
    internal static string Ini(string dir){
        var direct=Path.Combine(dir,Legacy);
        return File.Exists(direct)?direct:Path.Combine(dir,"同花顺方案",Legacy);
    }
    internal static bool Present(string file){
        if(String.IsNullOrEmpty(file))return false;
        if(Personal.Is(file))return true;
        if(IsEast(file))return File.Exists(file);
        return Directory.Exists(file)&&(File.Exists(Path.Combine(file,DefaultList))||File.Exists(Ini(file))||Directory.Exists(Path.Combine(file,Blocks)));
    }
    static IEnumerable<string> Files(string dir){
        string list=Path.Combine(dir,DefaultList),ini=Ini(dir),blocks=Path.Combine(dir,Blocks);
        if(File.Exists(list))yield return list;
        if(File.Exists(ini))yield return ini;
        if(Directory.Exists(blocks))foreach(var path in Directory.GetFiles(blocks).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase))
            if(Regex.IsMatch(Path.GetFileName(path),@"^\d{1,9}$"))yield return path;
    }
    internal static long Stamp(string dir){
        long stamp=17;
        foreach(string path in Files(dir)){
            var info=new FileInfo(path);
            unchecked{stamp=stamp*31+path.GetHashCode();stamp=stamp*31+info.LastWriteTimeUtc.Ticks;stamp=stamp*31+info.Length;}
        }
        return stamp;
    }
    static string Decode(byte[] b){
        if(b.Length>=2&&b[0]==255&&b[1]==254)return Encoding.Unicode.GetString(b,2,b.Length-2);
        try{return Utf8.GetString(b).TrimStart('\ufeff');}catch(DecoderFallbackException){return Chinese.GetString(b);}
    }
    static string Read(string path){
        using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(input.Length>32000000||input.Length==0)throw new InvalidDataException();
            using(var reader=new BinaryReader(input))return Decode(reader.ReadBytes((int)input.Length)).TrimEnd('\0');
        }
    }
    static object Json(string path){
        return new JavaScriptSerializer{MaxJsonLength=32000000,RecursionLimit=32}.DeserializeObject(Read(path));
    }
    static string Field(object obj,params string[] fields){
        foreach(var key in fields){
            object value=Series.Get(obj,key);
            if(value!=null)return Convert.ToString(value,CultureInfo.InvariantCulture).Trim();
        }
        return "";
    }
    static string Title(string raw){
        if(raw.Length<4||raw.Length%4!=0||raw.Length>1024||!Regex.IsMatch(raw,@"^[a-zA-Z0-9+/]+=*$"))return raw;
        try{
            var bytes=Convert.FromBase64String(raw);
            var title=Decode(bytes).TrimEnd('\0').Trim();
            if(title.Length>0&&!title.Contains("\ufffd")&&!title.Any(Char.IsControl)&&
              (raw.EndsWith("=")||title.Any(c=>c>127)||Regex.IsMatch(title,@"^[a-zA-Z0-9_ -]+$")))return title;
        }catch(FormatException){}
        return raw;
    }
    static string Key(string hex){
        int id;
        if(!Int32.TryParse(hex.Trim(),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out id)||id<=0)return "";
        return id.ToString(CultureInfo.InvariantCulture);
    }
    // Keep unmapped markets visible locally without querying an unrelated security.
    internal static string Symbol(string code,string market){
        code=code.Trim().ToUpperInvariant();market=market.Trim().ToUpperInvariant();
        if(!Regex.IsMatch(code,@"^[A-Z0-9._-]{1,24}$"))return null;
        if((market=="HK"||market=="176"||market=="177"||market=="港股")&&Regex.IsMatch(code,@"^\d{1,5}$"))return "116."+code.PadLeft(5,'0');
        if(Regex.IsMatch(code,@"^\d{1,6}$")){
            code=code.PadLeft(6,'0');
            if(market=="20"||market=="36"){
                if(code.StartsWith("15")||code.StartsWith("16"))return "0."+code;
                if(code.StartsWith("5"))return "1."+code;
            }
            if(market=="35"&&code.StartsWith("11"))return "1."+code;
            switch(market){
                case "SH":case "17":case "18":case "19":case "20":case "21":case "22":case "16":
                    return "1."+code;
                case "SZ":case "BJ":case "32":case "33":case "34":case "35":case "36":case "37":case "38":
                case "87":case "151":case "144":return "0."+code;
                case "":
                    if(Regex.IsMatch(code,@"^(60|68|50|51|52|56|58|11|90)"))return "1."+code;
                    if(Regex.IsMatch(code,@"^(00|30|39|15|16|12|92|83|87|43)"))return "0."+code;
                    break;
            }
        }
        return "THS"+(Regex.IsMatch(market,@"^\d{1,6}$")?market:"")+"."+code;
    }
    static void Add(Group g,HashSet<string> seen,string code,string market,string name=""){
        if(String.IsNullOrWhiteSpace(code))return;
        string id=Symbol(code,market);
        if(id==null||!seen.Add(id))return;
        g.Rows.Add(new Stock(id,g.Rows.Count){Name=String.IsNullOrWhiteSpace(name)?null:name});
    }
    static Group Self(string path){
        var root=Json(path);
        var rows=root as object[]??Series.Get(root,"data") as object[]??Series.Get(root,"list") as object[];
        if(rows==null)throw new InvalidDataException();
        var g=new Group{Key="ths:self",Title="自选股"};
        var seen=new HashSet<string>();
        foreach(var item in rows)Add(g,seen,Field(item,"C","code","c"),Field(item,"M","market","m"),Field(item,"name","Name","stockName","N"));
        if(rows.Length!=0&&g.Rows.Count==0)throw new InvalidDataException();
        return g;
    }
    static Group Context(string id,string name,string raw){
        var g=new Group{Key="ths:"+id,Title=name};
        var seen=new HashSet<string>();
        if(String.IsNullOrWhiteSpace(raw)||raw.Trim(' ',',','|').Length==0)return g;
        if(raw.Contains(":")){
            foreach(string part in raw.Split(new[]{',',';','|'},StringSplitOptions.RemoveEmptyEntries)){
                string[] f=part.Split(':');
                if(f.Length==2)Add(g,seen,f[1],f[0]);
            }
        }else{
            var halves=raw.TrimEnd(',').Split(',');
            string[] codes=halves[0].TrimEnd('|').Split('|');
            string[] markets=halves.Length>1?halves[1].TrimEnd('|').Split('|'):new string[0];
            if(halves.Length>2||markets.Length>0&&codes.Length!=markets.Length)throw new InvalidDataException();
            for(int i=0;i<codes.Length;i++)Add(g,seen,codes[i],markets.Length==0?"":markets[i]);
        }
        if(g.Rows.Count==0)throw new InvalidDataException();
        return g;
    }
    static void ReadIni(string path,Dictionary<string,string> names,Dictionary<string,string> contents,List<string> order){
        string section="";
        using(var lines=new StringReader(Read(path))){
            string line;
            while((line=lines.ReadLine())!=null){
                line=line.Trim();if(line.StartsWith("[")){section=line.ToUpperInvariant();continue;}
                int eq=line.IndexOf('=');if(eq<1)continue;
                string key=Key(line.Substring(0,eq)),value=line.Substring(eq+1).Trim();
                if(key=="")continue;
                if(section=="[BLOCK_NAME_MAP_TABLE]"&&value!=""){if(!names.ContainsKey(key))order.Add(key);names[key]=value;}
                if(section=="[BLOCK_STOCK_CONTEXT]")contents[key]=value;
            }
        }
    }
    internal static Book Load(string dir){
        var result=new Book{FilePath=dir,Stamp=Stamp(dir)};
        var names=new Dictionary<string,string>();var contents=new Dictionary<string,string>();
        var iniOrder=new List<string>();var order=new List<string>();var groups=new Dictionary<string,Group>();
        string ini=Ini(dir),list=Path.Combine(dir,DefaultList),blocks=Path.Combine(dir,Blocks);
        Group self=File.Exists(list)?Self(list):null;
        if(File.Exists(ini)&&new FileInfo(ini).Length>0)ReadIni(ini,names,contents,iniOrder);
        bool modern=false;
        if(Directory.Exists(blocks)){
            foreach(string path in Files(dir)){
                string id=Path.GetFileName(path);
                if(!Regex.IsMatch(id,@"^\d+$"))continue;
                object data=Json(path);
                if(id=="0"){
                    order.AddRange(Field(data,"sortstr").Split(',').Select(Key).Where(k=>k!=""));
                    continue;
                }
                if(Series.Get(data,"context")==null&&Field(data,"ln")=="")continue;
                string name=Title(Field(data,"ln","name"));
                if(name==""&&!names.TryGetValue(id,out name))name="分组 "+id;
                modern=true;
                groups[id]=Context(id,name,Field(data,"context"));
            }
        }
        // Old INI snapshots can also contain thousands of system sectors. Use the
        // account's custom files first, falling back to its legacy group list.
        foreach(string key in iniOrder){
            string raw;
            if(groups.ContainsKey(key)||!contents.TryGetValue(key,out raw))continue;
            if(!order.Contains(key)&&names[key]!="自选股"&&(modern||Int32.Parse(key)>=4096))continue;
            groups[key]=Context(key,names[key],raw);
        }
        var byId=groups.Keys.OrderBy(k=>Int32.Parse(k)).ToList();
        foreach(string id in order.Concat(iniOrder).Concat(byId).Distinct()){
            Group g;if(!groups.TryGetValue(id,out g))continue;
            if(g.Title=="自选股"){if(self==null)self=g;continue;}
            result.Groups.Add(g);
        }
        if(self!=null)result.Groups.Insert(0,self);
        if(result.Groups.Count==0||result.Stamp!=Stamp(dir))throw new IOException("同花顺自选未就绪，请同步后按 F5");
        var firstNames=result.Groups.SelectMany(g=>g.Rows).Where(s=>s.Name!=null).GroupBy(s=>s.Id).ToDictionary(g=>g.Key,g=>g.First().Name);
        foreach(var root in Book.DataDirectories()){
            if(!result.Groups.Any(g=>g.Rows.Any(s=>s.Name==null)))break;
            result.Names(root);
        }
        foreach(var s in result.Groups.SelectMany(g=>g.Rows)){
            string name;if(firstNames.TryGetValue(s.Id,out name))s.Name=name;
            if(s.Initials==""&&!String.IsNullOrEmpty(s.Name))s.Initials=OnlineMarket.Initials(s.Name);
        }
        return result;
    }
}
}
