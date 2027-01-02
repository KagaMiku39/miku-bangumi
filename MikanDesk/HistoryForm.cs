partial class Desk {
    sealed class HistoryForm:Form {
        readonly TextBox input=new(){MaxLength=150,PlaceholderText="输入片名或篇章，Enter 搜索",AccessibleName="历季关键词"};
        readonly Label status=new(){TextAlign=ContentAlignment.MiddleLeft};
        readonly TextBox detail=new(){ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,AccessibleName="完整标题和来源"};
        readonly DataGridView table=new(){ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
            AllowUserToResizeRows=false,RowHeadersVisible=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,
            EnableHeadersVisualStyles=false,BorderStyle=BorderStyle.None,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,AccessibleName="历季搜索结果"};
        readonly Button go=new(){Text="搜索历季"},special=new(){Text="近期特别篇"},retry=new(){Text="重试"},more=new(){Text="蜜柑网页"};
        readonly Func<Airing[]> current;
        readonly Func<int> season;
        readonly Desk desk;
        CancellationTokenSource? active;
        bool recent;
        internal HistoryForm(Desk owner,Func<Airing[]> rows,Func<int> quarter){
            (desk,current,season)=(owner,rows,quarter);
            Font=owner.Font;StartPosition=FormStartPosition.CenterParent;KeyPreview=true;
            Text="历季与近期特别篇 · 只读";
            Controls.AddRange([input,go,special,retry,more,status,table,detail]);
            foreach(var (name,width) in new[]{("来源",19),("片名 / 发布标题",39),("日期 / 季度",26),("说明",26)}){
                table.Columns.Add(new DataGridViewTextBoxColumn{HeaderText=name,FillWeight=width,SortMode=DataGridViewColumnSortMode.NotSortable});
            }
            table.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            table.RowTemplate.Height=Font.Height+LogicalToDeviceUnits(12);
            table.CurrentCellChanged+=(_,_)=>{
                if(table.CurrentRow?.Tag is HistoryHit hit)detail.Text=$"{hit.Title}\r\n{hit.Source}  ·  {hit.When}  ·  {hit.Note}";
            };
            table.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;detail.Focus();}};
            KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;Close();}};
            input.KeyDown+=(_,e)=>{
                if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Search(input.Text.Trim(),false);}
            };
            go.Click+=(_,_)=>Search(input.Text.Trim(),false);
            special.Click+=(_,_)=>Search("",true);
            retry.Click+=(_,_)=>Search(input.Text.Trim(),recent);
            more.Click+=(_,_)=>{
                try{desk.OpenCalendarLink("https://mikanani.me/Home/Search?searchstr="+Uri.EscapeDataString(input.Text.Trim()));}
                catch(Exception ex)when(ex is not OutOfMemoryException){status.Text="无法打开蜜柑，请检查浏览器";}
            };
            input.TextChanged+=(_,_)=>ResetResults();
            Disposed+=(_,_)=>active?.Cancel();
            Activated+=(_,_)=>Colors();
            ClientSizeChanged+=(_,_)=>Arrange();
            MinimumSize=LogicalToDeviceUnits(new Size(740,440));ClientSize=LogicalToDeviceUnits(new Size(930,540));
            Colors();ResetResults();
        }
        void Colors(){
            BackColor=table.BackgroundColor=paper;ForeColor=ink;
            foreach(Control c in new Control[]{input,detail,go,special,retry,more}){
                c.BackColor=c==go?mint:soft;c.ForeColor=ink;
                if(c is Button b){b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;}
            }
            table.GridColor=soft;
            table.ColumnHeadersDefaultCellStyle=new(){BackColor=soft,ForeColor=ink,SelectionBackColor=soft,SelectionForeColor=ink};
            table.DefaultCellStyle=new(){BackColor=paper,ForeColor=ink,SelectionBackColor=mint,SelectionForeColor=ink};
        }
        void Arrange(){
            int U(int v)=>LogicalToDeviceUnits(v);
            int w=ClientSize.Width-U(28),h=ClientSize.Height;
            if(w<U(480)||h<U(240))return;
            int x=U(14)+w;
            foreach(var b in new[]{more,retry,special,go}){
                x-=U(b==special?116:96);
                b.SetBounds(x,U(12),U(b==special?110:90),U(34));
            }
            input.SetBounds(U(14),U(16),x-U(20),input.PreferredHeight);
            status.SetBounds(U(14),U(49),w,U(54));
            table.SetBounds(U(14),U(106),w,h-U(198));
            detail.SetBounds(U(14),h-U(84),w,U(72));
        }
        void ResetResults(){
            active?.Cancel();active=null;table.Rows.Clear();detail.Clear();
            retry.Enabled=false;more.Enabled=input.Text.Trim()!="";go.Enabled=more.Enabled;
            status.Text="搜索本地排期、Bangumi 条目与蜜柑发布（非番剧条目） · 旧季请先在主表选择季度";
        }
        internal async void Search(string value,bool specials){
            ResetResults();recent=specials;input.Text=specials?"":value;
            if(!specials&&value==""){input.Focus();return;}
            if(!specials){input.Focus();input.SelectAll();}
            var rows=current();int q=season();
            var today=DateOnly.FromDateTime(DateTime.Today);
            using var cts=active=new();
            var token=cts.Token;
            var names=specials?new[]{"Bangumi"}:new[]{"本地","Bangumi","蜜柑"};
            var pages=new HistoryPage?[names.Length];
            var states=names.Select(n=>"正在搜索 "+n).ToArray();
            int failed=0;
            async Task Load(int i){
                try{
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(18));
                    var ct=timeout.Token;
                    pages[i]=await Task.Run(async ()=>{
                        if(names[i]=="本地")return HistoryHit.Local(rows,q,value,ct);
                        if(desk.testing)return new HistoryPage([]);
                        if(names[i]=="Bangumi")return await BangumiInfo.History(specials?"":value,today,ct);
                        return HistoryHit.Releases(await DirectHttp.GetByteArrayAsync(PublicMikanSearch(value),ct));
                    },ct);
                    if(token.IsCancellationRequested)return;
                    var page=pages[i]!;
                    if(specials){
                        var existing=rows.Select(x=>HistoryHit.Key(x.Name)).ToHashSet();
                        page.Rows.RemoveAll(x=>existing.Contains(HistoryHit.Key(x.Title)));
                    }
                    states[i]=$"{names[i]} {page.Rows.Count} {page.Notice}";
                }catch(Exception ex)when(ex is not OutOfMemoryException){
                    if(token.IsCancellationRequested)return;
                    failed++;states[i]=names[i]+(ex is OperationCanceledException?"超时":"失败");
                }
                if(active!=cts)return;
                Display(pages,states,failed,specials);
            }
            status.Text=string.Join(" · ",states);
            await Task.WhenAll(Enumerable.Range(0,names.Length).Select(Load));
            if(active==cts)active=null;
        }
        internal void Display(HistoryPage?[] pages,string[] states,int failed,bool specials){
            string? selected=(table.CurrentRow?.Tag as HistoryHit)?.Id;
            table.Rows.Clear();detail.Clear();
            foreach(var page in pages){
                if(page==null)continue;
                foreach(var hit in page.Rows){
                    var row=table.Rows[table.Rows.Add(hit.Source,hit.Title,hit.When,hit.Note)];
                    row.Tag=hit;
                    if(hit.Id==selected)table.CurrentCell=row.Cells[1];
                }
            }
            if(table.CurrentRow?.Tag is HistoryHit first)detail.Text=$"{first.Title}\r\n{first.Source}  ·  {first.When}  ·  {first.Note}";
            bool done=pages.Count(p=>p!=null)+failed==pages.Length;
            retry.Enabled=done;
            string summary=failed==pages.Length?"全部来源失败":failed>0?
                (done&&pages[0]!=null&&failed==2?"仅本地 · 联网来源失败":"部分来源失败"):
                done&&table.Rows.Count==0?"暂无匹配":"";
            string hint=specials?"近 7 天首播 / 特别篇 · 已排除主表同名项":
                done&&table.Rows.Count==0?"可打开蜜柑网页，或先在主表加载旧季再搜":"蜜柑发布非番剧条目 · 无可靠关联时不推断篇章";
            status.Text=string.Join(" · ",new[]{summary}.Concat(states).Where(x=>x!=""))+"\r\n"+hint;
        }
    }
}
