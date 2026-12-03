using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Drawing;
using System.Windows.Forms;

namespace BasicDetailAssist {
 public sealed class LayoutSettings {
  public string Sheet="B-Size";
  public double MainScale=1,IsoScale=.45;
 }
 public sealed class LayoutReview {
  public LayoutSettings Current;
  public string[] Sheets;
  public string Message,PreviewPath;
  public bool Fits;
  public int DimensionCount,CalloutCount;
  public RoundProfileState Profile;
 }
 public sealed class LayoutDecision {
  public string Action="cancel";
  public LayoutSettings Settings;
  public bool SkipRoundProfile;
 }
 public sealed class LayoutDialog:Form {
  readonly ComboBox sheets=new ComboBox(),main=new ComboBox(),iso=new ComboBox();
  readonly CheckBox skip=new CheckBox();
  readonly LayoutReview review;
  public LayoutDecision Decision=new LayoutDecision();
  public LayoutDialog(LayoutReview review){
   Branding.Apply(this);
   this.review=review;
   Text="Review sheet size and view scale";ClientSize=new Size(620,510);Font=new Font("Segoe UI",10);
   FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;StartPosition=FormStartPosition.CenterParent;
   Controls.Add(new Label{Text="Views are ready",Font=new Font("Segoe UI",18,FontStyle.Bold),Location=new Point(22,16),AutoSize=true});
   Controls.Add(new Label{Text="Review the views in Solid Edge, then choose the sheet and scales.",Location=new Point(24,62),Size=new Size(570,28)});
   Field("Sheet size",sheets,100);sheets.DropDownStyle=ComboBoxStyle.DropDownList;sheets.Items.AddRange(review.Sheets);sheets.SelectedItem=review.Current.Sheet;
   Field("Top and section scale",main,143);main.Items.AddRange(new object[]{"0.5","0.75","1","1.5","2"});main.Text=review.Current.MainScale.ToString("0.####",CultureInfo.InvariantCulture);
   Field("ISO scale",iso,186);iso.Items.AddRange(new object[]{"0.25","0.45","0.5","0.75","1"});iso.Text=review.Current.IsoScale.ToString("0.####",CultureInfo.InvariantCulture);
   Controls.Add(new Label{Text="Enter a multiplier (1.5) or a ratio (1:2).",Location=new Point(24,228),Size=new Size(560,23)});
   Controls.Add(new Label{Text=review.Message,ForeColor=review.Fits?Color.FromArgb(28,90,65):Color.Firebrick,Location=new Point(24,255),Size=new Size(570,45)});
   var profile=review.Profile??new RoundProfileState();
   Controls.Add(new Label{Text=profile.Message,Location=new Point(24,304),Size=new Size(570,48),ForeColor=profile.Displayed?Color.FromArgb(28,90,65):Color.DarkGoldenrod});
   var edit=new Button{Text="Add / edit round profile",Location=new Point(24,357),Size=new Size(230,34)};edit.Click+=(s,e)=>Choose("edit-profile");
   var refresh=new Button{Text="Refresh profile and views",Location=new Point(269,357),Size=new Size(260,34)};refresh.Click+=(s,e)=>Choose("refresh-profile");
   skip.Text="Not needed for this part";skip.SetBounds(24,400,360,28);skip.Checked=profile.Skipped;skip.Enabled=!profile.Found;
   Controls.AddRange(new Control[]{edit,refresh,skip});
   var preview=new Button{Text="Preview views",Location=new Point(24,455),Size=new Size(145,36)};
   var proceed=new Button{Text="Save views for review",Location=new Point(181,455),Size=new Size(235,36)};
   var cancel=new Button{Text="Cancel",Location=new Point(450,455),Size=new Size(140,36),DialogResult=DialogResult.Cancel};
   preview.Click+=(s,e)=>Choose("preview");proceed.Click+=(s,e)=>Choose("continue");Controls.AddRange(new Control[]{preview,proceed,cancel});AcceptButton=proceed;CancelButton=cancel;
  }
  void Field(string name,Control input,int y){Controls.Add(new Label{Text=name,Location=new Point(24,y+4),AutoSize=true});input.AccessibleName=name;input.SetBounds(255,y,335,30);Controls.Add(input);}
  public static double ParseScale(string text){var parts=text.Trim().Split(':');double numerator,denominator=1;if(parts.Length>2||!Double.TryParse(parts[0],NumberStyles.Float,CultureInfo.InvariantCulture,out numerator)||(parts.Length==2&&!Double.TryParse(parts[1],NumberStyles.Float,CultureInfo.InvariantCulture,out denominator))||denominator<=0)throw new Exception("Enter a scale such as 1, 1.5, 0.5 or 1:2.");double scale=numerator/denominator;if(Double.IsNaN(scale)||Double.IsInfinity(scale)||scale<.05||scale>5)throw new Exception("Choose a scale between 0.05 and 5.");return scale;}
  void Choose(string action){try{if(action=="continue"&&review.Profile!=null&&!review.Profile.Displayed&&!(skip.Checked&&!review.Profile.Found))throw new Exception("Add and refresh ROUND PROFILE, or choose Not needed for this part when no profile is required.");Decision=new LayoutDecision{Action=action,SkipRoundProfile=skip.Checked,Settings=new LayoutSettings{Sheet=Convert.ToString(sheets.SelectedItem),MainScale=ParseScale(main.Text),IsoScale=ParseScale(iso.Text)}};DialogResult=DialogResult.OK;Close();}catch(Exception e){MessageBox.Show(this,e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);}}
 }
 public sealed class ProfileEditDialog:Form {
  public LayoutDecision Decision=new LayoutDecision();
  public ProfileEditDialog(LayoutReview review){
   Branding.Apply(this);
   Text="Paused for round profile";ClientSize=new Size(600,260);Font=new Font("Segoe UI",10);StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
   Controls.Add(new Label{Text="Solid Edge is under your control",Font=new Font("Segoe UI",17,FontStyle.Bold),Location=new Point(22,20),Size=new Size(555,35)});
   Controls.Add(new Label{Text="Switch to the open part in Solid Edge. Create the intersection curve and name it ROUND PROFILE. Finish the feature and save the part.\n\n"+(review.Profile.Message??"Return here when ready."),Location=new Point(24,70),Size=new Size(550,110)});
   var resume=new Button{Text="Resume: refresh profile and views",Location=new Point(24,200),Size=new Size(335,38)};
   var cancel=new Button{Text="Cancel starter",Location=new Point(405,200),Size=new Size(165,38),DialogResult=DialogResult.Cancel};
   resume.Click+=(s,e)=>{Decision=new LayoutDecision{Action="refresh-profile",Settings=review.Current};DialogResult=DialogResult.OK;Close();};Controls.AddRange(new Control[]{resume,cancel});AcceptButton=resume;CancelButton=cancel;
  }
 }
 public sealed partial class Engine {
  readonly string[] sheetNames={"B-Size","C-Size","D-Size","E-Size"};
  sealed class LayoutSize {public double Width,Height,SW,FW,H,IW,IH,Left,Right,Top,SectionArea,FaceArea,NeedW,NeedH;}
  LayoutSize MeasureLayout(LayoutSettings settings){
   if(!sheetNames.Contains(settings.Sheet)||settings.MainScale<.05||settings.MainScale>5||settings.IsoScale<.05||settings.IsoScale>5||Double.IsNaN(settings.MainScale)||Double.IsNaN(settings.IsoScale))throw new Exception("Invalid sheet or view scale.");
   var sb=Bounds(section);var fb=Bounds(face);var ib=Bounds(iso);double ss=Convert.ToDouble(N.Get(section,"ScaleFactor")),fs=Convert.ToDouble(N.Get(face,"ScaleFactor")),isos=Convert.ToDouble(N.Get(iso,"ScaleFactor"));
   var setup=N.Get(Find(N.Get(doc,"Sheets"),settings.Sheet),"SheetSetup");
   var m=new LayoutSize{Width=Convert.ToDouble(N.Get(setup,"SheetWidth")),Height=Convert.ToDouble(N.Get(setup,"SheetHeight")),SW=(sb[2]-sb[0])/ss*settings.MainScale,FW=(fb[2]-fb[0])/fs*settings.MainScale,H=Math.Max((sb[3]-sb[1])/ss,(fb[3]-fb[1])/fs)*settings.MainScale,IW=(ib[2]-ib[0])/isos*settings.IsoScale,IH=(ib[3]-ib[1])/isos*settings.IsoScale,Left=.025+lands.Count(l=>!l.Right)*.030,Right=.025+lands.Count(l=>l.Right)*.030,Top=.037};
   m.SectionArea=m.Left+m.SW+m.Right;m.FaceArea=Math.Max(m.FW+.16,m.IW+.025);m.NeedW=.025+m.SectionArea+.035+m.FaceArea+.025;
   // The upper-right ISO and the section's top dimension stack share a row.
   m.NeedH=.115+m.H+Math.Max(m.Top,m.IH+.055)+.045;return m;
  }
  LayoutReview ApplyLayout(LayoutSettings settings){
   var m=MeasureLayout(settings);SetSheet(settings.Sheet);report.MainScale=settings.MainScale;report.IsoScale=settings.IsoScale;
   double topBand=Math.Max(m.Top,m.IH+.055),y=m.Height-.045-topBand-m.H/2;
   double sx=.025+m.Left+m.SW/2,fx=.025+m.SectionArea+.035+m.FaceArea/2;
   Fit(section,settings.MainScale,sx,y);Fit(face,settings.MainScale,fx,y);
   Fit(iso,settings.IsoScale,m.Width-.025-m.IW/2,m.Height-.045-m.IH/2);
   EnsureCuttingPlaneExtent();var sectionBounds=Bounds(section);N.Call(section,"SetCaptionPosition",sx,sectionBounds[1]-.014);
   N.Call(doc,"Activate");N.Call(sheet,"Activate");var window=N.Get(app,"ActiveWindow");N.Call(window,"FitEx",4);N.Call(window,"Update");N.Call(app,"DoIdle");
   bool fits=m.NeedW<=m.Width&&m.NeedH<=m.Height;
   string message=fits?"No dimensions placed yet. Preview reapplies the layout. Save views for the first stage review.":"Warning: annotations may extend beyond the sheet. Continue keeps your settings; adjust dimensions afterward.";
   string preview=Path.Combine(evidence,"views-only.jpg");N.Call(window,"SaveAsImage",preview,2400,1800,1,24,0,false);
   return new LayoutReview{Current=settings,Sheets=sheetNames,Message=message,Fits=fits,PreviewPath=preview,DimensionCount=N.Count(N.Get(sheet,"Dimensions")),CalloutCount=N.Count(N.Get(sheet,"Balloons")),Profile=roundProfile};
  }
  void ReviewLayout(){
   var start=new LayoutSettings();
   var current=ApplyLayout(start);
   while(true){
    if(current.DimensionCount!=0||current.CalloutCount!=0)throw new Exception("Annotations were placed before layout confirmation.");
    Say("Waiting for sheet size and view scale. No dimensions have been placed.");
    LayoutDecision choice;if(reviewLayout!=null)choice=reviewLayout(current);else if(roundProfile.Editing)using(var form=new ProfileEditDialog(current)){form.ShowDialog();choice=form.Decision;}else using(var form=new LayoutDialog(current)){form.ShowDialog();choice=form.Decision;}
    if(choice==null||choice.Action=="cancel")throw new OperationCanceledException("Creation cancelled. No draft was saved.");
    if(choice.Action!="preview"&&choice.Action!="continue"&&choice.Action!="edit-profile"&&choice.Action!="refresh-profile")throw new Exception("Unrecognized layout action.");
    report.LayoutChoices.Add(new{choice.Action,choice.Settings.Sheet,choice.Settings.MainScale,choice.Settings.IsoScale,DimensionsBefore=current.DimensionCount,CalloutsBefore=current.CalloutCount});
    if(choice.Action=="edit-profile"){
     current=ApplyLayout(choice.Settings);sourceAccess.AllowEdit();roundProfile.Editing=true;N.Call(N.Get(modelLink,"ModelDocument"),"Activate");
     Say("Paused. Add ROUND PROFILE in Solid Edge, save the part, then click Resume. No CAD automation runs while you edit.");continue;
    }
    if(choice.Action=="refresh-profile"){
     Say("Refreshing the model and views after your edit...");
     try { sourceAccess.Protect(); }
     catch(InvalidOperationException ex){
      if(!roundProfile.Editing)throw;
      roundProfile.Message=ex.Message;Say(ex.Message);continue;
     }
     RefreshRoundProfile();current=ApplyLayout(choice.Settings);continue;
    }
    if(choice.Action=="continue"&&!roundProfile.Displayed){
     if(!roundProfile.Found&&choice.SkipRoundProfile){roundProfile.Skipped=true;report.Notes.Add("User chose to continue without ROUND PROFILE for this part.");}
     else{Say(roundProfile.Message);continue;}
    }
    // Preserve adjustments made directly in Draft when the selected scales and sheet match.
    if(choice.Action=="preview" || current.Current.Sheet!=choice.Settings.Sheet ||
       current.Current.MainScale!=choice.Settings.MainScale || current.Current.IsoScale!=choice.Settings.IsoScale)
     current=ApplyLayout(choice.Settings);
    if(choice.Action=="continue"){if(!current.Fits){const string warning="Estimated annotation space exceeds the sheet; continuing with the selected sheet and scales.";report.Notes.Add(warning);Say(warning);}report.LayoutConfirmed=true;break;}
   }
   Say("Layout confirmed: "+report.Sheet+", main views "+report.MainScale+":1; ISO "+report.IsoScale+":1 at upper right.");
  }
 }
}
