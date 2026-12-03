using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace BasicDetailAssist {
 // The executable contains both the Windows shell icon and this managed resource.
 // No image path or network connection is needed when the tool is running.
 internal static class Branding {
  internal const string ProductName="Basic Detail Assist Start Tool for Round Parts";
  const string IconResource="BasicDetailAssist.App.ico";
  internal const string Credit="Icon designed by Design Circle from Flaticon";
  internal const string CreditUrl="https://www.flaticon.com/free-icon/drafting_8004321";
  internal static Icon CreateIcon(int size) {
   using(Stream stream=typeof(Branding).Assembly.GetManifestResourceStream(IconResource)) {
    if(stream==null)throw new InvalidOperationException("The embedded application icon is missing. Rebuild using Build.cmd.");
    using(var icon=new Icon(stream,size,size))return (Icon)icon.Clone();
   }
  }
  internal static void Apply(Form form) {
   var icon=CreateIcon(32);form.Icon=icon;
   form.Disposed+=(s,e)=>icon.Dispose();
  }
  internal static PictureBox Picture(int x,int y,int size) {
   Bitmap image;using(var icon=CreateIcon(size))image=icon.ToBitmap();
   var picture=new PictureBox{Image=image,Location=new Point(x,y),Size=new Size(size,size),SizeMode=PictureBoxSizeMode.Zoom,TabStop=false,AccessibleName=ProductName+" icon"};
   picture.Disposed+=(s,e)=>image.Dispose();return picture;
  }
 }
 internal sealed class AboutDialog:Form {
  internal AboutDialog() {
   Text="About "+Branding.ProductName;Branding.Apply(this);
   ClientSize=new Size(580,275);Font=new Font("Segoe UI",10);
   FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
   StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;
   Controls.Add(Branding.Picture(24,22,80));
   Controls.Add(new Label{Text=Branding.ProductName,Font=new Font("Segoe UI",16,FontStyle.Bold),Location=new Point(124,22),Size=new Size(430,64)});
   var version=typeof(Branding).Assembly.GetName().Version;
   Controls.Add(new Label{Text="Version "+version.ToString(3),Location=new Point(124,93),AutoSize=true});
   Controls.Add(new Label{Text="Editable starting drawings for Solid Edge 2026.",Location=new Point(24,125),AutoSize=true});
   var credit=new LinkLabel{Text=Branding.Credit,Location=new Point(24,166),AutoSize=true};
   credit.LinkClicked+=(s,e)=>{try{Process.Start(new ProcessStartInfo(Branding.CreditUrl){UseShellExecute=true});}catch(Exception){MessageBox.Show(this,Branding.CreditUrl,"Icon source",MessageBoxButtons.OK,MessageBoxIcon.Information);}};
   Controls.Add(credit);
   Controls.Add(new Label{Text="Used under the Flaticon free license with attribution.",Location=new Point(24,193),AutoSize=true});
   var close=new Button{Text="Close",Location=new Point(452,228),Size=new Size(100,32),DialogResult=DialogResult.OK};
   Controls.Add(close);AcceptButton=close;CancelButton=close;
  }
 }
}
