using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace InkBar {
internal static class Personal {
    internal const string FileName="watchlist.json";
    internal static bool Is(string file){return String.Equals(Path.GetFileName(file),FileName,StringComparison.OrdinalIgnoreCase);}
    sealed class Record {public string id{get;set;} public string name{get;set;}}
    sealed class Section {public string key{get;set;} public string title{get;set;} public List<Record> rows{get;set;}}
    sealed class Data {public int version{get;set;} public List<Section> groups{get;set;}}
    static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=16777216};}
    internal static bool CanAdd(string id){
        return id!=null&&Regex.IsMatch(id,@"\A(?:[01]\.[0-9]{6}|116\.[0-9]{5}|10[567]\.[A-Za-z0-9._\-]{1,32})\z");
    }
    internal static Stock Entry(string id,string name,int index){
        if(!CanAdd(id)||name==null||name.Length>40||name.Any(Char.IsControl))throw new InvalidDataException();
        return new Stock(id,index){Name=name.Trim(),Initials=OnlineMarket.Initials(name)};
    }
    internal static string GroupError(Book b,string value,Group editing){
        if(String.IsNullOrWhiteSpace(value))return "请输入分组名称";
        if(value.Length>24||value.Any(Char.IsControl))return "分组名最多 24 个字符，不能包含换行";
        if(b.Groups.Any(g=>g!=editing&&String.Equals(g.Title,value.Trim(),StringComparison.OrdinalIgnoreCase)))return "已有同名分组，请换个名称";
        return null;
    }
    internal static Book Load(string path){
        if(!Is(path))throw new InvalidDataException();
        var b=new Book{FilePath=path,Stamp=Book.Age(path)};
        if(!File.Exists(path)){
            b.Groups.Add(new Group{Key="default",Title="自选股"});return b;
        }
        try{
            if(new FileInfo(path).Length>33554432)throw new InvalidDataException();
            var data=Serializer().Deserialize<Data>(File.ReadAllText(path,Encoding.UTF8));
            if(data.version!=1||data.groups.Count==0)throw new InvalidDataException();
            var keys=new HashSet<string>();
            foreach(var s in data.groups){
                if(String.IsNullOrWhiteSpace(s.key)||!keys.Add(s.key)||GroupError(b,s.title,null)!=null)throw new InvalidDataException();
                var g=new Group{Key=s.key,Title=s.title.Trim()};
                var ids=new HashSet<string>();
                foreach(var row in s.rows){
                    if(!ids.Add(row.id))throw new InvalidDataException();
                    g.Rows.Add(Entry(row.id,row.name,g.Rows.Count));
                }
                b.Groups.Add(g);
            }
            return b;
        }catch(Exception e){throw new IOException("我的自选读取失败，请检查 watchlist.json 和备份",e);}
    }
    internal static void Save(Book b,string path){
        if(!Is(path)||b.FilePath!=path||b.Groups.Count==0)throw new InvalidDataException();
        var data=new Data{version=1,groups=b.Groups.Select(g=>new Section{key=g.Key,title=g.Title,
            rows=g.Rows.Select(r=>new Record{id=r.Id,name=r.Name}).ToList()}).ToList()};
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        try{
            File.WriteAllText(tmp,Serializer().Serialize(data),new UTF8Encoding(false));
            if(Book.Age(path)!=b.Stamp)throw new IOException("文件已被其他程序修改，请取消后重新打开");
            if(File.Exists(path))File.Replace(tmp,path,path+".bak");else File.Move(tmp,path);
            b.Stamp=Book.Age(path);
            foreach(var g in b.Groups)for(int i=0;i<g.Rows.Count;i++)g.Rows[i].Index=i;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static readonly Lazy<List<Stock>> Index=new Lazy<List<Stock>>(delegate{
        var rows=new List<Stock>();
        using(var reader=new StreamReader(typeof(Personal).Assembly.GetManifestResourceStream("InkBar.AShares"),Encoding.UTF8)){
            string line;
            while((line=reader.ReadLine())!=null){
                var pair=line.Split('\t');rows.Add(Entry(pair[0],pair[1],rows.Count));
            }
        }
        return rows;
    });
    internal static List<Stock> Search(string term,List<Stock> live){
        string q=term.Trim();
        if(q=="")return new List<Stock>();
        var catalog=live!=null&&live.Count>0?live:Index.Value;
        var matches=catalog.Where(s=>s.Code.Contains(q)||s.Name.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||
            (s.Initials??"").IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).Take(80).ToList();
        if(matches.Count!=0)return matches;
        var m=Regex.Match(q,@"^(sh|sz|bj)?([0-9]{6})(?:\s+(.{1,40}))?$",RegexOptions.IgnoreCase);
        if(!m.Success||m.Groups[3].Value.Any(Char.IsControl))return matches;
        string code=m.Groups[2].Value,exchange=m.Groups[1].Value.ToLowerInvariant(),name=m.Groups[3].Value;
        bool sh=exchange!=""?exchange=="sh":("569".Contains(code[0])&&!code.StartsWith("92"));
        string id=(sh?"1.":"0.")+code;
        var known=catalog.FirstOrDefault(s=>s.Id==id)??Index.Value.FirstOrDefault(s=>s.Id==id);
        matches.Add(known??Entry(id,name,0));return matches;
    }
}
internal sealed partial class Sheet {
    internal string MyPath{get{return Path.Combine(Path.GetDirectoryName(feedsFile??SourceSettings.DefaultPath),Personal.FileName);}}
    internal bool IsMine{get{return Personal.Is(DbPath);}}
    internal string DefaultBook(List<string> found){
        if(found.Count==0)return MyPath;
        if(!String.IsNullOrEmpty(feeds.activeBook)&&feeds.Preferred(new List<string>{MyPath})!=null)return MyPath;
        return feeds.Preferred(found);
    }
    internal int StartingGroup(Book b){
        return Personal.Is(b.FilePath)?Math.Max(0,b.Groups.FindIndex(g=>g.Key==feeds.personalGroup)):0;
    }
    ManualEditor editor;
    internal void UsePersonal(Book next,int index){
        if(next.FilePath!=MyPath)throw new InvalidOperationException();
        bool same=IsMine&&Active!=null&&Active.Key==next.Groups[index].Key;
        StopNet(true);book=next;sourceFile=MyPath;group=tabFirst=index;localError="";
        if(!same){first=0;selectedId="";marked.Clear();sort=-1;}
        marked.IntersectWith(Active.Rows.Select(r=>r.Id));onlyMarked=false;
        if(search.Visible)Find(false);
        feeds.personalGroup=Active.Key;feeds.SelectBook(MyPath);SaveSources();ResetRotation();Refilter();
        nextOnline=0;nextLocal=clock.ElapsedMilliseconds+15000;
        Flash("已保存   ·   "+Active.Title+"   "+Active.Rows.Count+" 项");
    }
    void Manage(bool create){
        if(!IsMine||editor!=null||switchingBook||closing)return;
        localGeneration++;
        try{
            var draft=Personal.Load(MyPath);
            int i=Math.Max(0,draft.Groups.FindIndex(g=>g.Key==Active.Key));
            using(editor=new ManualEditor(this,draft,i,create)){
                if(editor.ShowDialog(this)==DialogResult.OK)UsePersonal(draft,editor.SelectedGroup);
            }
        }catch(Exception){Flash("无法打开我的自选，请检查本机自选文件");}
        finally{editor=null;ResetRotation();}
    }
}
}
