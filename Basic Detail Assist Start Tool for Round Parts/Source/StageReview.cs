using System;
using System.Drawing;
using System.Windows.Forms;

namespace BasicDetailAssist {
 public enum ReviewChoice { Stop, Recheck, Approve }

 public sealed class StageReview {
  public int Number;
  public string Title, Instructions, Output, Notice;
  public bool Last;

  internal bool AwaitApproval(Func<StageReview,ReviewChoice> show, Action save, Action verify) {
   string initialNotice=Notice;
   while(true){
    ReviewChoice choice=show(this);
    save();
    if(choice==ReviewChoice.Stop)return false;
    try { verify(); Notice=initialNotice; }
    catch(Exception ex){Notice=initialNotice+"\r\n\r\n"+N.Error(ex);continue;}
    if(choice==ReviewChoice.Approve)return true;
   }
  }
 }

 internal sealed class StageDialog : Form {
  internal ReviewChoice Choice { get; private set; }
  internal StageDialog(StageReview stage) {
   Text = Branding.ProductName + " — stage " + stage.Number;
   Branding.Apply(this);
   Font = new Font("Segoe UI", 10);
   StartPosition = FormStartPosition.CenterParent;
   FormBorderStyle = FormBorderStyle.FixedDialog;
   MaximizeBox = MinimizeBox = false;
   ClientSize = new Size(620, 340);
   var panel = new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(16), ColumnCount=1, RowCount=5 };
   panel.Controls.Add(new Label { Text="Stage "+stage.Number+"   "+stage.Title, AutoSize=true, Font=new Font(Font,FontStyle.Bold) });
   panel.Controls.Add(new Label { Text=stage.Instructions, Dock=DockStyle.Fill, AutoEllipsis=true });
   panel.Controls.Add(new TextBox { Text=stage.Notice, Multiline=true, ReadOnly=true,
    Dock=DockStyle.Fill, ScrollBars=ScrollBars.Vertical, TabStop=false });
   panel.Controls.Add(new TextBox { Text=stage.Output, ReadOnly=true, Dock=DockStyle.Fill, TabStop=false });
   var buttons = new FlowLayoutPanel { Dock=DockStyle.Fill, AutoSize=true, FlowDirection=FlowDirection.RightToLeft };
   AddButton(buttons,stage.Last?"Approve and finish":"Approve and continue",ReviewChoice.Approve);
   AddButton(buttons,"Save edits and review again",ReviewChoice.Recheck);
   AddButton(buttons,"Stop here",ReviewChoice.Stop);
   panel.Controls.Add(buttons);
   panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   panel.RowStyles.Add(new RowStyle(SizeType.Absolute,64));
   panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   Controls.Add(panel);
  }
  void AddButton(FlowLayoutPanel panel,string text,ReviewChoice choice) {
   var button=new Button { Text=text, AutoSize=true, Margin=new Padding(4,10,4,2) };
   button.Click+=(sender,e)=>{Choice=choice;Close();};
   panel.Controls.Add(button);
   if(choice==ReviewChoice.Stop)CancelButton=button;
  }
  internal static ReviewChoice Review(StageReview stage) {
   using(var dialog=new StageDialog(stage)){dialog.ShowDialog();return dialog.Choice;}
  }
 }
}
