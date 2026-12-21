partial class Desk {
    internal sealed record LocalItem(string Label,string Path,Episode? Video){
        public override string ToString()=>Label;
    }
    internal static LocalItem[] FolderItems(IEnumerable<Episode> episodes,string relative){
        string prefix=relative.Length==0?"":relative+Path.DirectorySeparatorChar;
        var children=new Dictionary<string,LocalItem>(StringComparer.OrdinalIgnoreCase);
        foreach(var ep in episodes){
            if(ep.Job is not {Local:true} job)continue;
            string path=job.FileName.Replace('/','\\');
            if(Path.IsPathRooted(path)||path.Split('\\').Any(p=>p is "" or "." or "..")||
                !path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
            string tail=path[prefix.Length..];
            int i=tail.IndexOf('\\');
            var row=i<0?new LocalItem(tail,path,ep):new LocalItem(tail[..i],prefix+tail[..i],null);
            children.TryAdd(row.Path,row);
        }
        return children.Values.OrderBy(x=>x.Video!=null).ThenBy(x=>x.Video?.Number)
            .ThenBy(x=>x.Label,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    void BrowseLocal(string id,string name){
        var episodes=Episodes().Where(e=>e.Id==id&&e.Job?.Local==true).ToArray();
        if(episodes.Length==0)return;
        string root=episodes[0].Job!.Folder;
        using var f=Dialog("本地视频",686,468);
        var location=Say(f,name,121,16,540,36,true);
        var list=Put(f,new OrderList{AccessibleName="文件夹与视频",IntegralHeight=false,BackColor=paper,ForeColor=ink,
            BorderStyle=BorderStyle.None,DrawMode=DrawMode.OwnerDrawFixed},22,66,642,260);
        var spec=Say(f,"",24,334,634,32,true);
        var detail=Say(f,"",24,370,634,28);
        using var tip=new ToolTip{ShowAlways=true};
        string relative="";
        SoftButton up=null!;
        up=Command(f,"上一级",22,16,90,()=>Navigate(Path.GetDirectoryName(relative)??""));
        string Current()=>Path.Combine(root,relative);
        Command(f,"打开目录",22,412,126,()=>{if(Directory.Exists(Current()))OpenDownloadFolder(Current());else detail.Text="目录已移动";});
        Command(f,"关闭",540,412,124,f.Close);
        void Describe(){
            if(list.SelectedItem is not LocalItem row){spec.Text=detail.Text="";return;}
            if(row.Video is {} ep){
                var tags=PlaybackInfo(ep);
                spec.Text=tags.Main;detail.Text=tags.Detail;
            }else{spec.Text=row.Label;detail.Text="文件夹";}
            tip.SetToolTip(spec,row.Path);
        }
        void Navigate(string path){
            string previous=relative;
            relative=path;
            up.Enabled=path.Length>0;
            location.Text=path.Length==0?name:name+"  /  "+path.Replace("\\","  /  ");
            tip.SetToolTip(location,Current());
            list.BeginUpdate();
            try{
                list.Items.Clear();
                var rows=FolderItems(episodes,path);
                list.Items.AddRange(rows);
                if(rows.Length>0)list.SelectedIndex=Math.Max(0,Array.FindIndex(rows,r=>r.Path==previous));
            }finally{list.EndUpdate();}
            Describe();list.Focus();
        }
        async void ActivateRow(int i){
            if(i<0||i>=list.Items.Count||list.Items[i] is not LocalItem row)return;
            list.SelectedIndex=i;
            if(row.Video==null){Navigate(row.Path);return;}
            if(!await Play(row.Video.Hash)&&!f.IsDisposed)detail.Text=status.Text;
        }
        list.DrawItem+=(_,e)=>{
            if(e.Index<0||e.Index>=list.Items.Count||list.Items[e.Index] is not LocalItem row)return;
            int U(int n)=>list.LogicalToDeviceUnits(n);
            bool active=e.State.HasFlag(DrawItemState.Selected);
            var box=Rectangle.Inflate(e.Bounds,-U(2),-U(2));
            var fill=active?mint:soft;
            Glass.Pane(e.Graphics,box,U(8),fill,fill,fill);
            Glass.Glyph(e.Graphics,row.Video==null?"\uE8B7":"\uE768",box.Left+U(21),box.Top+box.Height/2,U(16),accent);
            TextRenderer.DrawText(e.Graphics,row.Label,list.Font,new Rectangle(box.Left+U(42),box.Top,Math.Max(0,box.Width-U(52)),box.Height),
                active?accent:ink,TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        };
        list.SelectedIndexChanged+=(_,_)=>Describe();
        list.MouseClick+=(_,e)=>{if(e.Button==MouseButtons.Left)ActivateRow(list.IndexFromPoint(e.Location));};
        list.KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;ActivateRow(list.SelectedIndex);}
            if(e.KeyCode==Keys.Back&&up.Enabled){e.SuppressKeyPress=true;up.PerformClick();}
        };
        ScaleDialog(f);
        f.Load+=(_,_)=>{list.ItemHeight=list.LogicalToDeviceUnits(43);Navigate("");};
        if(testing)f.Opacity=0;
        f.ShowDialog(this);
    }
}
