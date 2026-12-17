using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Hammill.DimensionStyleCycle;

namespace Hammill.MacroLauncher
{
    internal sealed class MacroFoldersForm : Form
    {
        private readonly MacroFolders folders;
        private readonly TextBox local = new TextBox { Name="LocalFolder" }, shared = new TextBox { Name="SharedFolder" };
        private readonly CheckBox direct = new CheckBox { Name="RunShared", Dock=DockStyle.Fill,
            Text="Run macros directly from the shared network folder, including subfolders" };
        private readonly Control localRow;
        private readonly ListView macros = new ListView { Name="MacroPreview", Dock=DockStyle.Fill, View=View.Details,
            FullRowSelect=true, MultiSelect=false, HeaderStyle=ColumnHeaderStyle.Nonclickable, ShowItemToolTips=true };
        private readonly Label count = new Label();
        private readonly Label[] states = { new Label(), new Label(), new Label() };
        private readonly string[] files = { "Hammill.DimensionStyles.txt", SubfixSequence.FileName, MissingStyleImport.MasterName };
        private readonly TextBox notices = new TextBox { Name="Notices", Multiline=true, ReadOnly=true, Dock=DockStyle.Fill,
            BorderStyle=BorderStyle.None, ScrollBars=ScrollBars.Vertical, BackColor=Color.White, ForeColor=Color.DarkSlateGray };
        private readonly Button save = ActionButton("Save"), cancel = ActionButton("Cancel"), refresh = ActionButton("Refresh");
        private readonly Font bold, regular;
        private bool saving;
        private int localRevision, sharedRevision;

        private readonly string[] startupNotices;
        internal MacroFoldersForm(MacroFolders folders, MacroCatalog active = null)
        {
            this.folders = folders;
            startupNotices = active == null ? new string[0] : active.Notices.ToArray();
            Text = "Hammill Macro Settings";
            Font = regular = new Font("Segoe UI", 9.5f);
            bold = new Font(Font,FontStyle.Bold);
            BackColor = Color.White;
            ForeColor = Color.FromArgb(30,52,67);
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterParent;
            ShowIcon = false; ShowInTaskbar = false; MinimizeBox = false;
            ClientSize = new Size(785,650); MinimumSize = new Size(730,600);

            var body = new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(18,12,18,12), ColumnCount=1, RowCount=9 };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach (int height in new[]{84,82,33,28,0,43,27,76,48})
                body.RowStyles.Add(new RowStyle(height==0 ? SizeType.Percent : SizeType.Absolute,height==0 ? 100 : height));
            Controls.Add(body);

            local.Text=folders.Local; shared.Text=folders.Shared;
            localRow=FolderRow("Local macro folder",
                "Macro Manager installs here. The ribbon uses local macros when the shared option is off.",local);
            body.Controls.Add(localRow,0,0);
            body.Controls.Add(FolderRow("Shared network folder",
                "Supplies macro updates, Cycle Places and Cycle Subfix lists, and missing dimension styles.",shared),0,1);
            direct.Checked=folders.Direct;
            localRow.Enabled=!direct.Checked;
            direct.Font=bold;
            body.Controls.Add(direct,0,2);

