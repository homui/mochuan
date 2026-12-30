using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

[assembly: System.Reflection.AssemblyTitle("墨窗")]
[assembly: System.Reflection.AssemblyDescription("东方财富与同花顺黑白看盘辅助工具 · 非官方")]
[assembly: System.Reflection.AssemblyVersion("4.10.0.0")]
namespace InkBar {
internal sealed class Source {
    internal IntPtr hwnd;
    internal int pid;
    internal string label;
    internal Size size;
    public override string ToString(){ return label+"  ·  "+size.Width+" × "+size.Height; }
    [StructLayout(LayoutKind.Sequential)] struct Box {public int x,y,r,b;}
    delegate bool Visit(IntPtr h, IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visit callback,IntPtr param);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd,out int id);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
    internal static List<Source> List(){
        var list=new List<Source>();
        var procs=new Dictionary<int,IntPtr>();
        foreach(var p in Process.GetProcessesByName("mainfree")) using(p) {
            try { procs[p.Id]=p.MainWindowHandle; } catch {}
        }
        int n=0;
        EnumWindows(delegate(IntPtr h,IntPtr x){
            int id;GetWindowThreadProcessId(h,out id);
            if(!procs.ContainsKey(id)||!IsWindowVisible(h))return true;
            Box r;if(!GetWindowRect(h,out r))return true;
            var s=new Size(r.r-r.x,r.b-r.y);
            bool main=(h==procs[id]);
            if(!main && (s.Width<72||s.Height<14))return true;
            var u=new Source{hwnd=h,pid=id,size=s,label=main?"东方财富主窗口":"东方财富窗口 "+(++n)};
            if(main)list.Insert(0,u);else list.Add(u);
            return true;
        },IntPtr.Zero);
        return list;
    }
    internal void Check(){
        int id; GetWindowThreadProcessId(hwnd,out id);
        if(id!=pid||!IsWindowVisible(hwnd))throw new Exception("窗口已关闭或隐藏，请重新选取");
        if(IsIconic(hwnd))throw new Exception("请还原东方财富窗口");
        Box b;
        if(!GetWindowRect(hwnd,out b)||b.r-b.x!=size.Width||b.b-b.y!=size.Height)
            throw new Exception("窗口尺寸改变，请重新框选");
        if(size.Width<24||size.Height<10||(long)size.Width*size.Height>40000000)
            throw new Exception("请调整东方财富窗口大小");
        if(IsHungAppWindow(hwnd))throw new Exception("东方财富暂时无响应");
    }
    internal Bitmap Capture(){
        Check();
        var bmp=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb);
        try {
            using(var g=Graphics.FromImage(bmp)){
                IntPtr dc=g.GetHdc();
                try{ if(!PrintWindow(hwnd,dc,2))throw new Exception("无法读取窗口，请重新选取"); }
                finally{g.ReleaseHdc(dc);}
            }
            Check();return bmp;
        }catch{bmp.Dispose();throw;}
    }
}

