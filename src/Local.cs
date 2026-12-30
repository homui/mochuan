using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace InkBar {
internal sealed class Stock {
    internal string Id,Name,Code,Initials="";
    internal int Index;
    string lastName,spelling;
    internal string Spelling(string label){
        if(String.IsNullOrEmpty(label)||label=="名称待查")return "";
        if(lastName!=label){lastName=label;spelling=StockSpelling.Get(label);}
        return spelling;
    }
    internal bool Matches(string term,string label){
        if(Code.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||(label??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||
           (Initials??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||Spelling(label).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)return true;
        string key=Feed.Map(Id,2);
        return key!=null&&(key.Equals(term,StringComparison.OrdinalIgnoreCase)||(Code+"."+key.Substring(0,2)).Equals(term,StringComparison.OrdinalIgnoreCase));
    }
    internal Stock(string id,int n){
        Id=id;Code=id.Substring(id.IndexOf('.')+1);Index=n;
    }
}
internal sealed class Group {
    internal string Title,Key;
    internal List<Stock> Rows=new List<Stock>();
}
internal sealed class Book {
    internal string FilePath;
    internal long Stamp;
    internal List<Group> Groups=new List<Group>();
    internal static long Age(string file){
        if(Personal.Is(file))return File.GetLastWriteTimeUtc(file).Ticks;
        if(!TongHua.IsEast(file))return TongHua.Stamp(file);
        return File.GetLastWriteTimeUtc(file).Ticks ^ File.GetLastWriteTimeUtc(file+"-wal").Ticks;
    }
    static List<string> Roots(){
        var roots=new List<string>();
        foreach(var proc in Process.GetProcessesByName("mainfree"))using(proc){
            try{roots.Add(Path.GetDirectoryName(proc.MainModule.FileName));}catch{}
        }
        roots.Add(@"C:\eastmoney\dfcf");
        foreach(string branch in new[]{@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\",@"HKEY_LOCAL_MACHINE\SOFTWARE\",@"HKEY_CURRENT_USER\SOFTWARE\"}){
            try{
                string full=branch+@"Microsoft\Windows\CurrentVersion\Uninstall";
                var hive=branch.Contains("CURRENT_USER")?Registry.CurrentUser:Registry.LocalMachine;
                using(var parent=hive.OpenSubKey(full.Substring(full.IndexOf('\\')+1))){
                    if(parent==null)continue;
                    foreach(string name in parent.GetSubKeyNames()){
                        if(name.IndexOf("Eastmoney",StringComparison.OrdinalIgnoreCase)<0 && !name.Contains("东方财富"))continue;
                        using(var key=parent.OpenSubKey(name)){
                            var icon=(key.GetValue("DisplayIcon","") as string).Split(',')[0].Trim('"');
                            if(String.Equals(Path.GetFileName(icon),"mainfree.exe",StringComparison.OrdinalIgnoreCase))roots.Add(Path.GetDirectoryName(icon));
                        }
                    }
                }
            }catch{}
        }
        return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    internal static IEnumerable<string> DataDirectories(){
        return Roots().Select(root=>Path.Combine(root,"data")).Where(Directory.Exists);
    }
    internal static List<string> Profiles(){
        var paths=new List<string>();
        foreach(string root in Roots()){
            try{
                string where=Path.Combine(root,@"config\User");
                if(!Directory.Exists(where))continue;
                foreach(string dir in Directory.GetDirectories(where)){
                    string f=Path.Combine(dir,"self_stock.db");
                    if(File.Exists(f))paths.Add(f);
                }
            }catch{}
        }
        return paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(f=>File.GetLastWriteTimeUtc(f)).ToList();
    }
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] name,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare_v2(IntPtr db,byte[] query,int n,out IntPtr stmt,IntPtr tail);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr stmt);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text16(IntPtr stmt,int column);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    static string Field(IntPtr stmt,int col){return Marshal.PtrToStringUni(sqlite3_column_text16(stmt,col))??"";}
    internal static readonly Regex Valid=new Regex(@"^[0-9]{1,5}\.[A-Za-z0-9._\-]{1,32}$",RegexOptions.CultureInvariant);
    internal static Book Load(string file){
        if(Personal.Is(file))return Personal.Load(file);
        if(!TongHua.IsEast(file))return TongHua.Load(file);
        if(!File.Exists(file))throw new IOException("自选文件不存在");
        var book=new Book{FilePath=file,Stamp=Age(file)};
        IntPtr db=IntPtr.Zero,stmt=IntPtr.Zero;
        try{
            if(sqlite3_open_v2(Encoding.UTF8.GetBytes(file+"\0"),out db,1,IntPtr.Zero)!=0)throw new IOException("无法只读打开自选文件");
            sqlite3_busy_timeout(db,700);
            const string sql="SELECT group_name, group_id, stock_code_arr FROM selfstock WHERE group_type=0 ORDER BY rowid";
            if(sqlite3_prepare_v2(db,Encoding.UTF8.GetBytes(sql+"\0"),-1,out stmt,IntPtr.Zero)!=0)throw new IOException("不支持当前自选文件格式");
            int rc;
            while((rc=sqlite3_step(stmt))==100){
                string title=Field(stmt,0);
                var g=new Group{Title=String.IsNullOrWhiteSpace(title)?"未命名":title,Key=Field(stmt,1)};
                if(String.IsNullOrEmpty(g.Key))g.Key="title:"+g.Title;
                foreach(string token in Field(stmt,2).Split(',')){
                    string id=token.Trim();
                    if(id.Length>0 && id.IndexOf('.')>0)g.Rows.Add(new Stock(id,g.Rows.Count));
                }
                if(title=="自选股")book.Groups.Insert(0,g);else book.Groups.Add(g);
            }
            if(rc!=101)throw new IOException("自选文件正在同步");
        }finally{
            if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);
            if(db!=IntPtr.Zero)sqlite3_close(db);
        }
        if(book.Groups.Count==0)throw new IOException("没有找到自选分组");
        var root=Directory.GetParent(file).Parent.Parent.Parent.FullName;
        book.Names(Path.Combine(root,"data"));
        return book;
    }
    static byte[] Bytes(string file){
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(stream.Length>32000000)throw new InvalidDataException();
            using(var r=new BinaryReader(stream))return r.ReadBytes((int)stream.Length);
        }
    }
    static string Part(byte[] b,int start,int max,Encoding enc){
        int end=start;while(end<start+max&&b[end]!=0)end++;
        return enc.GetString(b,start,end-start).Trim();
    }
    internal void Names(string root){
        var rows=Groups.SelectMany(g=>g.Rows).ToLookup(s=>s.Id,StringComparer.OrdinalIgnoreCase);
        var all=new HashSet<string>(rows.Select(g=>g.Key),StringComparer.OrdinalIgnoreCase);
        Encoding cn=Encoding.GetEncoding(936);
        foreach(string market in all.Where(id=>Valid.IsMatch(id)).Select(id=>id.Split('.')[0]).Distinct()){
            foreach(string ver in new[]{"11","10"}){
                try{
                    var f=Path.Combine(root,"StkQuoteListNsl","StkQuoteList_V"+ver+"_"+market+".dat");
                    if(!File.Exists(f))continue;
                    byte[] b=Bytes(f);
                    if(b.Length<22||BitConverter.ToUInt16(b,0).ToString()!=market||BitConverter.ToInt32(b,10)*109L+22!=b.Length)continue;
                    for(int i=41;i<b.Length;i+=109){
                        string key=market+"."+Part(b,i,16,Encoding.ASCII);
                        bool exact=all.Contains(key);
                        bool provisional=market=="105"&&all.Contains(key+"V");
                        if(!exact&&!provisional)continue;
                        string n=Part(b,i+16,64,cn);
                        if(n.Length>0&&exact)foreach(var s in rows[key])s.Name=n;
                        if(n.Length>0&&provisional)foreach(var s in rows[key+"V"])if(s.Name==null)s.Name=n+"（参考名）";
                    }
                    break;
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        foreach(var item in Groups.SelectMany(g=>g.Rows)){
            if(item.Name!=null)continue;
            if(item.Id=="122.XAU")item.Name="伦敦金现";
            if(Regex.IsMatch(item.Id,@"^113\.(au|ag)\d{4}$"))
                item.Name=(item.Code.StartsWith("ag")?"沪银":"沪金")+item.Code.Substring(2);
        }
        try{
            using(var stream=new FileStream(Path.Combine(root,"Stock_JianPin.dat"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(stream,cn)){
                string line;
                while((line=reader.ReadLine())!=null){
                    int a=line.IndexOf(','),b=line.IndexOf(',',a+1);
                    if(a<1||b<a+2)continue;
                    string key=line.Substring(0,a)+"."+line.Substring(a+1,b-a-1);
                    if(!all.Contains(key))continue;
                    int c=line.IndexOf(',',b+1);if(c<=b+1)continue;
                    foreach(var s in rows[key])s.Initials=line.Substring(b+1,c-b-1);
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
}