            Heading(count); body.Controls.Add(count,0,3);
            macros.Columns.Add("Macro",216); macros.Columns.Add("Version",80);
            macros.Columns.Add("Source",125); macros.Columns.Add("File",270);
            macros.Resize += delegate {
                if (Disposing || macros.Disposing || macros.Columns.Count<4) return;
                macros.Columns[3].Width=Math.Max(190,macros.ClientSize.Width-
                    macros.Columns[0].Width-macros.Columns[1].Width-macros.Columns[2].Width-22);
            };
            body.Controls.Add(macros,0,4);
            notices.Margin=new Padding(4,4,4,1);
            body.Controls.Add(notices,0,5);
            var configTitle = new Label { Text="Shared configuration" };
            Heading(configTitle); body.Controls.Add(configTitle,0,6);
            var status = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=3, RowCount=3, Margin=Padding.Empty };
            foreach(int width in new[]{42,31,27}) status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,width));
            string[] purpose = { "Cycle Places", "Cycle Subfix", "Missing style import" };
            for(int i=0;i<files.Length;i++)
            {
                status.RowStyles.Add(new RowStyle(SizeType.Percent,33.33f));
                status.Controls.Add(Caption(files[i]),0,i);
                status.Controls.Add(Caption(purpose[i]),1,i);
                states[i].Dock=DockStyle.Fill; states[i].TextAlign=ContentAlignment.MiddleLeft;
                status.Controls.Add(states[i],2,i);
            }
            body.Controls.Add(status,0,7);

            var actions = new TableLayoutPanel { ColumnCount=4, RowCount=1, Dock=DockStyle.Fill, Margin=Padding.Empty, Padding=new Padding(0,9,0,0) };
            foreach(int width in new[]{103,0,103,103}) actions.ColumnStyles.Add(new ColumnStyle(width==0?SizeType.Percent:SizeType.Absolute,width==0?100:width));
            actions.Controls.Add(refresh,0,0);
            actions.Controls.Add(Caption("Restart Solid Edge to reload the ribbon."),1,0);
            actions.Controls.Add(save,2,0); actions.Controls.Add(cancel,3,0);
            body.Controls.Add(actions,0,8);
            save.FlatStyle=FlatStyle.Flat; save.BackColor=Color.FromArgb(0,96,140); save.ForeColor=Color.White;
            cancel.DialogResult=DialogResult.Cancel; CancelButton=cancel; AcceptButton=save;
            save.Click += delegate { SaveFolders(); };
            refresh.Click += delegate { RefreshPreview(); };
            local.TextChanged += delegate { InvalidatePreview(); };
            shared.TextChanged += delegate { sharedRevision++; SetStates("Refresh to check"); InvalidatePreview(); };
            direct.CheckedChanged += delegate {
                localRow.Enabled=!direct.Checked;
                if (direct.Checked) local.Text=folders.Local;
                PreviewMacros();
            };
            Shown += delegate { refresh.Focus(); RefreshPreview(); };
            FormClosing += delegate(object sender,FormClosingEventArgs e) { if(saving) e.Cancel=true; };
        }

        protected override void Dispose(bool disposing)
        {
            // A network preview may still be pending when the dialog is
            // dismissed. Invalidate both callbacks before controls are torn down.
            if (disposing) { localRevision++; sharedRevision++; }
            base.Dispose(disposing);
            if(disposing) { bold.Dispose(); regular.Dispose(); }
        }
        private static Button ActionButton(string text)
        { return new Button { Text=text, Name=text, Dock=DockStyle.Fill, UseVisualStyleBackColor=true }; }
        private static Label Caption(string text)
        { return new Label { Text=text, TextAlign=ContentAlignment.MiddleLeft, Dock=DockStyle.Fill, ForeColor=Color.FromArgb(64,79,88) }; }
        private void Heading(Label label)
        { label.Font=bold; label.TextAlign=ContentAlignment.MiddleLeft; label.Dock=DockStyle.Fill; }

        private Control FolderRow(string title, string description, TextBox box)
        {
            var panel = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=2, RowCount=3, Margin=Padding.Empty };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,103));
            foreach(int height in new[]{22,23,35}) panel.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
            var heading=new Label { Text=title }; Heading(heading);
            panel.Controls.Add(heading,0,0); panel.SetColumnSpan(heading,2);
            var help=Caption(description); panel.Controls.Add(help,0,1); panel.SetColumnSpan(help,2);
            box.Anchor=AnchorStyles.Left | AnchorStyles.Right;
            box.AccessibleName=title;
            panel.Controls.Add(box,0,2);
            var browse=ActionButton("Browse..."); browse.AccessibleName="Browse for " + title;
            panel.Controls.Add(browse,1,2);
            browse.Click += delegate {
                using (var dialog=new FolderBrowserDialog { Description=title, SelectedPath=box.Text })
                {
                    if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                    box.Text=dialog.SelectedPath;
                    RefreshPreview();
                }
            };
            return panel;
        }

        private void InvalidatePreview()
        {
            localRevision++; macros.Items.Clear(); count.Text="Refresh to preview this folder"; notices.Clear();
        }

        private void RefreshPreview()
        {
            if (!direct.Checked && !String.IsNullOrWhiteSpace(local.Text) && MacroFolders.Same(local.Text.Trim(),shared.Text.Trim()))
                direct.Checked=true;
            else PreviewMacros();
            PreviewShared();
        }

        // File I/O runs off the Solid Edge thread. Revisions keep a late response
        // from a slow network drive from replacing a more recent selection.
        private async void PreviewMacros()
        {
            int revision=++localRevision;
            bool network=direct.Checked;
            string path=network?shared.Text:local.Text;
            count.Text=network?"Scanning shared folder and subfolders...":"Scanning local folder...";
            macros.Items.Clear(); notices.Clear();
            try
            {
                var result=await Task.Run(()=>MacroCatalog.ScanFolder(MacroCatalog.FullFolder(path,network?"Shared network":"Local macro"),network));
                if (IsDisposed || revision!=localRevision) return;
                count.Text="Ribbon preview  (" + result.Entries.Count + ")";
                macros.BeginUpdate();
                try
                {
                    foreach(var entry in result.Entries)
                    {
                        string relative=entry.Path.Substring(result.Folder.TrimEnd('\\','/').Length+1);
                        var item=new ListViewItem(new[]{entry.Name, String.IsNullOrEmpty(entry.Version)?"-":entry.Version,
                            network?"Shared":entry.Manual?"Manual":"Macro Manager", relative});
                        item.ToolTipText=entry.Path;
                        macros.Items.Add(item);
                    }
                }
                finally { macros.EndUpdate(); }
                var messages = result.Notices.Concat(startupNotices.Except(result.Notices).Select(n=>"At startup: "+n)).ToArray();
                notices.Text=messages.Length>0 ? String.Join("\r\n",messages) : network ?
                    "Use a trusted share. Extract each macro ZIP with its support files into its own subfolder." :
                    "Keep only trusted macro EXEs in this folder. Saving changes the paths without moving files.";
            }
            catch(Exception error) { if(!IsDisposed && revision==localRevision) count.Text=error.Message; }
        }

        private void SetStates(string text)
        { foreach(Label state in states){state.ForeColor=Color.DimGray;state.Text=text;} }

        private async void PreviewShared()
        {
            int revision=++sharedRevision;
            string path=shared.Text;
            SetStates("Checking...");
            try
            {
                var present=await Task.Run(delegate {
                    string folder=MacroCatalog.FullFolder(path,"Shared network");
                    if(!Directory.Exists(folder))return null;
                    return files.Select(name=>File.Exists(Path.Combine(folder,name))).ToArray();
                });
                if(IsDisposed || revision!=sharedRevision) return;
                if(present==null){SetStates("Folder unavailable");return;}
                for(int i=0;i<states.Length;i++)
                {
                    bool fallback=i==2 && File.Exists(Path.Combine(Path.GetDirectoryName(typeof(Addin).Assembly.Location),files[i]));
                    states[i].Text=present[i]?"Found":fallback?"Using bundled copy":"Missing";
                    states[i].ForeColor=present[i]?Color.DarkGreen:fallback?Color.DarkSlateGray:Color.Firebrick;
                }
            }
            catch(Exception) { if(!IsDisposed && revision==sharedRevision) SetStates("Check folder path"); }
        }

        private async void SaveFolders()
        {
            if (saving) return;
            string selectedLocal=local.Text, selectedShared=shared.Text;
            bool network=direct.Checked;
            localRevision++; sharedRevision++;
            saving=true; Enabled=false; UseWaitCursor=true;
            try
            {
                await Task.Run(()=>folders.Save(selectedLocal,selectedShared,network));
                saving=false;
                DialogResult=DialogResult.OK;
            }
            catch(Exception error)
            {
                MessageBox.Show(this,error.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                RefreshPreview();
            }
            finally { saving=false; Enabled=true; UseWaitCursor=false; }
        }
    }
}