internal static class Mono {
    internal static bool Light(Bitmap b) {
        int count=0,light=0;
        for(int y=0;y<b.Height;y+=Math.Max(1,b.Height/65))
        for(int x=0;x<b.Width;x+=Math.Max(1,b.Width/100)){
            Color c=b.GetPixel(x,y);if(c.R+c.G+c.B>=384)light++;
            count++;
        }
        return light*2>count;
    }
    // Preserve saturated red/green strokes and font antialiasing on either theme.
    internal static unsafe bool Convert(Bitmap b,bool sourceLight,bool white) {
        var d=b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.ReadWrite,PixelFormat.Format32bppRgb);
        int lo=255,hi=0,width=b.Width,height=b.Height;
        try{
            for(int y=0;y<height;y++){
                byte* p=(byte*)d.Scan0+y*d.Stride;
                for(int x=0;x<width;x++,p+=4){
                    int min=Math.Min(p[0],Math.Min(p[1],p[2])),max=Math.Max(p[0],Math.Max(p[1],p[2]));
                    int val=sourceLight?255-min:max;
                    val=Math.Min(255,val+(max-min)/5);
                    if(val>hi)hi=val;if(val<lo)lo=val;
                    p[0]=p[1]=p[2]=(byte)(white?255-val:val);p[3]=255;
                }
            }
        }finally{b.UnlockBits(d);}
        return hi-lo>6;
    }
    internal static Bitmap Read(Source src,Rectangle area,bool white){
        using(var raw=src.Capture()) {
            var part=raw.Clone(area,PixelFormat.Format32bppRgb);
            try{
                if(!Convert(part,Light(part),white))throw new Exception("画面空白，请检查行情页");
                return part;
            }catch{part.Dispose();throw;}
        }
    }
}
internal static class Art {
    internal static Color ink=Color.FromArgb(31,36,39), gray=Color.FromArgb(91,101,108), line=Color.FromArgb(220,225,226);
    internal static Font FontAt(float px,bool bold=false){return new Font("Microsoft YaHei UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
    internal static void Text(Graphics g,string s,Rectangle r,Font font,Color c,bool center=false){
        TextRenderer.DrawText(g,s,font,r,c,TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
    }
    internal static void Round(Graphics g,Color c,Rectangle r,int rad){
        using(var path=new GraphicsPath())using(var brush=new SolidBrush(c)){
            int n=2*rad;
            path.AddArc(r.Left,r.Top,n,n,180,90);path.AddArc(r.Right-n,r.Top,n,n,270,90);
            path.AddArc(r.Right-n,r.Bottom-n,n,n,0,90);path.AddArc(r.Left,r.Bottom-n,n,n,90,90);
            path.CloseFigure();g.SmoothingMode=SmoothingMode.AntiAlias;g.FillPath(brush,path);g.SmoothingMode=SmoothingMode.None;
        }
    }
    internal static void Logo(Graphics g,int x,int y,int s){
        Round(g,ink,new Rectangle(x,y,s,s),s/4);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(Color.White,s/12f)){
            pen.StartCap=pen.EndCap=LineCap.Round;
            for(int k=0;k<3;k++) {
                float px=x+s*(.265f+.235f*k);
                g.DrawLine(pen,px,y+s*(k==1?.25f:.39f),px,y+s*(k==1?.75f:.61f));
            }
        }
        g.SmoothingMode=SmoothingMode.None;
    }
    internal static void Draw(Graphics g,Bitmap b,Rectangle rect){
        if(rect.Size==b.Size){g.DrawImageUnscaled(b,rect.Location);return;}
        using(var a=new ImageAttributes()){
            a.SetWrapMode(WrapMode.TileFlipXY);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(b,rect,0,0,b.Width,b.Height,GraphicsUnit.Pixel,a);
            g.PixelOffsetMode=PixelOffsetMode.Default;
        }
    }
}
internal class Picker:Form {
    internal Source src;
    internal Rectangle area;
    internal bool white;
    internal bool hasHotkey;
    Bitmap preview;
    Rectangle canvas,fit,sel,ok,reset;
    ComboBox choose=new ComboBox();
    Point start;
    bool moving,busy;
    string message="";
    float dpi;
    Font title,regular,small;
    int P(int i){return (int)Math.Round(i*dpi);}
    public Picker(bool light,Source old,Icon icon){
        white=light;Icon=icon;Text="墨窗  ·  东方财富黑白看盘";
        AutoScaleMode=AutoScaleMode.None;
        using(var g=CreateGraphics())dpi=g.DpiX/96;
        BackColor=Color.White;DoubleBuffered=true;StartPosition=FormStartPosition.CenterScreen;
        var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize=new Size(Math.Min(P(1250),(int)(screen.Width*.9)),Math.Min(P(840),(int)(screen.Height*.86)));
        MinimumSize=new Size(Math.Min(P(670),ClientSize.Width),Math.Min(P(400),ClientSize.Height));
        title=Art.FontAt(P(19),true);regular=Art.FontAt(P(14));small=Art.FontAt(P(12));
        choose.DropDownStyle=ComboBoxStyle.DropDownList;choose.FlatStyle=FlatStyle.Flat;choose.Font=regular;
        Controls.Add(choose);choose.SelectedIndexChanged+=delegate{if(choose.SelectedIndex>=0&&!busy)LoadPreview();};
        KeyPreview=true;
        KeyDown+=delegate(object o,KeyEventArgs e){
            if(choose.DroppedDown)return;
            if(e.KeyCode==Keys.Escape)Close();
            if(e.KeyCode==Keys.Enter){AcceptArea();e.Handled=true;e.SuppressKeyPress=true;}
            if(e.KeyCode==Keys.F5&&!busy)RefreshList(src);
        };
        Shown+=delegate{RefreshList(old);};
        Resize+=delegate{if(WindowState!=FormWindowState.Minimized)LayoutCanvas();};
        LayoutCanvas();
    }
    void RefreshList(Source old){
        choose.Items.Clear();ClearPreview();
        var list=Source.List();
        int pos=0;
        foreach(var item in list){if(old!=null&&old.hwnd==item.hwnd)pos=choose.Items.Count;choose.Items.Add(item);}
        if(list.Count>0)choose.SelectedIndex=pos;
        else {message="请打开东方财富电脑版，进入行情页，再点「刷新窗口」";Invalidate();}
    }
    void ClearPreview(){if(preview!=null)preview.Dispose();preview=null;sel=area=Rectangle.Empty;}
    async void LoadPreview(){
        ClearPreview();src=(Source)choose.SelectedItem;
        choose.Enabled=false;busy=true;message="正在读取东方财富窗口…";Invalidate();
        try{
            var source=src;
            Bitmap result=await Task.Run(delegate{
                var b=source.Capture();
                try{if(!Mono.Convert(b,Mono.Light(b),white))throw new Exception("画面空白，请切回行情页后刷新");return b;}
                catch{b.Dispose();throw;}
            });
            if(IsDisposed){result.Dispose();return;}
            preview=result;message="";
        } catch(Exception ex){message=ex.Message+"    ·    然后刷新窗口";}
        if(!IsDisposed){busy=false;choose.Enabled=true;LayoutCanvas();}
    }
    void LayoutCanvas(){
        int w=ClientSize.Width,h=ClientSize.Height;
        choose.SetBounds(w-P(364),P(22),P(232),P(30));
        reset=new Rectangle(w-P(120),P(17),P(100),P(34));
        canvas=new Rectangle(P(16),P(69),Math.Max(1,w-P(32)),Math.Max(1,h-P(137)));
        ok=new Rectangle(w-P(152),h-P(52),P(132),P(36));
        if(preview!=null){
            double z=Math.Min(1,Math.Min((double)canvas.Width/preview.Width,(double)canvas.Height/preview.Height));
            int a=(int)(preview.Width*z),b=(int)(preview.Height*z);
            fit=new Rectangle((w-a)/2,canvas.Top+(canvas.Height-b)/2,a,b);
            sel=area=Rectangle.Empty;
        }
        Invalidate();
    }
    void AcceptArea(){
        if(preview==null||area.IsEmpty||moving||busy)return;
        DialogResult=DialogResult.OK;Close();
    }
    protected override void OnMouseDown(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left)return;
        if(reset.Contains(e.Location)&&!busy){RefreshList(src);return;}
        if(ok.Contains(e.Location)){AcceptArea();return;}
        if(preview!=null&&fit.Contains(e.Location)){start=e.Location;sel=area=Rectangle.Empty;moving=Capture=true;Invalidate();}
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(moving){
            int x=Math.Max(fit.Left,Math.Min(fit.Right,e.X)),y=Math.Max(fit.Top,Math.Min(fit.Bottom,e.Y));
            sel=Rectangle.FromLTRB(Math.Min(x,start.X),Math.Min(y,start.Y),Math.Max(x,start.X),Math.Max(y,start.Y));
            double sx=(double)preview.Width/fit.Width,sy=(double)preview.Height/fit.Height;
            area=Rectangle.FromLTRB((int)((sel.Left-fit.Left)*sx),(int)((sel.Top-fit.Top)*sy),
               Math.Min(preview.Width,(int)Math.Ceiling((sel.Right-fit.Left)*sx)),Math.Min(preview.Height,(int)Math.Ceiling((sel.Bottom-fit.Top)*sy)));
            if(area.Width<18||area.Height<8)area=Rectangle.Empty;
            Invalidate();
        }else Cursor=preview!=null&&fit.Contains(e.Location)?Cursors.Cross:(reset.Contains(e.Location)||ok.Contains(e.Location))?Cursors.Hand:Cursors.Default;
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(moving){OnMouseMove(e);moving=Capture=false;Invalidate();}
    }
    protected override void OnPaint(PaintEventArgs e){
        Graphics g=e.Graphics;int w=ClientSize.Width,h=ClientSize.Height;
        Art.Logo(g,P(20),P(18),P(32));
        Art.Text(g,"框选行情",new Rectangle(P(64),P(9),P(180),P(29)),title,Art.ink);
        Art.Text(g,"请框入涨跌符号",new Rectangle(P(64),P(36),Math.Max(0,w-P(435)),P(20)),small,Art.gray);
        Art.Round(g,Color.FromArgb(239,241,243),reset,P(6));
        Art.Text(g,"刷新窗口",reset,regular,Art.ink,true);
        using(var br=new SolidBrush(Color.FromArgb(237,240,242)))g.FillRectangle(br,canvas);
        if(preview!=null){
            Art.Draw(g,preview,fit);
            if(!area.IsEmpty){
                var state=g.Save();g.ExcludeClip(sel);
                using(var br=new SolidBrush(Color.FromArgb(144,15,20,24)))g.FillRectangle(br,fit);
                g.Restore(state);
                using(var pen=new Pen(Color.FromArgb(0,146,140),P(2)))g.DrawRectangle(pen,sel);
                foreach(Point pt in new[]{sel.Location,new Point(sel.Right,sel.Bottom),new Point(sel.Left,sel.Bottom),new Point(sel.Right,sel.Top)})
                    g.FillRectangle(Brushes.White,pt.X-P(3),pt.Y-P(3),P(6),P(6));
            }
        }else Art.Text(g,message,canvas,regular,Art.gray,true);
        Art.Round(g,area.IsEmpty?Color.FromArgb(224,228,230):Art.ink,ok,P(7));
        Art.Text(g,"置顶显示  ↵",ok,regular,area.IsEmpty?Art.gray:Color.White,true);
        string tip=area.IsEmpty?"拖选报价  ·  可遮住原窗口，请勿最小化":"已选 "+area.Width+" × "+area.Height+"  ·  按 Enter 确认";
        if(w>P(820))tip+=hasHotkey?"    ·    Ctrl + Alt + H 隐藏或显示":"    ·    单击托盘图标隐藏或显示";
        Art.Text(g,tip,new Rectangle(P(22),h-P(52),w-P(190),P(36)),regular,Art.gray);
    }
    protected override void Dispose(bool disposing){
        if(disposing){ClearPreview();title.Dispose();regular.Dispose();small.Dispose();}
        base.Dispose(disposing);
    }
}
}

