using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;

namespace BasicDetailAssist {
 static class Program {
  [STAThread]static int Main(string[] args){
   int result=0;
   Hammill.Automation.SingleInstanceWindow.Run(@"Local\HammillBasicDetailAssistRoundParts",Branding.ProductName,()=>{result=Launch(args);});
   return result;
  }
  static int Launch(string[] args){
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   if(args.Length>0){try{var values=new Dictionary<string,string>();foreach(string a in args){int p=a.IndexOf('=');if(p>0)values[a.Substring(0,p)]=a.Substring(p+1);}
    var o=new Options{Part=values["part"],Drawing=values["dwg"],Detail=values["det"],Description=values.ContainsKey("desc")?values["desc"]:"BODY",Dual=!values.ContainsKey("inch"),ProbeOnly=values.ContainsKey("probe"),Template=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Template","normal (new design).dft")};
    Func<LayoutReview,LayoutDecision> review=null;if(values.ContainsKey("sheet")&&values.ContainsKey("scale")){review=r=>{if(r.Profile.Editing){using(var edit=new ProfileEditDialog(r)){edit.ShowDialog();return edit.Decision;}}if(!r.Profile.Displayed){using(var dlg=new LayoutDialog(r)){dlg.ShowDialog();return dlg.Decision;}}return new LayoutDecision{Action="continue",Settings=new LayoutSettings{Sheet=values["sheet"],MainScale=LayoutDialog.ParseScale(values["scale"]),IsoScale=values.ContainsKey("iso")?LayoutDialog.ParseScale(values["iso"]):.45}};};}
    using(var f=new OleFilter())new Engine(s=>{Console.WriteLine(s);File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-progress.txt"),DateTime.Now.ToString("HH:mm:ss ")+s+Environment.NewLine);},review).Run(o);return 0;
   }catch(Exception e){string msg=e.ToString();Console.Error.WriteLine(msg);File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-error.txt"),msg);return 1;}}
   using(var main=new MainForm())Application.Run(main);return 0;
  }
 }
 public sealed class MainForm:Form {
  TextBox part=new TextBox(),dwg=new TextBox(),det=new TextBox(),desc=new TextBox(),output=new TextBox(),status=new TextBox();CheckBox dual=new CheckBox(),inch=new CheckBox();Button browse=new Button(),create=new Button();bool changing,busy,closeRequested;
  public MainForm(){Text=Branding.ProductName;Branding.Apply(this);ClientSize=new Size(740,540);Font=new Font("Segoe UI",10);StartPosition=FormStartPosition.CenterScreen;MinimumSize=new Size(756,579);MaximumSize=MinimumSize;MaximizeBox=false;
   Controls.Add(Branding.Picture(24,16,48));
   var title=new Label{Text=Branding.ProductName,Font=new Font("Segoe UI",18,FontStyle.Bold),Location=new Point(84,20),Size=new Size(632,38)};Controls.Add(title);
   Controls.Add(new Label{Text="Create a round-part draft and review each saved detailing stage in Solid Edge.",Location=new Point(26,65),Size=new Size(690,25)});
   Label("Part file",24,103);part.SetBounds(24,127,594,28);browse.Text="Browse…";browse.SetBounds(628,125,88,32);browse.Click+=(s,e)=>Browse();Controls.AddRange(new Control[]{part,browse});part.ReadOnly=true;
   dual.Text="Metric [Inch]";dual.Checked=true;dual.SetBounds(24,174,180,28);inch.Text="Inch only";inch.SetBounds(224,174,180,28);Controls.AddRange(new Control[]{dual,inch});dual.CheckedChanged+=(s,e)=>Units(true);inch.CheckedChanged+=(s,e)=>Units(false);
   Label("Drawing #",24,220);Label("Detail #",224,220);Label("Description",354,220);dwg.SetBounds(24,246,180,28);det.SetBounds(224,246,110,28);desc.SetBounds(354,246,362,28);dwg.AccessibleName="Drawing number";det.AccessibleName="Detail number";desc.AccessibleName="Description";Controls.AddRange(new Control[]{dwg,det,desc});foreach(var t in new[]{dwg,det,desc})t.TextChanged+=(s,e)=>Output();
   Label("New drawing (same folder as the part)",24,290);output.SetBounds(24,316,692,28);output.ReadOnly=true;Controls.Add(output);
   create.Text="Create starting drawing";create.SetBounds(24,365,245,40);create.Click+=(s,e)=>Create();Controls.Add(create);
   var about=new LinkLabel{Text="About / icon credit",Location=new Point(565,377),AutoSize=true};about.LinkClicked+=(s,e)=>{using(var dialog=new AboutDialog())dialog.ShowDialog(this);};Controls.Add(about);
   status.SetBounds(24,422,692,94);status.Multiline=true;status.ReadOnly=true;status.ScrollBars=ScrollBars.Vertical;status.Text="Select one .par file. Existing drafts are preserved.\r\nNative measurements use five decimal places in inches.";Controls.Add(status);
   FormClosing+=(s,e)=>{if(busy){e.Cancel=true;closeRequested=true;status.AppendText("\r\nClosing after the current Solid Edge operation reaches a safe stopping point.");}};
  }
  void Label(string text,int x,int y){Controls.Add(new Label{Text=text,Location=new Point(x,y),AutoSize=true});}
  void Units(bool clickedDual){if(changing)return;changing=true;if(clickedDual){inch.Checked=!dual.Checked;}else{dual.Checked=!inch.Checked;}changing=false;}
  void Output(){if(String.IsNullOrEmpty(part.Text)){output.Text="";return;}output.Text=Path.Combine(Path.GetDirectoryName(part.Text),dwg.Text+"-"+det.Text+"_"+desc.Text+".dft");}
  void Busy(bool value){busy=value;if(!busy&&closeRequested){BeginInvoke((Action)Close);return;}browse.Enabled=create.Enabled=!value;dwg.ReadOnly=det.ReadOnly=desc.ReadOnly=value;dual.Enabled=inch.Enabled=!value;}
  void Progress(string s){if(IsDisposed)return;BeginInvoke((Action)(()=>{status.AppendText("\r\n"+s);status.SelectionStart=status.TextLength;status.ScrollToCaret();}));}
  void ApplyNames(string[] names){dwg.Text=names[0];det.Text=names[1];desc.Text=names[2];Output();}
  LayoutDecision ReviewOnUi(LayoutReview review){return (LayoutDecision)Invoke((Func<LayoutDecision>)(()=>{if(closeRequested)return new LayoutDecision();if(review.Profile!=null&&review.Profile.Editing){using(var edit=new ProfileEditDialog(review)){edit.ShowDialog(this);return edit.Decision;}}using(var dialog=new LayoutDialog(review)){dialog.ShowDialog(this);return dialog.Decision;}}));}
  ReviewChoice ReviewStageOnUi(StageReview stage){
   return (ReviewChoice)Invoke((Func<ReviewChoice>)(()=>{
    if(closeRequested)return ReviewChoice.Stop;
    using(var dialog=new StageDialog(stage)){dialog.ShowDialog(this);return dialog.Choice;}
   }));
  }
  void Browse(){using(var fd=new OpenFileDialog{Filter="Solid Edge part (*.par)|*.par",Title="Select one part to detail",CheckFileExists=true}){
   if(fd.ShowDialog(this)!=DialogResult.OK)return;part.Text=fd.FileName;ApplyNames(Naming.Suggest(part.Text,null));Busy(true);status.Text="Reading part properties…";
   string path=fd.FileName;var thread=new Thread(()=>{try{Dictionary<string,string> props;using(var f=new OleFilter())props=Engine.ModelProperties(path);var names=Naming.Suggest(path,props);BeginInvoke((Action)(()=>{ApplyNames(names);status.Text="Check the drawing number and detail number, then create the starting drawing.";Busy(false);}));}
    catch(Exception ex){Progress("Could not read properties: "+N.Error(ex)+". Enter the drawing and detail numbers above.");BeginInvoke((Action)(()=>Busy(false)));}});thread.IsBackground=true;thread.SetApartmentState(ApartmentState.STA);thread.Start();
  }}
  void Create(){var o=new Options{Part=part.Text,Drawing=dwg.Text.Trim(),Detail=det.Text.Trim(),Description=desc.Text.Trim(),Dual=dual.Checked,Template=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Template","normal (new design).dft")};if(!File.Exists(o.Part)||String.IsNullOrWhiteSpace(o.Drawing)||String.IsNullOrWhiteSpace(o.Detail)||String.IsNullOrWhiteSpace(o.Description)){MessageBox.Show(this,"Select a part and fill in drawing number, detail number and description.",Text);return;}if(File.Exists(o.Output)){MessageBox.Show(this,"That draft already exists. It will not be overwritten. Choose a different detail number or move the existing draft yourself.",Text);return;}Busy(true);status.Text="Starting…";
   var thread=new Thread(()=>{try{Report report;using(var f=new OleFilter())report=new Engine(Progress,ReviewOnUi,ReviewStageOnUi).Run(o);BeginInvoke((Action)(()=>{Busy(false);status.AppendText("\r\n"+Completion.Summary(report));status.SelectionStart=status.TextLength;status.ScrollToCaret();}));}catch(Exception ex){Progress("Stopped: "+N.Error(ex));BeginInvoke((Action)(()=>Busy(false)));}});thread.IsBackground=true;thread.SetApartmentState(ApartmentState.STA);thread.Start();
  }
 }
}
