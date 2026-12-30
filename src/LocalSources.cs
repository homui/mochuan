using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace InkBar {
internal sealed partial class SourceSettings {
    public string activeBook="",personalGroup="";
    public List<string> locations=new List<string>();
    // Retain nonstandard locations without writing local account names into the preferences.
    internal IEnumerable<string> SavedBooks(){
        foreach(string token in locations??new List<string>()){
            string path=null;
            try{path=Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(token),null,DataProtectionScope.CurrentUser));}catch{}
            if(LocalProfiles.Local(path))yield return path;
        }
    }
    internal void SelectBook(string file){
        activeBook=Profile(file);
        if(Personal.Is(file))return;
        if(locations==null)locations=new List<string>();
        if(SavedBooks().Contains(file,StringComparer.OrdinalIgnoreCase))return;
        try{
            locations.Insert(0,Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(file),null,DataProtectionScope.CurrentUser)));
            if(locations.Count>12)locations.RemoveRange(12,locations.Count-12);
        }catch(CryptographicException){}
    }
}
internal static class LocalProfiles {
    internal static bool Local(string path){
        try{
            if(String.IsNullOrWhiteSpace(path)||path.Length<3||path[1]!=':'||path[2]!='\\')return false;
            var type=new DriveInfo(Path.GetPathRoot(path)).DriveType;
            return type==DriveType.Fixed||type==DriveType.Removable;
        }catch{return false;}
    }
    static IEnumerable<string> Roots(){
        var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var proc in Process.GetProcessesByName("hexin"))using(proc){
            try{roots.Add(Path.GetDirectoryName(proc.MainModule.FileName));}catch{}
        }
        foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
        foreach(string prefix in new[]{@"SOFTWARE\",@"SOFTWARE\WOW6432Node\"}){
            try{
                using(var app=hive.OpenSubKey(prefix+@"Microsoft\Windows\CurrentVersion\App Paths\hexin.exe")){
                    if(app!=null)roots.Add(Path.GetDirectoryName(Convert.ToString(app.GetValue("")).Trim('"')));
                }
                using(var uninstall=hive.OpenSubKey(prefix+@"Microsoft\Windows\CurrentVersion\Uninstall")){
                    if(uninstall==null)continue;
                    foreach(string name in uninstall.GetSubKeyNames()){
                        try{
                            using(var key=uninstall.OpenSubKey(name)){
                                if(key==null||!Convert.ToString(key.GetValue("DisplayName")).Contains("同花顺"))continue;
                                roots.Add(Convert.ToString(key.GetValue("InstallLocation")).Trim('"'));
                                foreach(string field in new[]{"DisplayIcon","UninstallString"}){
                                    string exe=Convert.ToString(key.GetValue(field)).TrimStart('"').Split('"',',')[0];
                                    if(Local(exe))roots.Add(Path.GetDirectoryName(exe));
                                }
                            }
                        }catch{}
                    }
                }
            }catch{}
        }
        foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady)){
            foreach(var folder in new[]{@"同花顺软件\同花顺","同花顺","同花顺软件",@"ths\同花顺","ths",@"软件\同花顺",@"Program Files (x86)\同花顺",@"Program Files\同花顺",@"Program Files (x86)\同花顺软件\同花顺",@"Program Files\同花顺软件\同花顺"})
                roots.Add(Path.Combine(drive.Name,folder));
        }
        foreach(string baseDir in new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)})
            foreach(string folder in new[]{"同花顺",@"同花顺软件\同花顺",@"Programs\同花顺",@"VirtualStore\Program Files (x86)\同花顺","Hexin","THS"})roots.Add(Path.Combine(baseDir,folder));
        return roots.Where(Local).Where(Directory.Exists);
    }
    internal static List<string> InFolder(string folder){
        var hits=new List<string>();
        if(!Local(folder)||!Directory.Exists(folder))return hits;
        var root=new DirectoryInfo(folder);
        if(root.Name.Equals(TongHua.Blocks,StringComparison.OrdinalIgnoreCase)&&root.Parent!=null)root=root.Parent;
        if(root.Name=="同花顺方案"&&root.Parent!=null&&TongHua.Present(root.Parent.FullName))root=root.Parent;
        if(root.Parent==null)return hits;
        string dir=root.FullName;
        if(File.Exists(Path.Combine(dir,TongHua.DefaultList))||Directory.Exists(Path.Combine(dir,TongHua.Blocks)))hits.Add(dir);
        if(hits.Count==0||File.Exists(Path.Combine(dir,"hexin.exe"))){
            try{
                foreach(var child in root.GetDirectories()){
                    if(child.Name=="同花顺方案"||child.Name=="BlockUpdate"||(child.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                    if(TongHua.Present(child.FullName))hits.Add(child.FullName);
                }
            }catch(UnauthorizedAccessException){}catch(IOException){}
        }
        if(hits.Any(p=>!String.Equals(Path.GetFileName(p),"system",StringComparison.OrdinalIgnoreCase)))
            hits.RemoveAll(p=>String.Equals(Path.GetFileName(p),"system",StringComparison.OrdinalIgnoreCase));
        if(hits.Count==0&&File.Exists(TongHua.Ini(dir)))hits.Add(dir);
        return hits;
    }
    internal static List<string> Discover(IEnumerable<string> saved){
        var paths=Book.Profiles();
        foreach(string dir in Roots()){
            try{paths.AddRange(InFolder(dir));}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        paths.AddRange(saved.Where(TongHua.Present));
        return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
internal sealed partial class Sheet {
    bool switchingBook;
    internal Func<IEnumerable<string>,List<string>> discoverBooks=LocalProfiles.Discover;
    string LocalName{get{return book==null?"选择自选库":TongHua.Client(book.FilePath);}}
    void LibraryMenu(ToolStripItemCollection items){
        var db=new ToolStripMenuItem("自选来源    "+LocalName);
        LibraryItems(db.DropDownItems);items.Add(db);
    }
    void LibraryItems(ToolStripItemCollection items){
        items.Add(Item("我的自选    手动管理",delegate{ChooseProfile(MyPath);},IsMine));
        items.Add(new ToolStripSeparator());
        foreach(bool east in new[]{true,false}){
            var found=profiles.Where(f=>TongHua.IsEast(f)==east).ToList();
            string client=east?"东方财富":"同花顺";
            if(found.Count==0)items.Add(new ToolStripMenuItem(client+"    未检测到"){Enabled=false});
            for(int j=0;j<found.Count;j++){
                string file=found[j],id=east?Directory.GetParent(file).Name:Path.GetFileName(file);
                string label=client+(found.Count>1?"    用户 "+(j+1)+"   ·   ***"+id.Substring(Math.Max(0,id.Length-3)):"");
                items.Add(Item(label,delegate{ChooseProfile(file);},String.Equals(DbPath,file,StringComparison.OrdinalIgnoreCase)));
            }
        }
        items.Add(new ToolStripSeparator());
        items.Add(Item("选择同花顺目录…",ChooseFolder));
        items.Add(Item("选择本机自选文件…",ChooseDb));
        items.Add(Item("重新检测自选来源",Rescan));
    }
    void ProfilesPopup(){
        ClearItems(popup);LibraryItems(popup.Items);
        popup.Show(this,new System.Drawing.Point(P(185),P(pref.mini?33:38)));
    }
    async void Rescan(){
        var saved=feeds.SavedBooks().ToList();int v=localGeneration;
        List<string> found;
        try{found=await Task.Run(()=>LocalProfiles.Discover(saved));}
        catch{if(!closing)Flash("检测失败，可手动选择目录");return;}
        if(closing||v!=localGeneration)return;
        profiles=found;Flash(found.Any(f=>!TongHua.IsEast(f))?"已检测到同花顺":"未找到同花顺，可手动选择");
        if(Visible&& !demo)ProfilesPopup();
    }
    void ChooseFolder(){
        using(var dialog=new FolderBrowserDialog{Description="选择同花顺安装目录、个人目录或 custom_block 文件夹",ShowNewFolderButton=false}){
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            List<string> found;
            try{found=LocalProfiles.InFolder(dialog.SelectedPath);}
            catch{Flash("目录无法读取，请检查路径");return;}
            if(found.Count==0){Flash("未找到同花顺自选文件");return;}
            profiles=profiles.Concat(found).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if(found.Count==1)ChooseProfile(found[0]);else ProfilesPopup();
        }
    }
    void ChooseDb(){
        using(var dialog=new OpenFileDialog{Title="选择东方财富或同花顺的本机自选文件",Filter="自选文件|self_stock.db;SelfStockInfo.json;StockBlock.ini|同花顺|SelfStockInfo.json;StockBlock.ini|东方财富|self_stock.db",CheckFileExists=true,RestoreDirectory=true}){
            if(dialog.ShowDialog(this)!=DialogResult.OK||!LocalProfiles.Local(dialog.FileName))return;
            if(TongHua.IsEast(dialog.FileName)){ChooseProfile(dialog.FileName);return;}
            if(!new[]{TongHua.DefaultList,TongHua.Legacy}.Contains(Path.GetFileName(dialog.FileName),StringComparer.OrdinalIgnoreCase))return;
            string dir=Path.GetDirectoryName(dialog.FileName);
            if(Path.GetFileName(dir)=="同花顺方案")dir=Directory.GetParent(dir).FullName;
            ChooseProfile(dir);
        }
    }
    internal async void ChooseProfile(string file){
        if(!LocalProfiles.Local(file)||closing||switchingBook)return;
        if(String.Equals(DbPath,file,StringComparison.OrdinalIgnoreCase)){feeds.SelectBook(file);SaveSources();Sync();return;}
        switchingBook=true;
        int v=++localGeneration;Flash("正在读取"+TongHua.Client(file)+"…");
        try{
            var next=await Task.Run(()=>Book.Load(file));
            if(closing||localGeneration!=v)return;
            EndData();StopNet(true);auctionBook.Clear();
            if(!Personal.Is(file)&&!profiles.Contains(file,StringComparer.OrdinalIgnoreCase))profiles.Add(file);
            selectedId="";marked.Clear();onlyMarked=false;viewGroup=null;first=group=tabFirst=0;sort=-1;
            sourceFile=file;book=next;group=tabFirst=StartingGroup(next);localError="";provider=0;
            if(IsMine&&pref.mini&&Active.Rows.Count==0){pref.mini=false;FitSheet();}
            feeds.SelectBook(file);SaveSources();RestoreProvider();
            search.Clear();if(search.Visible)Find(false);ResetRotation();Refilter();
            nextOnline=0;nextLocal=clock.ElapsedMilliseconds+15000;
            Flash(LocalName+"   ·   "+book.Groups.Count+" 个分组");
            if(!demo&&Visible&&provider!=0)Online();
        }catch(Exception){
            if(closing||localGeneration!=v)return;
            string msg=Personal.Is(file)?"我的自选读取失败，请检查 watchlist.json":TongHua.Client(file)+"自选读取失败，请检查目录";
            if(book==null)localError=msg;
            Flash(msg);
        }finally{switchingBook=false;}
    }
}
}
