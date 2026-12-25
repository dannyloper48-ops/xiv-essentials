using System.Text.Json.Nodes;

internal static partial class Program
{
    sealed class SetupWindow : Form
    {
        readonly ListView rows=new() { View=View.Details,FullRowSelect=true,HeaderStyle=ColumnHeaderStyle.Nonclickable,BorderStyle=BorderStyle.None };
        readonly ProgressBar total=new(), current=new();
        readonly Button install=new() { Text="Install All",FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(35,93,181),ForeColor=Color.White };
        readonly Label status=new() { Text="Close FFXIV before installing. Existing plugin folders will be kept." };
        bool busy;

        public SetupWindow(string root,List<JsonObject> list)
        {
            Text="XIV Essentials  •  Windows Setup";
            StartPosition=FormStartPosition.CenterScreen;
            Font=new Font("Segoe UI",10);
            BackColor=Color.FromArgb(242,246,252);
            ForeColor=Color.FromArgb(25,43,70);
            ClientSize=new Size(780,650);
            AutoScroll=true;
            MaximizeBox=false;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            void Place(Control c,int x,int y,int width,int height)
            {
                c.SetBounds(x,y,width,height);
                Controls.Add(c);
            }
            Place(new Label { Text="XIV Essentials", Font=new Font("Segoe UI",21,FontStyle.Bold) },24,15,460,46);
            Place(new Label { Text="DALAMUD   /   API 15     •     x64",TextAlign=ContentAlignment.MiddleRight },498,24,254,30);
            Place(new TextBox { Text=root,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=BackColor },28,69,724,25);
            rows.Columns.Add("Plugin",223);
            rows.Columns.Add("Version",113);
            rows.Columns.Add("Provider",250);
            rows.Columns.Add("Status",110);
            foreach(var n in list)
            {
                var item=rows.Items.Add(Field(n,"Name"));
                item.SubItems.Add(Field(n,"AssemblyVersion"));
                item.SubItems.Add(new Uri(Field(n,"DownloadLinkInstall")).Host);
                item.SubItems.Add("");
                if(item.Index%2==1) item.BackColor=Color.FromArgb(247,249,253);
            }
            void Review()
            {
                for(int i=0;i<list.Count;i++)
                    rows.Items[i].SubItems[3].Text=Directory.Exists(Path.Combine(root,Id(list[i])))?"Kept":"Install";
            }
            Review();
            Place(rows,28,98,724,350);
            Place(status,28,464,724,46);
            Place(total,28,518,724,10);
            Place(current,28,534,724,6);
            Place(new Label { Text="Install All approves this batch of third-party plugins, including automation and PlayerSync. Use may risk your account.",UseMnemonic=false },28,563,530,75);
            Place(install,578,563,174,51);
            total.Maximum=list.Count;
            Report=message=>Invoke((Action)(()=>status.Text=message));
            Program.Update=(index,id,state)=>Invoke((Action)(()=>{
                rows.Items[index].SubItems[3].Text=state;
                rows.EnsureVisible(index);
                total.Value=state is "Kept" or "Ready" ? index+1 : state=="Installed" ? list.Count : index;
                current.Value=state switch { "Downloading"=>15,"Checking"=>65,_=>100 };
                status.Text=$"{index+1} / {list.Count}    {id}    •    {state}";
            }));
            FormClosing+=(_,e)=>e.Cancel=busy;
            install.Click+=async (_,_)=>{
                if(install.Text=="Close") { Close(); return; }
                busy=true;
                install.Enabled=false;
                try
                {
                    await Task.Run(()=>Run(root,list));
                    status.Text+="  Check /xlplugins after restarting. Pair PlayerSync separately.";
                    install.Text="Close";
                }
                catch(Exception e)
                {
                    Review();
                    status.Text="Installation stopped. Review the list before retrying.";
                    install.Text="Retry";
                    MessageBox.Show(this,e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
                }
                finally { busy=false; install.Enabled=true; }
            };
        }
    }
}
