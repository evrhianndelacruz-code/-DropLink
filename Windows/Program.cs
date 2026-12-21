using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

static class Style {
    public static readonly Color Ink=Color.FromArgb(22,34,59),Muted=Color.FromArgb(81,99,124),
        Mint=Color.FromArgb(112,237,199),Blue=Color.FromArgb(45,78,217),Paper=Color.FromArgb(243,246,251),
        Edge=Color.FromArgb(213,222,235),Soft=Color.FromArgb(232,238,255);
    public static Font Type(float px,bool bold=false)=>new(bold?"Segoe UI Semibold":"Segoe UI",px,FontStyle.Regular,GraphicsUnit.Pixel);
    public static GraphicsPath Shape(RectangleF r,float radius){
        var path=new GraphicsPath();
        float d=radius*2;
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    public static void Box(Graphics g,RectangleF r,float radius,Color fill,Color? outline=null,float stroke=1){
        using var path=Shape(r,radius);
        using var brush=new SolidBrush(fill);g.FillPath(brush,path);
        if(outline.HasValue){using var pen=new Pen(outline.Value,stroke);g.DrawPath(pen,path);}
    }
    public static void Symbol(Graphics g,string symbol,float x,float y,float size,Color color){
        var s=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(size/24,size/24);
        using var pen=new Pen(color,1.9f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        void Line(params PointF[] p)=>g.DrawLines(pen,p);
        void Rect(float x,float y,float w,float h){using var p=Shape(new(x,y,w,h),2);g.DrawPath(pen,p);}
        switch(symbol){
            case "logo":Line(new(3,8),new(20,8),new(15,3));Line(new(21,16),new(4,16),new(9,21));break;
            case "folder":Line(new(2,8),new(2,5),new(9,5),new(12,8),new(22,8),new(22,19),new(2,19),new(2,8),new(12,8));break;
            case "search":g.DrawEllipse(pen,3,3,13,13);g.DrawLine(pen,14,14,21,21);break;
            case "arrow":Line(new(14,5),new(21,12),new(14,19));g.DrawLine(pen,3,12,21,12);break;
            case "upload":Line(new(6,10),new(12,4),new(18,10));g.DrawLine(pen,12,4,12,16);Line(new(3,15),new(3,21),new(21,21),new(21,15));break;
            case "computer":Rect(2,3,20,14);g.DrawLine(pen,12,17,12,21);g.DrawLine(pen,7,21,17,21);break;
            case "phone":Rect(6,2,12,20);g.DrawLine(pen,11,19,13,19);break;
        }
        g.Restore(s);
    }
}

sealed class ActionButton:Button {
    public string Glyph="";
    public float Unit=1;
    bool over,down;
    public ActionButton(string name,string glyph,Color bg,Color fg,Action action){
        Text=name;Glyph=glyph;BackColor=bg;ForeColor=fg;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        Cursor=Cursors.Hand;UseVisualStyleBackColor=false;Click+=(_,_)=>action();DoubleBuffered=true;
    }
    protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){over=down=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        var fill=Enabled?(down?ControlPaint.Dark(BackColor,.12f):over?ControlPaint.Light(BackColor,.18f):BackColor):Style.Edge;
        var color=Enabled?ForeColor:Style.Muted;
        Style.Box(g,new(0,0,Width,Height),10*Unit,fill);
        int gap=Glyph==""?0:(int)(26*Unit);
        var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix;
        int w=TextRenderer.MeasureText(g,Text,Font,Size.Empty,flags).Width;
        int x=(Width-w-gap)/2;
        if(Glyph!="")Style.Symbol(g,Glyph,x,(Height-18*Unit)/2,18*Unit,color);
        TextRenderer.DrawText(g,Text,Font,new Rectangle(x+gap,0,w+2,Height),color,flags);
        if(Focused&&ShowFocusCues){using var path=Style.Shape(new(4,4,Width-8,Height-8),7*Unit);using var pen=new Pen(color){DashStyle=DashStyle.Dot};g.DrawPath(pen,path);}
    }
}

partial class Dashboard:Form {
    enum ScreenMode {Home,Hosting,Joining,Paired}
    ScreenMode mode;
    readonly ActionButton folder,host,find,join,send,stop;
    readonly TextBox address=new(){BorderStyle=BorderStyle.None,BackColor=Color.White,PlaceholderText="Enter PC address",AccessibleName="Host IPv4 address",MaxLength=15};
    readonly ContextMenuStrip choices=new();
    readonly ToolTip tip=new();
    string local="",remote="",notice="",transfer="";
    bool warning,hover,arranging,searching;
    int scanVersion;
    float unit=1,left,width,top,block;
    Link? current;
    CancellationTokenSource? scan;
    Font? buttonFont,fieldFont;
    readonly List<Rectangle> regions=new();
    readonly List<string> clipped=new();

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
    public Dashboard(){
        Text="DropLink";BackColor=Style.Paper;ForeColor=Style.Ink;
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterScreen;DoubleBuffered=true;
        SetStyle(ControlStyles.ResizeRedraw,true);
        using(var bmp=new Bitmap(64,64)){
            using var g=Graphics.FromImage(bmp);g.SmoothingMode=SmoothingMode.AntiAlias;
            Style.Box(g,new(0,0,64,64),16,Style.Ink);Style.Symbol(g,"logo",9,9,46,Style.Mint);
            var h=bmp.GetHicon();Icon=(Icon)Icon.FromHandle(h).Clone();DestroyIcon(h);
        }
        folder=new("Received files","folder",Style.Paper,Style.Ink,OpenFolder);
        host=new("Start hosting","arrow",Style.Mint,Style.Ink,()=>Connect(null));
        find=new("Find PCs","search",Style.Soft,Style.Blue,Discover);
        join=new("Connect","",Style.Blue,Color.White,Join);
        send=new("Choose files","upload",Style.Blue,Color.White,ChooseFiles);
        stop=new("Disconnect","",Color.FromArgb(47,65,91),Color.White,()=>{current?.Dispose();Idle("Disconnected");});
        Controls.AddRange([folder,host,find,address,join,send,stop]);
        for(int i=0;i<Controls.Count;i++)Controls[i].TabIndex=i;
        address.Enter+=(_,_)=>Invalidate();address.Leave+=(_,_)=>Invalidate();
        address.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Join();}};
        AllowDrop=true;
        DragEnter+=(_,e)=>{hover=mode==ScreenMode.Paired&&send.Enabled&&e.Data?.GetDataPresent(DataFormats.FileDrop)==true;
            e.Effect=hover?DragDropEffects.Copy:DragDropEffects.None;Invalidate();};
        DragLeave+=(_,_)=>{hover=false;Invalidate();};
        DragDrop+=(_,e)=>{hover=false;Invalidate();if(e.Data?.GetData(DataFormats.FileDrop) is string[] files)Send(files.Where(File.Exists).ToArray());};
        FormClosing+=(_,_)=>{scan?.Cancel();current?.Dispose();};
        FormClosed+=(_,_)=>{tip.Dispose();choices.Dispose();buttonFont?.Dispose();fieldFont?.Dispose();};
        local=Link.Ips().FirstOrDefault()?.ToString()??"No network";
        var scale=DeviceDpi/96f;
        ClientSize=new((int)(680*scale),(int)(536*scale));
        MinimumSize=SizeFromClientSize(new((int)(520*scale),(int)(464*scale)));
        DpiChanged+=(_,e)=>{float s=e.DeviceDpiNew/96f;MinimumSize=SizeFromClientSize(new((int)(520*s),(int)(464*s)));};
        Resize+=(_,_)=>Arrange();
        Shown+=(_,_)=>Arrange();
        Idle("");
    }
    int Px(float v)=>(int)Math.Round(v*unit);
    Rectangle R(float x,float y,float w,float h)=>Rectangle.FromLTRB(Px(x),Px(y),Px(x+w),Px(y+h));
    void Arrange(float? forced=null){
        if(arranging||WindowState==FormWindowState.Minimized||ClientSize.Width<200||ClientSize.Height<200)return;
        arranging=true;
        try{
            unit=forced??DeviceDpi/96f;
            unit=Math.Min(unit,Math.Min(ClientSize.Width/520f,ClientSize.Height/464f));
            float w=ClientSize.Width/unit,h=ClientSize.Height/unit;
            width=Math.Min(790,w-(w<600?40:64));left=(w-width)/2;
            float full=Math.Min(578,h);
            top=(h-full)/2+16;
            block=(full-146)/2;
            float first=top+62,second=first+block+16;
            bool home=mode==ScreenMode.Home,paired=mode==ScreenMode.Paired;
            if(buttonFont==null||Math.Abs(buttonFont.Size-unit*15)>.01){
                var old=buttonFont;var oldField=fieldFont;
                buttonFont=Style.Type(15*unit,true);fieldFont=Style.Type(16*unit);
                foreach(var b in Controls.OfType<ActionButton>()){b.Font=buttonFont;b.Unit=unit;}
                address.Font=fieldFont;old?.Dispose();oldField?.Dispose();
            }
            void Place(Control c,bool show,float x,float y,float width,float height){
                c.Visible=show;if(show)c.Bounds=R(x,y,width,height);
            }
            Place(folder,true,left+width-158,top,158,42);
            Place(host,home,left+24,first+block-62,170,42);
            Place(find,home,left+width-150,second+18,126,38);
            Place(join,home,left+width-146,second+block-68,122,46);
            Place(address,home,left+66,second+block-45-address.PreferredHeight/unit/2,width-240,address.PreferredHeight/unit);
            Place(stop,!home,left+width-164,first+26,140,42);
            Place(send,paired,left+(width-178)/2,first+block+76,178,46);
            Invalidate();
        }finally{arranging=false;}
    }
    void Notice(string text,bool error=false){
        notice=text;warning=error;AccessibleDescription=text;tip.SetToolTip(this,text);Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(width==0)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        regions.Clear();clipped.Clear();
        float x=left,y=top+62,w=width,b=block,z=y+b+16;
        var white=Color.White;var pale=Color.FromArgb(194,211,232);
        void Box(float l,float t,float a,float h,float radius,Color color,Color? edge=null){
            Style.Box(g,R(l,t,a,h),radius*unit,color,edge,unit);
        }
        void Glyph(string name,float l,float t,float size,Color color)=>Style.Symbol(g,name,l*unit,t*unit,size*unit,color);
        void TextAt(string text,float l,float t,float a,float h,float size,Color color,bool bold=false,bool center=false,bool ellipsis=false){
            var rect=R(l,t,a,h);regions.Add(rect);
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
            if(center)flags|=TextFormatFlags.HorizontalCenter;
            using var font=Style.Type(size*unit,bold);
            var natural=TextRenderer.MeasureText(g,text,font,Size.Empty,flags);
            if((!ellipsis&&natural.Width>rect.Width)||natural.Height>rect.Height)clipped.Add(text);
            TextRenderer.DrawText(g,text,font,rect,color,flags);
        }
        Box(x,top,42,42,12,Style.Ink);Glyph("logo",x+7,top+7,28,Style.Mint);
        TextAt("DropLink",x+54,top,172,42,25,Style.Ink,true);
        void Radar(float cx,float cy,float radius){
            var state=g.Save();g.TranslateTransform(cx*unit,cy*unit);g.ScaleTransform(unit*radius/86,unit*radius/86);
            foreach(int r in new[]{82,61,40}){
                using var pen=new Pen(Color.FromArgb(53,Style.Mint),1.2f);g.DrawEllipse(pen,-r,-r,r*2,r*2);
            }
            Style.Box(g,new(-29,-29,58,58),18,Style.Mint);Style.Symbol(g,"computer",-16,-16,32,Style.Ink);
            Style.Box(g,new(31,-52,32,32),10,Color.FromArgb(59,84,113));Style.Symbol(g,"phone",37,-46,20,white);
            using var dot=new SolidBrush(Style.Mint);g.FillEllipse(dot,-61,17,8,8);g.FillEllipse(dot,29,50,6,6);
            g.Restore(state);
        }
        if(mode==ScreenMode.Home){
            Box(x,y,w,b,20,Style.Ink);
            TextAt("Host a session",x+24,y+17,w-194,35,24,white,true);
            TextAt("This PC   /   "+local,x+24,y+55,w-194,25,16,pale);
            Radar(x+w-93,y+b/2,Math.Min(86,b/2-7));
            Box(x,z,w,b,20,white,Style.Edge);
            TextAt("Join a PC",x+24,z+17,w-192,37,22,Style.Ink,true);
            TextAt("Find a nearby PC or enter its IP address.",x+24,z+60,w-48,23,15,Style.Muted);
            Box(x+24,z+b-68,w-182,46,10,white,address.Focused?Style.Blue:Style.Edge);
            Glyph("computer",x+37,z+b-55,20,Style.Muted);
        }else{
            bool paired=mode==ScreenMode.Paired,hosting=mode==ScreenMode.Hosting;
            Box(x,y,w,94,18,Style.Ink);
            TextAt(paired?"Connected":hosting?"Hosting":"Connecting",x+24,y+13,w-208,35,22,white,true);
            TextAt(hosting?"This PC   /   "+local:remote,x+24,y+48,w-208,28,16,Style.Mint);
            float card=y+110,mid=y+b;
            Box(x,card,w,b*2+16-110,20,hover?Style.Soft:white,hover?Style.Blue:Style.Edge);
            if(paired){
                TextAt(hover?"Release to send":"Drop files here",x+12,mid-1,w-24,37,24,Style.Ink,true,true);
                TextAt("Or select files from this PC",x+12,mid+41,w-24,23,15,Style.Muted,false,true);
            }else{
                Box(x+w/2-23,mid-15,46,46,14,Style.Soft);Glyph("computer",x+w/2-13,mid-5,26,Style.Blue);
                TextAt(hosting?"Waiting for a device":"Connecting to the host",x+12,mid+40,w-24,36,23,Style.Ink,true,true);
                TextAt(hosting?"Open DropLink on the other device and find this PC.":"Compare the pairing codes when prompted.",x+12,mid+79,w-24,27,15,Style.Muted,false,true);
            }
        }
        var note=transfer.Length>0?transfer:notice;
        if(note.Length==0)note="Use the same Wi-Fi or Ethernet network on both devices.";
        TextAt(note,x+4,z+b+10,w-8,29,14,warning?Color.FromArgb(166,50,41):Style.Muted,false,true,true);
    }
    void OpenFolder(){
        try{
            var path=current?.Folder??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads","DropLink");
            Directory.CreateDirectory(path);Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }catch(Exception){Notice("Could not open Downloads\\DropLink.",true);}
    }
    void Idle(string message,bool error=false){
        current=null;mode=ScreenMode.Home;send.Enabled=false;hover=false;transfer="";
        Notice(message,error);Arrange();
    }
    async void Discover(){
        if(searching)return;
        var request=++scanVersion;searching=true;find.Enabled=false;Notice("Looking for nearby PCs…");
        using var timeout=scan=new CancellationTokenSource(2200);
        var found=new HashSet<string>();
        try{
            using var udp=new UdpClient(0){EnableBroadcast=true};
            await udp.SendAsync(Link.Beacon,new IPEndPoint(IPAddress.Broadcast,Link.Port));
            while(!timeout.IsCancellationRequested){
                var result=await udp.ReceiveAsync(timeout.Token);
                var a=result.RemoteEndPoint.Address;
                if(result.Buffer.SequenceEqual(Link.Beacon)&&Link.Private(a))found.Add(a.ToString());
            }
        }catch(OperationCanceledException){}
        catch(SocketException){if(current==null&&!IsDisposed)Notice("Discovery unavailable. Enter the IP address manually.",true);return;}
        finally{scan=null;searching=false;if(!IsDisposed)find.Enabled=true;}
        if(current!=null||IsDisposed||request!=scanVersion)return;
        void Pick(string a){address.Text=a;join.Focus();Notice("PC found. Select Connect to pair.");}
        if(found.Count==0){Notice("No PCs found. Start hosting on the other PC or enter its IP address.");address.Focus();}
        else if(found.Count==1)Pick(found.First());
        else{
            choices.Items.Clear();foreach(string a in found)choices.Items.Add(a,null,(_,_)=>Pick(a));
            Notice("Select a nearby PC.");choices.Show(find,0,find.Height);
        }
    }
    void Join(){
        if(IPAddress.TryParse(address.Text.Trim(),out var a)&&Link.Private(a))Connect(a);
        else{Notice("Enter the host's private IPv4 address, for example 192.168.1.10.",true);address.Focus();}
    }
    async void Connect(IPAddress? dest){
        if(current!=null)return;
        scanVersion++;scan?.Cancel();
        local=Link.Ips().FirstOrDefault()?.ToString()??"No network";
        var l=current=new Link();
        mode=dest==null?ScreenMode.Hosting:ScreenMode.Joining;remote=dest?.ToString()??"";
        stop.Text="Cancel";Notice("Only approve devices you recognize.");Arrange();
        void Ui(Action a){if(IsHandleCreated&&!IsDisposed)BeginInvoke(()=>{if(current==l)a();});}
        l.Ask=text=>(bool)Invoke(()=>current==l&&MessageBox.Show(this,text,"DropLink",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes);
        l.Log=s=>Ui(()=>{
            if(s.StartsWith("Connected to "))remote=s["Connected to ".Length..];
            else if(s.StartsWith("Pairing with "))Notice("Compare the pairing codes on both devices.");
            else Notice(s);
        });
        l.Progress=s=>Ui(()=>{transfer=s;Invalidate();});
        l.Ready=()=>Ui(()=>{mode=ScreenMode.Paired;send.Enabled=true;stop.Text="Disconnect";Notice("Each incoming file needs your approval.");Arrange();});
        string message="Disconnected";bool error=false;
        try{await Task.Run(()=>l.Run(dest));}
        catch(EndOfStreamException){message="The other device disconnected.";}
        catch(Exception e){
            error=true;
            message=e is SocketException {SocketErrorCode:SocketError.AddressAlreadyInUse}?"This PC is already hosting. Close the other session first.":
                mode==ScreenMode.Paired?"Connection lost. Reconnect to continue.":"Could not pair. Check the host address and network, then try again.";
        }
        finally{l.Dispose();if(current==l&&!IsDisposed)Idle(message,error);}
    }
    void ChooseFiles(){
        using var d=new OpenFileDialog{Multiselect=true,Title="Choose files to send"};
        if(d.ShowDialog(this)==DialogResult.OK)Send(d.FileNames);
    }
    async void Send(string[] paths){
        var l=current;if(l==null||!send.Enabled)return;
        if(paths.Length==0){Notice("Choose individual files to send.",true);return;}
        send.Enabled=false;
        try{await Task.Run(()=>l.Send(paths));}
        catch(Exception){if(current==l)Idle("Transfer stopped. Check the file and reconnect.",true);l.Dispose();}
        finally{if(current==l)send.Enabled=true;}
    }
    [STAThread] static void Main(string[] args){
        ApplicationConfiguration.Initialize();
        using var app=new Dashboard();
#if DEBUG
        if(args.Contains("--layouts")){app.CheckLayouts();return;}
#endif
        Application.Run(app);
    }
}

