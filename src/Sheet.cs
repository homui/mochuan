using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace InkBar {
public sealed class Prefs {
    public bool fast=true,white=true,top=true,mini=false,codeOnly=false,grid=true,office=false,stockInitials=false; public int version=0;
    public int slots=1,rows=8,percent=100,alpha=100,seconds=15,rotate=0;
    public int x=int.MinValue,y=int.MinValue;
    static string FileName{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"InkBar","display.json");}}
    internal static Prefs Load(){
        try{
            var p=new JavaScriptSerializer().Deserialize<Prefs>(File.ReadAllText(FileName));
            if(p.slots>=1&&p.slots<=4&&p.rows>=2&&p.rows<=20&&p.alpha>=40&&p.alpha<=100&&p.percent>=75&&p.percent<=150&&p.seconds>=10&&p.seconds<=300&&p.rotate>=0&&p.rotate<=60)return p;
        }catch{}
        return new Prefs();
    }
    internal void Save(){
        try{Directory.CreateDirectory(Path.GetDirectoryName(FileName));File.WriteAllText(FileName,new JavaScriptSerializer().Serialize(this));}catch{}
    }
}
internal sealed partial class Sheet:Form {
    [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
    readonly NotifyIcon tray=new NotifyIcon();
    readonly ContextMenuStrip menu=new ContextMenuStrip(),popup=new ContextMenuStrip();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly TextBox search=new TextBox();
    readonly ToolTip tips=new ToolTip{InitialDelay=480,ReshowDelay=150,AutoPopDelay=7000,ShowAlways=true};
    internal Prefs pref;
    internal Book book;
    internal int group,first,sort=-1,provider;
    int tabFirst;
    bool desc,hot,compactHot,closing,reading,selecting,dragging,initialized;
    bool onlineBusy,forceAfterRead,slowing;
    int generation,localGeneration;
    string sourceFile,issue="",hint="",localError="";
    internal DateTime fetched;
    long nextLocal,nextOnline,nextMirror,nextRotate,tipUntil;
    CancellationTokenSource request;
    internal Result quotes=new Result();
    internal List<Stock> view=new List<Stock>();
    Group viewGroup;
    List<string> profiles=new List<string>();
    Source source;
    Rectangle crop;
    Bitmap mirror;
    Picker picker;
    string mirrorStatus;
    bool mirroring,capturing;
    long mirrorStart;
    double mirrorZoom=1;
    int mirrorDelay=1500,mirrorEpoch;
    Point anchor,atDown;
    string pressed="", selectedId="";
    readonly HashSet<string> marked=new HashSet<string>();
    bool onlyMarked;
    Point pointer=new Point(-1,-1);
    internal float dpi;
    internal bool demo;
    int P(double n){return (int)Math.Round(dpi*n);}
    int N{get{return pref.mini?pref.slots:pref.rows;}}
    Group Active{get{return book==null||book.Groups.Count==0?null:book.Groups[group];}}
    string ProviderName{get{return provider==1?"东方财富":provider==2?"腾讯行情":"仅本机";}}
    internal Sheet(bool test=false){
        demo=test;LoadSources(test?null:SourceSettings.DefaultPath);pref=test?new Prefs():Prefs.Load();pref.codeOnly=false;if(pref.version<3)pref.office=false;pref.version=3;
        Text="墨窗";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;DoubleBuffered=true;KeyPreview=true;
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
        SetStyle(ControlStyles.StandardDoubleClick,true);
        TopMost=pref.top;Opacity=pref.alpha/100.0;
        search.BorderStyle=BorderStyle.None;search.Visible=false;search.MaxLength=64;
        search.TextChanged+=delegate{first=0;Refilter();};
        Controls.Add(search);SearchHint.Bind(search,delegate{return "本组名称 / 代码";});
        using(var g=CreateGraphics())dpi=test?1:g.DpiX/96f;
        menu.Font=popup.Font=Art.FontAt(Math.Max(13,P(13)));
        menu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){BuildMenu();e.Cancel=false;};
        menu.Closed+=delegate{pointer=new Point(-1,-1);Invalidate();};
        ContextMenuStrip=menu;
        tray.Icon=Icon;tray.ContextMenuStrip=menu;
        tray.MouseClick+=delegate(object o,MouseEventArgs e){if(e.Button==MouseButtons.Left)Toggle();};
        timer.Interval=200;timer.Tick+=delegate{Pulse();};
        MakeFonts();
        if(test)return;
        var wa=Screen.FromPoint(Cursor.Position).WorkingArea;
        Location=new Point(wa.Right-P(585),wa.Top+P(38));
        if(Screen.AllScreens.Any(s=>s.WorkingArea.Contains(pref.x,pref.y)))Location=new Point(pref.x,pref.y);
        FitSheet();
        Shown+=delegate{
            hot=RegisterHotKey(Handle,77,0x4003,(uint)Keys.H);
            compactHot=RegisterHotKey(Handle,78,0x4003,(uint)Keys.M);
            tray.Text=hot?"墨窗   ·   Ctrl + Alt + H 显示或隐藏":"墨窗   ·   单击显示或隐藏";
            tray.Visible=true;initialized=true;
            timer.Start();Reload(true);ResetRotation();
        };
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312){
            if(m.WParam.ToInt32()==77)Toggle();
            else if(editor!=null)return;
            else if(m.WParam.ToInt32()==78&&Visible&&!mirroring&&!selecting)Compact();
            return;
        }
        base.WndProc(ref m);
    }
    internal void FitSheet(){
        float factor=demo?1:DeviceScale();
        dpi=factor*pref.percent/100f;
        var wa=Screen.FromPoint(Location).WorkingArea;
        int w=558,h=40+29+pref.rows*30+35+26;
        if(pref.mini){w=318+271*(pref.slots-1);h=34;}
        if(!mirroring){
            dpi=Math.Min(dpi,Math.Min((wa.Width-8f)/w,(wa.Height-8f)/h));
            MakeFonts();w=P(w);h=P(h);
        }else if(mirror==null){w=P(280);h=P(36);}
        else{
            double z=Math.Min(mirrorZoom,Math.Min((wa.Width-P(25))/(double)mirror.Width,(wa.Height-P(10))/(double)mirror.Height));
            w=Math.Max(P(48),(int)Math.Round(mirror.Width*z)+P(20));h=Math.Max(P(24),(int)Math.Round(mirror.Height*z)+P(6));
        }
        int x=Math.Max(wa.Left,Math.Min(Left,wa.Right-w)),y=Math.Max(wa.Top,Math.Min(Top,wa.Bottom-h));
        var rect=new Rectangle(x,y,w,h);if(Bounds!=rect)Bounds=rect;
        BackColor=pref.white?Color.White:Color.FromArgb(29,31,34);search.BackColor=BackColor;search.ForeColor=Ink;
        search.SetBounds(P(42),P(10),P(179),P(23));
        Invalidate();
    }
    float DeviceScale(){using(var g=CreateGraphics())return g.DpiX/96f;}
    void Flash(string msg){hint=msg;tipUntil=clock.ElapsedMilliseconds+3200;Invalidate();}
    void ResetRotation(){nextRotate=clock.ElapsedMilliseconds+Math.Max(pref.rotate,1)*1000;}
    void Pulse(){
        if(closing||selecting||editor!=null||!initialized)return;
        if(Program.OpenRequest!=null&&Program.OpenRequest.WaitOne(0)){
            if(!Visible)Toggle();
            else{if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;Activate();}
        }
        if(!Visible)return;
        long t=clock.ElapsedMilliseconds;
        if(hint.Length>0&&t>=tipUntil){hint="";Invalidate();}
        if(mirroring){
            if(capturing&&t-mirrorStart>3800&&mirror!=null)ReplaceMirror(null,"读取超时，请检查东方财富");
            if(!capturing&&t>=nextMirror)ReadMirror();
            else if(mirror!=null)try{source.Check();}catch(Exception ex){ReplaceMirror(null,ex.Message);}
            return;
        }
        if(t>=nextLocal&&!reading)Reload(false);
        if(pref.fast&&provider!=0&&!onlineBusy&&!slowing&&nextOnline-t>WaitSeconds*1000L)nextOnline=t+WaitSeconds*1000L;
        if(t>=nextOnline&&provider!=0&&!onlineBusy&&!reading&&Active!=null)Online();
        if(pref.rotate>0&&view.Count>N&&t>=nextRotate&&!search.Visible&&!menu.Visible&&!popup.Visible&&!dragging){
            if(!Bounds.Contains(Cursor.Position))MoveRows(first+N>=view.Count?-first:N);
            ResetRotation();
        }
    }
    internal async void Reload(bool force){
        if(reading){forceAfterRead|=force;return;}
        if(selecting||closing||mirroring||switchingBook||editor!=null)return;
        reading=true;int v=localGeneration;nextLocal=clock.ElapsedMilliseconds+15000;
        try{
            string chosen=sourceFile;
            if(chosen!=null&&!TongHua.Present(chosen)){provider=0;StopNet(true);book=null;sourceFile=null;Refilter();}
            if(chosen==null||!TongHua.Present(chosen)){
                var saved=feeds.SavedBooks().ToList();
                var found=await Task.Run(()=>discoverBooks(saved));
                if(closing||v!=localGeneration)return;
                profiles=found;
                chosen=DefaultBook(found);
                if(chosen==null){
                    localError="请在「自选来源」选择本机自选库";book=null;pref.mini=false;FitSheet();Refilter();return;
                }
                sourceFile=chosen;
            }
            var prior=book;
            bool check=!force&&prior!=null&&prior.FilePath==chosen&&localError=="";
            Book fresh=await Task.Run(()=>check&&prior.Stamp==Book.Age(chosen)?null:Book.Load(chosen));
            if(closing||v!=localGeneration||fresh==null)return;
            bool initial=book==null;var old=Active;
            int index=old==null?StartingGroup(fresh):fresh.Groups.FindIndex(g=>g.Key==old.Key);
            if(index<0)index=0;
            bool changed=old==null||old.Key!=fresh.Groups[index].Key||!old.Rows.Select(s=>s.Id).SequenceEqual(fresh.Groups[index].Rows.Select(s=>s.Id));
            book=fresh;group=index;localError="";if(initial)RestoreProvider();
            if(initial&&IsMine&&pref.mini&&Active.Rows.Count==0){pref.mini=false;FitSheet();}
            if(changed){StopNet(true);nextOnline=0;}
            if(initial||changed){
                tabFirst=group;
                if(!pref.mini||initial||old.Key!=Active.Key){first=0;selectedId="";}
                if(initial||old.Key!=Active.Key)marked.Clear();else marked.IntersectWith(Active.Rows.Select(s=>s.Id));
                if(marked.Count==0)onlyMarked=false;
            }
            Refilter();
            if(initial&&provider!=0&&initialized&&Visible&&!demo)Online();
            if(!initial&&force)Flash(pref.office?"已同步本机数据":"已同步本机自选");
        }catch(Exception ex){
            if(closing||v!=localGeneration)return;
            localError=ex is IOException&&ex.GetType()==typeof(IOException)?ex.Message:"读取失败，请检查本机自选库";
            if(book==null&&pref.mini){pref.mini=false;FitSheet();}
            if(book!=null&&!TongHua.Present(book.FilePath)){StopNet(true);provider=0;book=null;sourceFile=null;Refilter();}
        }finally{
            reading=false;
            if(!closing){Invalidate();if(forceAfterRead){forceAfterRead=false;Reload(true);}}
        }
    }
    void StopNet(bool clear){
        generation++;
        if(request!=null){request.Cancel();request=null;}
        onlineBusy=false;
        if(clear){slowCount=0;slowing=false;quotes=new Result();issue="";fetched=DateTime.MinValue;}
    }
    internal void SetProvider(int p){
        if(p==provider&&p!=0){nextOnline=0;Online();return;}
        if(p!=0&&book==null){Flash("请先选择自选库");return;}
        ApplyProvider(p);
    }
    async void Online(){
        if(Active==null||provider==0||onlineBusy||closing||mirroring||!Visible)return;
        nextOnline=clock.ElapsedMilliseconds+WaitSeconds*1000;
        var ids=Active.Rows.Select(s=>s.Id).ToArray();if(ids.Length==0)return;
        int v=generation,p=provider;
        var token=new CancellationTokenSource();request=token;onlineBusy=true;Invalidate();
        try{
            string depthId=p==2&&explorer!=null&&!explorer.IsDisposed?explorer.DepthId:null;
            var res=await Task.Run(()=>Feed.Fetch(ids,p,token.Token,p==2?250:48,depthId));
            if(closing||v!=generation||token.IsCancellationRequested)return;
            slowing=res.Failed>0||res.Items.Count==0;
            auctionBook.Collect(p,res,Session.Now);
            res.GuardOrder(quotes.Items);
            quotes=res;
            Quote shared;
            if(depthId!=null&&explorer!=null&&!explorer.IsDisposed&&res.Items.TryGetValue(depthId,out shared))explorer.SharedDepth(shared);
            issue=res.Failed>0?(res.Items.Count==0?"连接失败 · 可切换来源":"部分请求失败"):res.Items.Count==0?"暂无可用报价":"";
            fetched=res.Items.Count>0?DateTime.Now:DateTime.MinValue;
            if(explorer!=null&&!explorer.IsDisposed&&explorer.page==0&&explorer.period==3)explorer.Invalidate();
            if(slowing)Backoff();else slowCount=0;
            Refilter();
        }catch(OperationCanceledException){}catch{
            if(!closing&&v==generation){Backoff();quotes=new Result();issue="报价请求失败";fetched=DateTime.MinValue;Refilter();}
        }finally{
            token.Dispose();
            if(!closing&&v==generation){request=null;onlineBusy=false;Invalidate();}
        }
    }
    internal Quote Q(Stock s){Quote q;return quotes.Items.TryGetValue(s.Id,out q)?q:null;}
    internal string TabTitle(int index){return book.Groups[index].Title;}
    internal string DisplayName(Stock s,string full){
        if(!pref.stockInitials)return full;
        string initials=s.Spelling(full);
        return initials==""?full:initials;
    }
    internal string ShortName(Stock s){return DisplayName(s,Label(s));}
    internal void ToggleInitials(){
        pref.stockInitials=!pref.stockInitials;
        if(!demo)pref.Save();
        tips.Hide(this);pointer=new Point(-1,-1);Refilter();
        if(explorer!=null&&!explorer.IsDisposed)explorer.NameModeChanged();
        Flash(pref.stockInitials?"股票名 · 拼音首字母":"股票名 · 中文原名");
    }
    void Office(){
        if(search.Visible)Find(false);
        pref.office=!pref.office;tips.SetToolTip(this,"");pointer=new Point(-1,-1);Refilter();
    }
    internal string Label(Stock s){
        var q=Q(s);
        if(IsMine&&q!=null&&!String.IsNullOrWhiteSpace(q.Name))return q.Name;
        if(!String.IsNullOrWhiteSpace(s.Name)&&(!s.Name.EndsWith("（参考名）")||q==null||String.IsNullOrWhiteSpace(q.Name)))return s.Name;
        return q!=null&&!String.IsNullOrWhiteSpace(q.Name)?q.Name:"名称待查";
    }
    internal void Mark(int i){
        if(i<0||i>=view.Count)return;
        string id=view[i].Id;
        if(onlyMarked)viewGroup=null;
        if(!marked.Add(id))marked.Remove(id);
        if(marked.Count==0)onlyMarked=false;
        ResetRotation();Refilter();
    }
    internal void Isolate(){
        if(marked.Count==0)return;
        onlyMarked=!onlyMarked;viewGroup=null;first=0;selectedId="";
        if(search.Visible)Find(false);
        ResetRotation();Refilter();
    }
    void ClearMarks(){
        marked.Clear();onlyMarked=false;viewGroup=null;first=0;ResetRotation();Refilter();
    }
    void ClampView(){
        first=Math.Max(0,Math.Min(first,Math.Max(0,view.Count-N)));
        if(pref.mini&&!view.Skip(first).Take(N).Any(s=>s.Id==selectedId))
            selectedId=first<view.Count?view[first].Id:"";
        Invalidate();
    }
    internal void Refilter(){
        var current=Active;
        // The mini strip keeps the order it had on entry. Quotes are read by ID at paint time.
        bool keepOrder=pref.mini&&viewGroup!=null&&current!=null&&viewGroup.Key==current.Key;
        if(keepOrder&&current==viewGroup){ClampView();return;}
        var previous=view;
        viewGroup=current;
        view=current==null?new List<Stock>():current.Rows.ToList();
        if(onlyMarked)view=view.Where(s=>marked.Contains(s.Id)).ToList();
        string text=search.Text.Trim();
        if(text!="")view=view.Where(s=>s.Matches(text,Label(s))).ToList();
        if(keepOrder){
            // A local reload replaces Stock objects. Preserve surviving IDs and append additions.
            var rank=new Dictionary<string,int>();
            for(int i=0;i<previous.Count;i++)rank[previous[i].Id]=i;
            view=view.OrderBy(s=>{int n;return rank.TryGetValue(s.Id,out n)?n:Int32.MaxValue;}).ToList();
            int anchor=view.FindIndex(s=>{int n;return rank.TryGetValue(s.Id,out n)&&n>=first;});
            if(anchor>=0)first=anchor;
        }else if(sort>=0){
            view.Sort(delegate(Stock a,Stock b){
                int d;
                if(sort<2)d=String.Compare(sort==0?ShortName(a):a.Code,sort==0?ShortName(b):b.Code,StringComparison.CurrentCultureIgnoreCase);
                else{
                    var qa=Q(a);var qb=Q(b);
                    decimal? x=Quote.Metric(qa,sort),y=Quote.Metric(qb,sort);
                    if(x.HasValue!=y.HasValue)return x.HasValue?-1:1;
                    d=Nullable.Compare(x,y);
                }
                return d==0?a.Index.CompareTo(b.Index):desc?-d:d;
            });
        }
        ClampView();
    }
    internal void ChangeGroup(int i){
        if(book==null||i<0||i>=book.Groups.Count||group==i)return;
        StopNet(true);group=i;selectedId="";marked.Clear();onlyMarked=false;first=0;sort=-1;nextOnline=0;hint="";
        if(i<tabFirst||!tabsVisible.Contains(i))tabFirst=i;
        if(IsMine){feeds.personalGroup=Active.Key;SaveSources();}
        search.Clear();ResetRotation();Refilter();
    }
    void StepGroup(int delta){if(book!=null)ChangeGroup((group+delta+book.Groups.Count)%book.Groups.Count);}
    internal void MoveRows(int n){
        int old=first;
        first=Math.Max(0,Math.Min(Math.Max(0,view.Count-N),first+n));
        if(pref.mini&&first!=old)selectedId=view[first].Id;
        ResetRotation();Invalidate();
    }
    internal void SortBy(int i){
        if(i>=2&&provider==0){SourcePopup();return;}
        if(i!=sort){sort=i;desc=i>=2;}else if(desc==(i>=2))desc=!desc;else sort=-1;
        if(!pref.mini)first=0;
        Refilter();
    }
    void Find(bool show){
        if(show&&pref.mini)Compact();
        search.Visible=show;if(show){search.Focus();search.SelectAll();}
        else{search.Clear();Focus();}
        Invalidate();
    }
    internal void Compact(){
        if(mirroring)return;
        if(search.Visible)Find(false);
        pref.mini=!pref.mini;
        if(!pref.mini)Refilter(); // Resume live sorting before locating the selected stock.
        int focus=view.FindIndex(s=>s.Id==selectedId);
        if(focus>=0)first=focus;
        ClampView();FitSheet();ResetRotation();
    }
    void Sync(){
        if(mirroring){nextMirror=0;return;}
        nextOnline=0;Reload(true);
    }
    void Toggle(){
        if(editor!=null){editor.ToggleVisibility();return;}
        if(closing)return;
        if(selecting){
            if(picker!=null){if(picker.WindowState==FormWindowState.Minimized){picker.WindowState=FormWindowState.Normal;picker.Activate();}else picker.WindowState=FormWindowState.Minimized;}
            return;
        }
        menu.Close();popup.Close();tips.Hide(this);
        if(Visible){EndData();Hide();StopNet(true);mirrorEpoch++;ReplaceMirror(null,"正在刷新…");Refilter();}
        else{
            nextOnline=nextLocal=nextMirror=0;ResetRotation();FitSheet();Show();Activate();
            if(!mirroring&&!demo&&book!=null&&!reading&&TongHua.Present(DbPath)&&provider!=0&&provider==feeds.Provider(DbPath)){
                Online();
            }
        }
    }
    void SelectArea(){
        if(selecting||closing)return;
        EndData();selecting=true;localGeneration++;StopNet(true);mirrorEpoch++;Hide();Find(false);
        using(picker=new Picker(pref.white,source,Icon)){
            picker.hasHotkey=hot;
            if(picker.ShowDialog()==DialogResult.OK){
                source=picker.src;crop=picker.area;mirrorZoom=1;mirroring=true;
            }
        }
        picker=null;selecting=false;
        if(!closing){ReplaceMirror(null,"正在刷新…");FitSheet();Refilter();Show();nextMirror=nextOnline=nextLocal=0;}
    }
    void ReturnSheet(){
        mirrorEpoch++;mirroring=false;ReplaceMirror(null,"");FitSheet();Refilter();nextLocal=nextOnline=0;
        if(!Visible)Show();
    }
    void ReplaceMirror(Bitmap b,string msg){
        bool changed=(mirror==null)!=(b==null);
        if(mirror!=null)mirror.Dispose();mirror=b;mirrorStatus=msg;
        if(mirroring&&changed&&!closing)FitSheet();Invalidate();
    }
    async void ReadMirror(){
        if(source==null||capturing)return;
        mirrorStart=clock.ElapsedMilliseconds;nextMirror=mirrorStart+mirrorDelay;capturing=true;
        int epoch=mirrorEpoch;var s=source;var a=crop;bool w=pref.white;
        try{
            Bitmap b=await Task.Run(()=>Mono.Read(s,a,w));
            if(epoch!=mirrorEpoch||closing||clock.ElapsedMilliseconds-mirrorStart>3800)b.Dispose();
            else ReplaceMirror(b,"");
        }catch(Exception ex){if(!closing&&epoch==mirrorEpoch)ReplaceMirror(null,ex.Message);}
        finally{capturing=false;}
    }

    ToolStripMenuItem Item(string title,Action fn,bool check=false){
        var m=new ToolStripMenuItem(title.Replace("&","&&"));m.Checked=check;
        m.Click+=delegate{if(!closing)BeginInvoke(fn);};return m;
    }
    void ClearItems(ToolStrip m){while(m.Items.Count>0){var it=m.Items[0];m.Items.RemoveAt(0);it.Dispose();}}
    void GroupItems(ToolStripItemCollection c){
        if(book==null){LibraryMenu(c);c.Add(Item("重新读取自选库",Sync));return;}
        if(IsMine){c.Add(Item("新建分组…",delegate{Manage(true);}));c.Add(Item("管理股票和分组…",delegate{Manage(false);}));c.Add(new ToolStripSeparator());}
        for(int j=0;j<book.Groups.Count;j++){
            int i=j;var g=book.Groups[i];
            c.Add(Item(TabTitle(i)+"    "+g.Rows.Count,delegate{ChangeGroup(i);},group==i));
        }
    }
    void FeedItems(ToolStripItemCollection c){
        c.Add(Item("仅本机    关闭联网并清除来源",delegate{SetProvider(0);},provider==0&&feeds.minutes<1&&feeds.candles<1&&!marketAllowed&&!feeds.showDepth&&!feeds.showTrades));
        if(marketAllowed)c.Add(Item("关闭板块与全市场自动行情",ForgetMarket));
        c.Add(new ToolStripSeparator());
        c.Add(Item("腾讯行情",delegate{SetProvider(2);},provider==2));
        c.Add(Item("东方财富行情",delegate{SetProvider(1);},provider==1));
        c.Add(Item("盘中加速    1–4 秒",delegate{pref.fast=!pref.fast;nextOnline=0;Flash(pref.fast?"盘中加速已开启":"已恢复常规间隔");},pref.fast));
        var rates=new ToolStripMenuItem("常规查询间隔");
        foreach(int sec in new[]{10,15,30,60,120}){
            int s=sec;rates.DropDownItems.Add(Item(s+" 秒",delegate{pref.seconds=s;nextOnline=0;},s==pref.seconds));
        }
        c.Add(rates);
    }
    void GroupPopup(){
        ClearItems(popup);GroupItems(popup.Items);popup.Show(this,new Point(P(8),P(pref.mini?33:38)));
    }
    void SourcePopup(){
        if(book==null&&String.IsNullOrEmpty(localError))return;
        ClearItems(popup);FeedItems(popup.Items);
        popup.Show(this,new Point(Math.Max(0,Width-popup.GetPreferredSize(Size.Empty).Width),Height-1));
    }
    void BuildMenu(){
        ClearItems(menu);
        if(editor!=null){menu.Items.Add(Item("显示或最小化我的自选",Toggle));return;}
        if(selecting){
            menu.Items.Add(Item("显示或最小化选区窗口",Toggle));menu.Items.Add(Item("退出墨窗",Quit));return;
        }
        if(!Visible){menu.Items.Add(Item("显示墨窗",Toggle));menu.Items.Add(Item("退出墨窗",Quit));return;}
        if(mirroring){
            menu.Items.Add(Item("返回自选工作表",ReturnSheet));
            menu.Items.Add(Item("重新框选…",SelectArea));
            var rates=new ToolStripMenuItem("画面刷新间隔");
            foreach(int ms in new[]{1000,1500,3000,5000}){
                int n=ms;rates.DropDownItems.Add(Item((n/1000.0)+" 秒",delegate{mirrorDelay=n;},mirrorDelay==n));
            }
            menu.Items.Add(rates);
        }else{
            menu.Items.Add(Item((pref.mini?"展开工作表":"一行模式")+(compactHot?"    Ctrl + Alt + M":""),Compact));
            menu.Items.Add(Item("股票名显示拼音首字母    F3",ToggleInitials,pref.stockInitials));
            menu.Items.Add(Item("字母列标题    F2",Office,pref.office));
            menu.Items.Add(Item("板块与成分股",delegate{ShowData(null,1);}));
            menu.Items.Add(Item("沪深北 A 股涨跌",delegate{ShowData(null,2);}));
            if(marked.Count>0){
                menu.Items.Add(Item("只看勾选项    "+marked.Count,Isolate,onlyMarked));
                menu.Items.Add(Item("清除本组勾选",ClearMarks));
            }
            var groups=new ToolStripMenuItem("切换分组");GroupItems(groups.DropDownItems);menu.Items.Add(groups);
            LibraryMenu(menu.Items);
            if(IsMine)menu.Items.Add(Item("添加股票或管理分组…",delegate{Manage(false);}));
            var feed=new ToolStripMenuItem("行情来源    "+ProviderName);FeedItems(feed.DropDownItems);menu.Items.Add(feed);
            menu.Items.Add(Item("同步自选与报价    F5",Sync));
            var roll=new ToolStripMenuItem("自动轮播");
            foreach(int sec in new[]{0,3,5,10,20}){
                int n=sec;roll.DropDownItems.Add(Item(n==0?"关闭":"每 "+n+" 秒翻页",delegate{pref.rotate=n;ResetRotation();Invalidate();},pref.rotate==n));
            }
            menu.Items.Add(roll);
            var slots=new ToolStripMenuItem("一行显示数量");
            foreach(int count in new[]{1,2,3,4}){
                int n=count;slots.DropDownItems.Add(Item(n+" 项",delegate{pref.slots=n;if(!pref.mini)Compact();else{int focus=view.FindIndex(s=>s.Id==selectedId);if(focus>=first+N)first=focus;ClampView();FitSheet();}},n==pref.slots));
            }
            menu.Items.Add(slots);
            var rows=new ToolStripMenuItem("每页行数");
            foreach(int count in new[]{3,5,8,10,12,15,20}){
                int n=count;rows.DropDownItems.Add(Item(n+" 行",delegate{pref.rows=n;if(pref.mini)Compact();else{Refilter();FitSheet();}},n==pref.rows));
            }
            menu.Items.Add(rows);

            menu.Items.Add(Item("显示表格线",delegate{pref.grid=!pref.grid;Invalidate();},pref.grid));
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("始终置顶",delegate{TopMost=pref.top=!pref.top;Invalidate();},pref.top));
        var theme=new ToolStripMenuItem("外观");
        theme.DropDownItems.Add(Item("浅色    白底黑字",delegate{Theme(true);},pref.white));
        theme.DropDownItems.Add(Item("深色    黑底白字",delegate{Theme(false);},!pref.white));
        menu.Items.Add(theme);
        var opacity=new ToolStripMenuItem("不透明度");
        foreach(int value in new[]{100,90,80,70,60,50,40}){
            int n=value;opacity.DropDownItems.Add(Item(n+"%",delegate{pref.alpha=n;Opacity=n/100.0;},n==pref.alpha));
        }
        menu.Items.Add(opacity);
        var scale=new ToolStripMenuItem("缩放");
        foreach(int value in new[]{75,85,90,100,110,125,150}){
            int n=value;scale.DropDownItems.Add(Item(n+"%",delegate{if(mirroring)mirrorZoom=n/100.0;else pref.percent=n;FitSheet();},mirroring?Math.Abs(mirrorZoom*100-n)<.1:n==pref.percent));
        }
        menu.Items.Add(scale);
        if(!mirroring)menu.Items.Add(Item("框选东方财富窗口…",SelectArea));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("恢复默认外观",ResetDisplay));
        menu.Items.Add(Item("使用说明与快捷键",Help));
        menu.Items.Add(Item(hot?"隐藏    Ctrl + Alt + H":"隐藏到托盘",Toggle));
        menu.Items.Add(Item("退出墨窗",Quit));
    }
    void Help(){
        MessageBox.Show(this,"墨窗 4.10    ·    本地自选工作表\n\n"+
        "盘中小分组约 1 秒查价，分时约 2.5 秒，板块和全市场约 4 秒更新。\n分时页点「显示竞价」切换开盘竞价走势，保留本次运行收到的当日记录。\n分时和 K 线页默认显示腾讯五档和东财最近 4 条分时成交，最新在下。\n点「成交明细」按方向或笔数筛选。公开记录可能合并多笔。滚轮翻页，点「回到最新」恢复。\nK 线顶部显示量额和换手率。点击 K 线或量柱回看分时，左右键切换，Esc 返回。\n全市场、板块及成分股翻页时固定排名和行情，点「回到实时」返回首页。\n板块优先使用在线东财指数，取不到时使用腾讯板块。行业按层级分开。\nF2 切换字母列标题，F3 切换股票原名和拼音首字母。\n点行号多选，再点顶部「只看」筛选。切换分组时清空。\n单击底部页签切换分组，单击列名排序，第三次恢复原顺序。\n一行模式固定当前股票，行情刷新不换股。滚轮切换，右键可选 1–4 项。\n滚轮翻行，左右键切换分组，按 Ctrl + F 搜名称、代码或拼音首字母。点涨跌幅、换手率或成交额列名排序。鼠标悬停查看成交额完整数值。\n详情页点「返回」、按 Esc 或右键逐级返回，点 × 直接关闭详情。\n拖动空白处移动，在主表按 Esc 隐藏。\n\n"+
        (hot?"Ctrl + Alt + H    显示 / 隐藏":"隐藏快捷键被占用，可单击托盘图标恢复")+"\n"+
        (compactHot?"Ctrl + Alt + M    一行 / 展开":"用右键菜单切换一行模式")+"\nF5    同步分组并刷新行情\n\n"+
        "在「自选来源」切换我的自选、东方财富或同花顺。选「我的自选」后点「＋ 管理」添加股票和分组。全市场、成分股点右侧「＋」，图表页点「＋ 自选」，即可选组添加。自选、分时、K 线和市场的选择会保留。选「仅本机」可清除来源。将鼠标放在行上可查看来源返回的时间。隐藏时暂停刷新。","墨窗  ·  帮助",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    void Theme(bool light){EndData();pref.white=light;mirrorEpoch++;ReplaceMirror(null,"正在刷新…");nextMirror=0;FitSheet();}
    void ResetDisplay(){
        int seconds=pref.seconds;pref=new Prefs();pref.version=3;pref.seconds=seconds;
        if(explorer!=null&&!explorer.IsDisposed)explorer.NameModeChanged();
        if(search.Visible)Find(false);
        ClearMarks();selectedId="";sort=-1;first=0;Refilter();
        TopMost=true;Opacity=1;mirrorEpoch++;mirrorZoom=1;mirrorDelay=1500;
        ReplaceMirror(null,"正在刷新…");nextMirror=0;
        var wa=Screen.FromPoint(Cursor.Position).WorkingArea;
        Location=new Point(wa.Right-(int)(DeviceScale()*503),wa.Top+(int)(DeviceScale()*35));
        FitSheet();ResetRotation();
    }
    void Quit(){closing=true;if(picker!=null)picker.Close();Close();}
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape){if(search.Visible)Find(false);else Toggle();return true;}
        if(key==Keys.F5){Sync();return true;}
        if(mirroring)return base.ProcessCmdKey(ref msg,key);
        if(key==Keys.F2){Office();return true;}
        if(key==Keys.F3){ToggleInitials();return true;}
        if(key==(Keys.Control|Keys.Enter)){Isolate();return true;}
        if(key==(Keys.Control|Keys.F)){Find(true);return true;}
        if(search.Focused){
            if(key==Keys.Enter){Focus();return true;}
            return base.ProcessCmdKey(ref msg,key);
        }
        switch(key){
            case Keys.Left:StepGroup(-1);return true;
            case Keys.Right:StepGroup(1);return true;
            case Keys.Down:MoveRows(1);return true;
            case Keys.Up:MoveRows(-1);return true;
            case Keys.PageDown:MoveRows(N);return true;
            case Keys.PageUp:MoveRows(-N);return true;
            case Keys.Home:MoveRows(-first);return true;
            case Keys.End:MoveRows(view.Count);return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        if(mirroring)return;
        int dir=e.Delta>0?-1:1;
        if((ModifierKeys&Keys.Control)!=0){
            pref.percent=Math.Max(75,Math.Min(150,pref.percent-dir*5));FitSheet();
        }else if(!pref.mini&&e.Y>P(69+pref.rows*30)&&e.Y<P(104+pref.rows*30))StepGroup(dir);
        else MoveRows(dir*(pref.mini?1:Math.Max(1,Math.Min(3,N/2))));
        tips.Hide(this);
    }
    string pressedId;
    string ViewId(string key){
        if(key==null||!(key.StartsWith("r:")||key.StartsWith("mark:")))return "";
        int i=Int32.Parse(key.Substring(key.IndexOf(':')+1));
        return i<view.Count?view[i].Id:"";
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button==MouseButtons.Middle){Toggle();return;}
        if(e.Button!=MouseButtons.Left)return;
        tips.Hide(this);atDown=Cursor.Position;anchor=e.Location;pressed=Hit(e.Location);pressedId=ViewId(pressed);dragging=false;
        if(e.Clicks==2&&pressed==""){pressed="";Capture=false;Toggle();return;}
        Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(Capture&&e.Button==MouseButtons.Left){
            Point screen=Cursor.Position;
            if(dragging||Math.Abs(screen.X-atDown.X)>P(4)||Math.Abs(screen.Y-atDown.Y)>P(4)){
                dragging=true;Location=new Point(screen.X-anchor.X,screen.Y-anchor.Y);
            }
            return;
        }
        string prev=Hit(pointer);pointer=e.Location;
        string id=Hit(pointer);
        if(id!=prev){
            Cursor=id==""?Cursors.SizeAll:Cursors.Hand;
            tips.SetToolTip(this,Tip(id));Invalidate();
        }
    }
    protected override void OnMouseLeave(EventArgs e){pointer=new Point(-1,-1);tips.Hide(this);Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return;
        Capture=false;
        if(dragging){dragging=false;FitSheet();return;}
        string id=Hit(e.Location);
        if(id!=pressed||pressedId!=ViewId(id))return;pressed="";
        if(id=="boards")ShowData(null,1);
        else if(id=="market")ShowData(null,2);
        else if(id=="isolate")Isolate();
        else if(id.StartsWith("mark:"))Mark(Int32.Parse(id.Substring(5)));
        else if(id=="office")Office();
        else if(id=="spelling")ToggleInitials();
        else if(id=="close")Toggle();
        else if(id=="small")Compact();
        else if(id=="more"){menu.Show(this,e.Location);}
        else if(id=="find")Find(!search.Visible);
        else if(id=="lookup"){ShowData(null,2);explorer.SearchFor(search.Text);}
        else if(id=="reload")Sync();
        else if(id=="group")GroupPopup();
        else if(id=="source")SourcePopup();
        else if(id=="manage"||id=="addStock"||id=="newGroup")Manage(id=="newGroup");
        else if(id=="library"||id=="pickLibrary")ProfilesPopup();
        else if(id=="prev")StepGroup(-1);
        else if(id=="next")StepGroup(1);
        else if(id=="up")MoveRows(-N);
        else if(id=="down")MoveRows(N);
        else if(id=="clear")Find(false);
        else if(id.StartsWith("sort"))SortBy(Int32.Parse(id.Substring(4)));
        else if(id.StartsWith("tab"))ChangeGroup(Int32.Parse(id.Substring(3)));
        else if(id.StartsWith("r:")){
            if(search.Focused)Focus();int i=Int32.Parse(id.Substring(2));
            if(!pref.mini&&(ModifierKeys&Keys.Control)!=0)Mark(i);
            else if(i<view.Count)ShowData(view[i],0);
        }
        else if(id=="scroll"){
            int target=(int)((e.Y-P(69))*1.0/P(pref.rows*30)*view.Count);
            MoveRows(target-first-N/2);
        }
    }
    protected override void OnFormClosed(FormClosedEventArgs e){
        closing=true;EndData();timer.Stop();timer.Dispose();StopNet(true);
        if(hot)UnregisterHotKey(Handle,77);if(compactHot)UnregisterHotKey(Handle,78);
        if(!demo){pref.x=Left;pref.y=Top;pref.Save();}
        tray.Visible=false;tray.Dispose();menu.Dispose();popup.Dispose();tips.Dispose();DropFonts();
        if(mirror!=null)mirror.Dispose();base.OnFormClosed(e);
    }
}
internal static class Program {
    internal static EventWaitHandle OpenRequest;
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
    [STAThread]static void Main(){
        System.Net.ServicePointManager.DefaultConnectionLimit=6;
        System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)3072;
        SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using(var mutex=new Mutex(true,@"Local\InkBar_Eastmoney_BW_v1",out first)){
            const string signal=@"Local\InkBar_Show_Sheet_331";
            if(!first){
                try{using(var other=EventWaitHandle.OpenExisting(signal))other.Set();}
                catch(WaitHandleCannotBeOpenedException){MessageBox.Show("墨窗已在运行。请单击任务栏托盘的墨窗图标。","墨窗");}
                return;
            }
            using(OpenRequest=new EventWaitHandle(false,EventResetMode.AutoReset,signal)){
                var window=new Sheet();
                if(Environment.GetCommandLineArgs().Skip(1).Contains("--tray")){
                    double opacity=window.Opacity;window.Opacity=0;
                    window.Shown+=delegate{window.Hide();window.Opacity=opacity;};
                }
                Application.Run(window);
            }
        }
    }
}
}



