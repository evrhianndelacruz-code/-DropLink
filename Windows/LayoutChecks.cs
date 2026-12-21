#if DEBUG
partial class Dashboard {
    void CheckLayouts(){
        var path=Path.GetFullPath("../Tests/Layouts");Directory.CreateDirectory(path);
        var issues=new List<string>();int count=0;
        using(var stream=File.Create("DropLink.ico"))Icon!.Save(stream);
        MinimumSize=Size.Empty;
        ShowInTaskbar=false;Opacity=0;Show();
        foreach(float scale in new[]{1f,1.25f,1.5f,1.75f,2f})
        foreach(var (w,h) in new[]{(520,464),(580,480),(680,536),(900,650),(1200,800)})
        foreach(ScreenMode m in Enum.GetValues<ScreenMode>()){
            mode=m;remote=local="192.168.100.200";stop.Text=m==ScreenMode.Paired?"Disconnect":"Cancel";
            send.Enabled=true;address.Text="192.168.100.200";
            ClientSize=new((int)(w*scale),(int)(h*scale));Arrange(scale);
            string key=$"{w}-{m}-{scale}";
            if(m==ScreenMode.Home&&w==680){address.Text="";local=Link.Ips().FirstOrDefault()?.ToString()??"No network";}
            if(m==ScreenMode.Paired)transfer="Sending   64%   ·   Holiday photos.zip";
            else transfer="";
            using var bmp=new Bitmap(Width,Height);
            DrawToBitmap(bmp,new Rectangle(Point.Empty,Size));
            if((w==520||w==680)&&scale==1||w==520&&scale==1.5f)bmp.Save(Path.Combine(path,key+".png"));
            foreach(var c in Controls.Cast<Control>().Where(c=>c.Visible)){
                regions.Add(c.Bounds);
                if(c is ActionButton btn){
                    var text=TextRenderer.MeasureText(c.Text,c.Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
                    if(text.Width+(btn.Glyph==""?0:26*unit)>c.Width||text.Height>c.Height)clipped.Add(c.Text);
                }
            }
            var upper=R(left,top+62,width,m==ScreenMode.Home?block:94);
            var lower=m==ScreenMode.Home?R(left,top+62+block+16,width,block):R(left,top+172,width,block*2-94);
            if(upper.IntersectsWith(lower)||!ClientRectangle.Contains(upper)||!ClientRectangle.Contains(lower))issues.Add(key+" panel bounds");
            foreach(var c in new Control[]{host,find,join,address,send,stop})
                if(c.Visible&&!(c==host||c==stop?upper:lower).Contains(c.Bounds))issues.Add(key+" wrong panel "+c.Text);
            foreach(var t in clipped)issues.Add(key+" clipping "+t);
            for(int i=0;i<regions.Count;i++){
                if(!ClientRectangle.Contains(regions[i]))issues.Add(key+" outside "+regions[i]);
                for(int j=0;j<i;j++)if(regions[i].IntersectsWith(regions[j]))issues.Add(key+" overlap "+regions[i]+" "+regions[j]);
            }
            count++;
        }
        File.WriteAllLines(Path.Combine(path,"check.txt"),new[]{$"{count} layouts, {issues.Count} issues"}.Concat(issues));
        Close();
    }
}
#endif

