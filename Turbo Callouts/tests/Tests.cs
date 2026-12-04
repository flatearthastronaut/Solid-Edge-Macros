using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using HoleTableFormatter;
using TurboCallout;

public sealed class FakeNote
{
    public int Callout { get; set; }
    public bool DisplayByItemNumber { get; set; }
    public bool LinkToPartsList { get; set; }
    public string BalloonText { get; set; }
    public string BalloonTextLower { get; set; }
    public string BalloonTextPrefix { get; set; }
    public string BalloonTextSuffix { get; set; }
}
internal static class Tests
{
    static int checks;
    static void Check(bool value,string text){checks++;if(!value)throw new Exception(text);}
    static void Typical(NotePlan note){Check(note.Text.Split('\r').Count(line=>line=="TYP(%QC)")==1,"Generated note has exactly one native TYP quantity line");}
    static void JackScrews(RuleBook book)
    {
        // Include a port-size thread on a different clearance diameter. Its
        // thread designation alone must not force the separate SAE port note.
        foreach(string thread in new[]{"M5 x 0.8","1/4-20 UNC","7/16-20 UNF"})
        foreach(double depth in new[]{.25,1.0,1.75})
        {
            var h=new HoleFacts{Type=8,Diameter=.16,Bore=.29,Sink=.29,BoreDepth=depth,Angle=100,
                Thread=thread,HoleAndThreadThrough=true};
            Check(BoltCircleDimensions.InchPlaces(Notes.Recognize(book,h))==2,"Jack-screw B.C. uses two inch places");
            foreach(bool dual in new[]{false,true})foreach(bool circles in new[]{false,true})
            {
                string[] lines=Notes.Build(book,h,dual,circles).Text.Split('\r');
                string format=dual?"/DU/@1":"/@2";
                Check(lines.Length==3 && lines[0]=="%TS %ZT" &&
                    lines[1]=="%DI %{%BS"+format+"} C'DRILL  %{%BD"+format+"} DP.","Linked jack-screw template and precision");
                Check(lines[2]==(circles?"(%QC)PLC'S EQ. SP. AS SHOWN":"TYP(%QC)"),"Jack-screw quantity follows the menu mode");
                Check(Notes.OmitSingleTypical(String.Join("\r",lines),1)==String.Join("\r",lines.Take(2)),"Single jack screw omits quantity");
            }
        }
        foreach(Action<HoleFacts> change in new Action<HoleFacts>[]{
            h=>h.HoleAndThreadThrough=false,h=>h.Type=6,h=>h.Thread="",h=>h.Angle=null,h=>h.Angle=180,
            h=>h.BoreDepth=0,h=>h.Bore=h.Diameter,h=>h.BoreDepth=Double.PositiveInfinity,h=>h.Sink=.4})
        {
            var h=new HoleFacts{Type=8,Diameter=.16,Bore=.22,BoreDepth=.7,Sink=.22,Angle=118,
                Thread="M5 x 0.8",HoleAndThreadThrough=true};
            change(h);
            bool rejected=false;
            try {Notes.Build(book,h,false);}catch(InvalidOperationException){rejected=true;}
            Check(rejected,"A jack-screw note requires verified clearance geometry and through threading");
        }
        foreach(var preset in book.Presets.Where(p=>p.Family=="SAE port"&&p.Kind=="CounterDrill"))
        {
            var port=Facts(preset);port.HoleAndThreadThrough=true;port.Sink=port.Bore;port.Angle=118;
            Check(Notes.Recognize(book,port).Family=="SAE port","Matched SAE entrance retains its own machining instructions");
        }
    }
    static HoleFacts Facts(Preset p)
    {
        int type=p.Kind=="Simple"?1:p.Kind=="CounterBore"?2:p.Kind=="CounterDrill"?7:0;
        bool thread=p.Port!=0&&p.Kind=="CounterDrill";
        return new HoleFacts {Type=thread?8:type,Diameter=p.Diameter,Depth=p.Depth>0?(double?)p.Depth:null,
            Bore=type==1?null:(double?)p.Bore,BoreDepth=type==1?null:(double?)p.BoreDepth,
            Thread=thread?p.Thread:"",ThreadDepth=thread?.5:(double?)null};
    }
    static void Limits(string text,string field,double nominal,double minimum,double maximum,bool dual,int places=4)
    {
        if(dual)
        {
            Match fixedPair=Regex.Match(text,@"%\{/ST(?<mh>[\d.]+)\^(?<ml>[\d.]+)\}\[%\{/ST(?<ih>[\d.]+)\^(?<il>[\d.]+)\}\]");
            Check(fixedPair.Success,"Dual higher-precision limits are fixed stacked text in one callout");
            foreach(var item in new[]{new{Key="mh",Value=maximum*25.4,Digits=places-1},new{Key="ml",Value=minimum*25.4,Digits=places-1},
                new{Key="ih",Value=maximum,Digits=places},new{Key="il",Value=minimum,Digits=places}})
            {
                string value=fixedPair.Groups[item.Key].Value;
                Check(value.Split('.')[1].Length==item.Digits,"Fixed limits have the requested decimal places");
                Check(Math.Abs(Double.Parse(value,CultureInfo.InvariantCulture)-Math.Round(item.Value,item.Digits,MidpointRounding.AwayFromZero))<1e-8,"Fixed limit preserves the approved manufacturing value");
            }
            Check(!Regex.IsMatch(text,@"%\{%"+field+@"(?:/|\})"),"High-precision dual value does not use the shared two-place secondary formatter");
            return;
        }
        Match m=Regex.Match(text,@"%\{%"+field+@"/LT(?<hi>[+\-]?[\d.]+)\^(?<lo>[+\-]?[\d.]+)/@"+places+@"\}");
        Check(m.Success,"Native tolerance fields retained");double scale=dual?25.4:1;
        Check(Math.Abs(nominal+Double.Parse(m.Groups["hi"].Value,CultureInfo.InvariantCulture)/scale-maximum)<1e-7,"Upper manufacturing limit retained");
        Check(Math.Abs(nominal+Double.Parse(m.Groups["lo"].Value,CultureInfo.InvariantCulture)/scale-minimum)<1e-7,"Lower manufacturing limit retained");
    }
    static int Main()
    {
        try
        {
            Check(new RunReport().ToString().StartsWith("0 blank callouts found."),"Completed empty scan reports zero blanks");
            var failedReport=new RunReport{Incomplete=true,Errors=1};failedReport.Details.Add("Missing definitions");
            Check(failedReport.ToString().Contains("Missing definitions")&&!failedReport.ToString().Contains("0 blank callouts found."),
                "Incomplete run keeps its diagnostic without claiming an empty drawing");
            for(int degrees=-179;degrees<=180;degrees++)
            {
                double radians=degrees*Math.PI/180;
                var angle=BoltCircleAngles.Plan(.1*Math.Cos(radians),.1*Math.Sin(radians));
                int remainder=Math.Abs(degrees)%90;
                if(remainder==0){Check(angle==null,"Axis-aligned holes have no angle");continue;}
                double expected=Math.Min(remainder,90-remainder)*Math.PI/180;
                Check(Math.Abs(angle.Angle-expected)<1e-10,"Nearest-axis angle in all four quadrants");
                Check(angle.Angle<=Math.PI/4+1e-10,"Angular measurement never exceeds 45 degrees");
                Check(Math.Abs(Math.Abs(BoltCircleAngles.Wrapped(radians-angle.AxisAngle))-angle.Angle)<1e-10,"Correct signed half-axis");
                if(remainder==45)Check(!angle.Vertical,"45-degree tie uses horizontal");
            }
            Check(BoltCircleAngles.Plan(.1,1e-10)==null,"Native projection round-off is treated as on-axis");
            Check(BoltCircleAngles.Plan(.1,.00001)!=null,"Small real off-axis angle is retained");
            foreach(int degrees in new[]{10,40,42,45,138,230,-10,-42})
            {
                var plan=BoltCircleAngles.Plan(Math.Cos(degrees*Math.PI/180),Math.Sin(degrees*Math.PI/180));
                double extent=BoltCircleAngles.SectorExtent(plan,0,0,-1,-1,1,1);
                for(int i=0;i<=100;i++)
                {
                    double angle=plan.AxisAngle+BoltCircleAngles.Wrapped(plan.HoleAngle-plan.AxisAngle)*i/100;
                    double x=extent*Math.Cos(angle),y=extent*Math.Sin(angle);
                    Check(Math.Max(Math.Abs(x),Math.Abs(y))>=1-1e-10,"Angular arc clears the entire rectangular view sector");
                }
            }
            foreach(var p in new[]{new[]{0.0,0.0},new[]{Double.NaN,1.0},new[]{1.0,Double.PositiveInfinity}})
            {bool failed=false;try{BoltCircleAngles.Plan(p[0],p[1]);}catch(InvalidOperationException){failed=true;}Check(failed,"Invalid angular geometry requires review");}
            foreach(double length in new[]{.003175,-.0047625})
            foreach(double dx in new[]{-.004, .004})
                Check(Math.Abs(BoltCircleDimensions.DirectedLength(length,dx,0)-Math.Sign(dx)*Math.Abs(length))<1e-12,
                    "B.C horizontal direction matches the callout while retaining break length");
            foreach(var delta in new[]{new[]{0.0,.004},new[]{.004,.004},new[]{Double.NaN,0.0}})
            {bool failed=false;try{BoltCircleDimensions.DirectedLength(.004,delta[0],delta[1]);}catch(InvalidOperationException){failed=true;}
                Check(failed,"Unusable or vertical callout breaks require review");}
            foreach(var item in new[]{new{Family="Simple drill",Places=2},new{Family="SHCS counterbore",Places=2},
                new{Family="Spring pin",Places=3},new{Family="O-ring face seal",Places=3},new{Family="Koenig plug",Places=3},
                new{Family="SAE port",Places=3},new{Family="Dowel",Places=4}})
                Check(BoltCircleDimensions.InchPlaces(new Decision{Family=item.Family,Slot=1})==item.Places,"B.C inch precision: "+item.Family);
            Check(BoltCircleDimensions.InchPlaces(new Decision{Category="Threaded hole",Slot=1})==3,"Thread B.C uses three inch places");
            foreach(var choice in new[]{Decision.Review("ambiguous"),new Decision{Slot=1,Family="unknown"}})
            {bool failed=false;try{BoltCircleDimensions.InchPlaces(choice);}catch(InvalidOperationException){failed=true;}Check(failed,"Unknown/conflicting B.C families require review");}
            var counterbore=new Decision{Family="SHCS counterbore",Slot=1};
            var jackScrew=new Decision{Family="Jack-screw hole",Slot=1};
            var dowelFamily=new Decision{Family="Dowel",Slot=2};
            var threadFamily=new Decision{Category="Threaded hole",Slot=1};
            Func<Decision[],List<BoltCircleDimensions.DiameterPlan>> plans=choices=>BoltCircleDimensions.PlanDiameters(
                choices.Select(h=>Tuple.Create(h,(object)null)).ToList());
            var common=plans(new[]{counterbore,jackScrew});
            Check(common.Count==1 && common[0].Places==2 && common[0].Label==null,"21998 uses one unlabeled two-place B.C.");
            var mixed=plans(new[]{jackScrew,threadFamily,counterbore,jackScrew,dowelFamily});
            Check(mixed.Count==4 && mixed.Single(p=>p.Label=="(THREADS)").Places==3 &&
                mixed.Single(p=>p.Label=="(JACK SCREW HOLES)").Places==2 &&
                mixed.Single(p=>p.Label=="(C'BORES)").Places==2 &&
                mixed.Single(p=>p.Label=="(DOWEL PIN HOLES)").Places==4,"Mixed precisions receive one labeled diameter per family");
            Check(plans(new[]{counterbore,counterbore}).Single().Label==null,"Repeated counterbores keep one unlabeled dimension");
            bool unknown=false;
            try{plans(new[]{dowelFamily,Decision.Review("unknown")});}catch(InvalidOperationException){unknown=true;}
            Check(unknown,"A known four-place member cannot hide an unrecognized member");
            foreach(string suffix in new[]{"", "B.C", " B.C.", "CUSTOM", "CUSTOM B.C"})
            {string applied=BoltCircleDimensions.WithSuffix(suffix);Check(applied==BoltCircleDimensions.WithSuffix(applied),"B.C suffix is idempotent");
                Check(!suffix.Contains("CUSTOM")||applied.Contains("CUSTOM"),"Custom suffix words preserved");}
            foreach(int count in new[]{3,4,6,8,12,24})
            foreach(double radius in new[]{.002,.04699,.3})
            foreach(double offset in new[]{0.0,123.456})
            {
                var points=Enumerable.Range(0,count).Select(i=>new CirclePoint(offset+radius*Math.Cos(.17+i*2*Math.PI/count),
                    -offset+radius*Math.Sin(.17+i*2*Math.PI/count))).ToList();
                var fit=BoltCircleGeometry.Fit(points,false);
                Check(fit!=null&&Math.Abs(fit.X-offset)<1e-8&&Math.Abs(fit.Y+offset)<1e-8&&Math.Abs(fit.Radius-radius)<1e-8,"Bolt-circle fit retains exact pattern center/radius under translation and scale");
                Check(BoltCircleGeometry.EquallySpaced(points,fit),"Native multi-profile hole groups recognize complete regular layouts");
                points[0].X+=radius*.03;
                if(count>3)Check(BoltCircleGeometry.Fit(points,false)==null,"One out-of-pattern hole cannot be forced onto a bolt circle");
            }
            var boltPair=new[]{new CirclePoint(1,2),new CirclePoint(5,2)};
            Check(BoltCircleGeometry.Fit(boltPair,false)==null,"Two arbitrary holes need native diameter-pair evidence");
            var diameterPair=BoltCircleGeometry.Fit(boltPair,true);
            Check(diameterPair!=null&&diameterPair.X==3&&diameterPair.Y==2&&diameterPair.Radius==2,"Verified opposite holes define the native two-point bolt circle");
            foreach(var bad in new[]{new[]{new CirclePoint(0,0)},new[]{new CirclePoint(0,0),new CirclePoint(1,0),new CirclePoint(2,0)},
                new[]{new CirclePoint(0,0),new CirclePoint(0,0),new CirclePoint(1,1)},new[]{new CirclePoint(Double.NaN,0),new CirclePoint(1,1),new CirclePoint(2,2)}})
                Check(BoltCircleGeometry.Fit(bad,false)==null,"Missing, collinear, duplicated and invalid hole centers stay unresolved");
            var unequal=new[]{new CirclePoint(1,0),new CirclePoint(0,1),new CirclePoint(-1,0)};
            var partial=BoltCircleGeometry.Fit(unequal,false);
            Check(partial!=null&&!BoltCircleGeometry.EquallySpaced(unequal,partial),"Explicit circular patterns may be partial; arbitrary Hole groups require complete regular spacing");
            foreach(string sep in new[]{"\r","\n","\r\n","%RT"})
            {
                string body="%DI%{%HS/DU/@1}  DRILL  %ZH"+sep+"TYP(%QC)";
                foreach(string text in new[]{body,Notes.OppositeSideLine+sep+body,body+sep+Notes.OppositeSideLine,
                    " from opp. side "+sep+body+sep+Notes.OppositeSideLine})
                {
                    var input=new[]{text,"LOWER"+sep+Notes.OppositeSideLine,"PREFIX","SUFFIX"};
                    var hidden=Notes.ApplyOppositeSide(input,true);
                    Check(hidden.SequenceEqual(new[]{Notes.OppositeSideLine+sep+body,"LOWER","PREFIX","SUFFIX"}),"Hidden attachment gets one exact header first, preserving all other fields");
                    Check(hidden.SequenceEqual(Notes.ApplyOppositeSide(hidden,true)),"Hidden header is idempotent");
                    Check(Notes.ApplyOppositeSide(hidden,false).SequenceEqual(new[]{body,"LOWER","PREFIX","SUFFIX"}),"Visible reattachment removes only the exact standalone header");
                    Check(input[0]==text,"Header formatting does not mutate its input");
                }
                string custom="MACHINE FROM OPP. SIDE"+sep+"FROM OPP. SIDE AS SHOWN";
                Check(Notes.ApplyOppositeSide(new[]{custom},false)[0]==custom,"Longer custom manufacturing instructions are preserved");
            }
            Check(Notes.ApplyOppositeSide(new[]{Notes.OppositeSideLine},false)[0]=="","Removing a lone managed header leaves no blank line");
            var lineSegments=new[]{new EdgeSegment{X1=0,Y1=0,X2=1,Y2=0,Hidden=false},new EdgeSegment{X1=1,Y1=0,X2=2,Y2=0,Hidden=true}};
            Check(LeaderSide.OnLine(lineSegments,.5,0)==false&&LeaderSide.OnLine(lineSegments,1.5,0)==true,"Select hidden status at the attached line segment");
            Check(LeaderSide.OnLine(lineSegments,1,0)==null&&LeaderSide.OnLine(lineSegments,1.5,.1)==null,"Visibility boundary and off-edge points require review");
            var circleSegments=new[]{new EdgeSegment{X1=1,Y1=0,X2=-1,Y2=0,Hidden=true},new EdgeSegment{X1=-1,Y1=0,X2=1,Y2=0,Hidden=false}};
            Check(LeaderSide.OnEllipse(circleSegments,0,1,0,0,1,0,1,1)==true&&LeaderSide.OnEllipse(circleSegments,0,-1,0,0,1,0,1,1)==false,"Select the attached half of a mixed circle");
            Check(LeaderSide.OnEllipse(circleSegments,1,0,0,0,1,0,1,1)==null&&LeaderSide.OnEllipse(circleSegments,0,0,0,0,1,0,1,1)==null,"Circle boundary and center attachments are ambiguous");
            var ellipseSegments=new[]{new EdgeSegment{X1=3,Y1=6,X2=3,Y2=2,Hidden=true},new EdgeSegment{X1=3,Y1=2,X2=3,Y2=6,Hidden=false}};
            Check(LeaderSide.OnEllipse(ellipseSegments,2,4,3,4,0,1,2,1)==true&&LeaderSide.OnEllipse(ellipseSegments,4,4,3,4,0,1,2,1)==false,"Rotated ellipse uses its own center, major axis and radii");
            foreach(string sep in new[]{"\r","\n","\r\n","%RT"})
            foreach(var pair in new[]{
                new{Before="%DI%{%HS/DU/@1} DRILL %ZH",After="%DI%{%HS/DU/@1}  DRILL  %ZH"},
                new{Before="%DI%{/ST8.10^8.00}[%{/ST.319^.315}] DIA %{%BD/DU/@1} DP.",After="%DI%{/ST8.10^8.00}[%{/ST.319^.315}] DIA   %{%BD/DU/@1} DP."},
                new{Before=".25  DRILL  1.50 DP.",After=".25  DRILL  1.50 DP."},
                new{Before=".25    DRILL     1.50 DP. DIA    THRU",After=".25    DRILL     1.50 DP. DIA    THRU"},
                new{Before=".25 drill THRU DIA %ZH",After=".25  drill  THRU DIA   %ZH"},
                new{Before="DIA DRILL DRILL DIA",After="DIA   DRILL  DRILL  DIA   "},
                new{Before="%TS THR'D %ZT",After="%TS THR'D  %ZT"},
                new{Before="%DI%{%BS/DU/@1} SPOTFACE %{%BD/DU/@1} DP.",After="%DI%{%BS/DU/@1} SPOTFACE  %{%BD/DU/@1} DP."},
                new{Before="#4 STRAIGHT THR'D O-RING PORT",After="#4 STRAIGHT THR'D  O-RING PORT"},
                new{Before="THR'D SPOTFACE DRILL DIA THR'D",After="THR'D  SPOTFACE  DRILL  DIA   THR'D  "},
                new{Before="M4 thr'd %ZT SPOTFACE    .13 DP.",After="M4 thr'd  %ZT SPOTFACE    .13 DP."},
                new{Before="SPOTFACES %{THR'D|SPOTFACE} %SPOTFACE",After="SPOTFACES %{THR'D|SPOTFACE} %SPOTFACE"},
                new{Before="%DI%{%BS/DU/@1} C'BORE %{%BD/DU/@1} DP.",After="%DI%{%BS/DU/@1} C'BORE  %{%BD/DU/@1} DP."},
                new{Before=".60 CBORE .41 DP.",After=".60 CBORE  .41 DP."},
                new{Before=".60 c’bore .41 DP.",After=".60 c’bore  .41 DP."},
                new{Before="C'BORE    %BD DP.",After="C'BORE    %BD DP."},
                new{Before="DIA CBORE SPOTFACE THR'D C'BORE",After="DIA   CBORE  SPOTFACE  THR'D  C'BORE  "},
                new{Before="CBORED C'BORES %{C'BORE|CBORE} %CBORE",After="CBORED C'BORES %{C'BORE|CBORE} %CBORE"},
                new{Before="DRILLING DIAMETER RADIAL %DIA %DRILL %{DRILL|DIA} %{%HS/LT+.001^-.001/@4}",After="DRILLING DIAMETER RADIAL %DIA %DRILL %{DRILL|DIA} %{%HS/LT+.001^-.001/@4}"}})
            {
                string input=pair.Before+sep+"(DO NOT CHAMFER HOLE)"+sep+"TYP(%QC)",expected=pair.After+sep+"(DO NOT CHAMFER HOLE)"+sep+"TYP(%QC)";
                string spaced=Notes.ApplyWordSpacing(input);
                Check(spaced==expected,"Machining words get the requested spacing while other text/fields are preserved");
                Check(Notes.ApplyWordSpacing(spaced)==spaced,"Rerunning does not accumulate word spacing");
                Check(spaced.Replace(" ","")==input.Replace(" ",""),"Spacing changes only ordinary space characters");
            }
            Check(Notes.ApplyWordSpacing(null)==null&&Notes.ApplyWordSpacing("")=="","Empty native text fields remain empty");
            foreach(string sep in new[]{"\r","\n","\r\n","%RT"})
            foreach(string typ in new[]{"TYP(1)","TYP(%QC)"," typ. ( 1 ) ","TYP(%{%QC})"})
            {
                foreach(var pair in new[]{new{Text="SIZE"+sep+typ,Expected="SIZE"},new{Text=typ+sep+"SIZE",Expected="SIZE"},
                    new{Text="SIZE"+sep+typ+sep+"FIT",Expected="SIZE"+sep+"FIT"}})
                {
                    string result=Notes.OmitSingleTypical(pair.Text,1);
                    Check(result==pair.Expected,"Omit exactly the single-quantity line without a blank line");
                    Check(Notes.OmitSingleTypical(result,1)==result,"Single-quantity omission is idempotent");
                }
            }
            Check(Notes.OmitSingleTypical("TYP(1)",null)=="","Explicit TYP(1) needs no model-quantity guess");
            foreach(int? quantity in new int?[]{null,0,2,10})
                Check(Notes.OmitSingleTypical("SIZE\rTYP(%QC)",quantity)=="SIZE\rTYP(%QC)","Keep linked quantity unless it resolves to one");
            foreach(string text in new[]{"SIZE\rTYP(2)","TYP(10)","TYP(11)","SIZE TYP(1)","(2)PLC'S EQ. SP. AS SHOWN","(FOR X S.H.C.S.)"})
                Check(Notes.OmitSingleTypical(text,1)==text,"Preserve other counts, inline text and manufacturing lines");
            foreach(string line in new[]{"TYP(1) EACH SIDE","TYP(%QC) PLC'S EQ. SP. AS SHOWN","(%QC)PLC'S EQ. SP. AS SHOWN",
                "(%QC)PLC'S EQ. SP.","(1)PLC'S EQ. SP. AS SHOWN","PLC'S EQ. SP. AS SHOWN"})
                Check(Notes.OmitSingleTypical("SIZE\r"+line+"\r(FOR X S.H.C.S.)",1)=="SIZE\r(FOR X S.H.C.S.)","Omit the entire single-occurrence quantity/spacing line");
            foreach(int? quantity in new int?[]{null,2,3})
                Check(Notes.OmitSingleTypical("SIZE\r(%QC)PLC'S EQ. SP. AS SHOWN\rTYP(%QC)",quantity)=="SIZE\r(%QC)PLC'S EQ. SP. AS SHOWN\rTYP(%QC)","Retain linked spacing and TYP lines when count exceeds one or is unresolved");
            const string equalSpacing="(%QC)PLC'S EQ. SP. AS SHOWN";
            foreach(bool circles in new[]{false,true})
            {
                string desired=circles?equalSpacing:"TYP(%QC)";
                foreach(string sep in new[]{"\r","\n","\r\n","%RT"})
                foreach(string old in new[]{"TYP(%QC)","typ. (3)","TYP(%{%QC}) PLC'S EQ. SP. AS SHOWN",equalSpacing,"(3)PLC'S EQ. SP.","PLC'S EQ. SP. AS SHOWN"})
                foreach(int count in new[]{1,3})
                {
                    var input=new[]{"SIZE"+sep+old+sep+"(FOR X S.H.C.S.)","","",""};
                    var result=Notes.ApplyQuantity(input,circles,count);
                    Check(result[0]=="SIZE"+sep+(count==1?"":desired+sep)+"(FOR X S.H.C.S.)","Selected mode controls the only quantity line and preserves its position/purpose text");
                    Check(result.SequenceEqual(Notes.ApplyQuantity(result,circles,count)),"Same-mode rerun is stable");
                    Check(input[0].Contains(old),"Quantity update does not mutate input");
                    var switched=Notes.ApplyQuantity(result,!circles,count);
                    Check(switched[0]=="SIZE"+sep+(count==1?"":(circles?"TYP(%QC)":equalSpacing)+sep)+"(FOR X S.H.C.S.)","Switching modes replaces wording without changing other note lines");
                }
                for(int field=0;field<4;field++)
                {
                    var input=new[]{"SIZE","FIT","PREFIX","SUFFIX"};input[field]+="\r"+desired;
                    var expected=(string[])input.Clone();input[(field+1)%4]+="\rTYP(3)\r(%QC)PLC'S EQ. SP.";
                    var result=Notes.ApplyQuantity(input,circles,3);
                    Check(result.SequenceEqual(expected),"Consolidate quantity across all four fields, preferring the existing selected format");
                }
                foreach(string one in new[]{"TYP(1)","(1)PLC'S EQ. SP. AS SHOWN"})
                    Check(Notes.ApplyQuantity(new[]{"SIZE\r"+one},circles,null)[0]=="SIZE","Literal one is omitted even when native quantity is unavailable");
                Check(Notes.ApplyQuantity(new[]{"SIZE\rTYP(%QC)"},circles,null)[0]=="SIZE\r"+desired,"Unknown count keeps the selected native quantity link");
                Check(Notes.ApplyQuantity(new[]{"SIZE"},circles,1)[0]=="SIZE","No quantity line at one");
                Check(Notes.ApplyQuantity(new[]{"SIZE"},circles,3)[0]=="SIZE\r"+desired,"Quantity line returns after a model quantity increase");
                bool rejectedCustom=false;
                try{Notes.ApplyQuantity(new[]{"SIZE\rTYP(3) EACH SIDE"},circles,3);}catch(InvalidOperationException){rejectedCustom=true;}
                Check(rejectedCustom,"Custom manufacturing wording requires review instead of deletion");
            }
            foreach(string text in new[]{"%{/ST6.350^6.337}","%{/ST.2500^.2495}","%{/ST+.054^+.050}","SIZE\r%{/ST-.001^-.003}"})
                Check(Notes.HasFixedStacks(text),"Recognize typed numeric stacks for full text height without changing values");
            foreach(string text in new[]{null,"","%{%HS/LT+.0005^-.0005/@4}","%{/ST%HS^%BS}","6.350/6.337"})
                Check(!Notes.HasFixedStacks(text),"Native limits and ordinary text keep their existing tolerance-height setting");
            Check(TurboCallout.Automation.IsEvaluatedText("%DI%{/ST6.350^6.337}[%{/ST.2500^.2495}] DIA 9.7 DP."),"Accept valid fixed numeric stacks in displayed text");
            foreach(string unresolved in new[]{"", "%{%HS/DU}", "%{/ST%HS^%BS}", "%{/ST6.35^?}", "?"})
                Check(!TurboCallout.Automation.IsEvaluatedText(unresolved),"Unresolved native fields still fail verification");
            Check(NoteStyles.IsManaged("Turbo Callout - Dual 4dp")&&NoteStyles.IsManaged("Turbo Callout - Inch 3dp (2)"),"Recognize shared macro style names");
            Check(NoteStyles.IsLegacy("Turbo Callout "+Guid.NewGuid().ToString("N")),"Recognize legacy GUID styles");
            Check(!NoteStyles.IsManaged("Turbo Callout custom")&&!NoteStyles.IsManaged("Turbo Callout Temporary "+Guid.NewGuid().ToString("N")),"Protect unrelated styles");
            Check(NoteAlignment.ForBreakline(true,true,0)==0,"West breakline left-aligns the note");
            Check(NoteAlignment.ForBreakline(true,true,2)==2,"East breakline right-aligns the note");
            Check(NoteAlignment.ForBreakline(true,true,1)==null,"North breakline keeps alignment");
            Check(NoteAlignment.ForBreakline(true,true,3)==null,"South breakline keeps alignment");
            Check(NoteAlignment.ForBreakline(true,true,99)==null,"Unknown direction keeps alignment");
            Check(NoteAlignment.ForBreakline(false,true,0)==null,"Leaderless note keeps alignment");
            Check(NoteAlignment.ForBreakline(true,false,2)==null,"No-breakline note keeps alignment");
            RuleBook book=TurboCallout.Automation.LoadRules();
            JackScrews(book);
            RuleBook reference=RuleBook.Load("..\\Turbo Hole Table Callouts\\Custom.xml");
            Check(book.Presets.Count==reference.Presets.Count,"Packaged rules retain every validated preset");
            var presetFields=typeof(Preset).GetFields(System.Reflection.BindingFlags.Instance|
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public);
            for(int i=0;i<book.Presets.Count;i++)
                Check(presetFields.All(f=>Object.Equals(f.GetValue(book.Presets[i]),f.GetValue(reference.Presets[i]))),
                    "Packaged preset retains all native geometry, family identities and fit limits: "+reference.Presets[i].Name);
            foreach(Preset preset in book.Presets)
            {
                HoleFacts facts=Facts(preset);Decision decision=book.Match(facts);if(decision.Slot==0)continue;
                Check(Notes.InchPlaces(decision,facts,"HD")==2&&Notes.InchPlaces(decision,facts,"TD")==2,"Drilling and thread depths use two inch places");
                Check(Notes.InchPlaces(decision,facts,"BD")== (decision.Family=="O-ring face seal"?3:2),"Only face-seal recess depth uses three inch places");
                if(decision.IsDowel)Check(Notes.InchPlaces(decision,facts,facts.Type==1?"HS":"BS")==4,"Dowel diameter uses four inch places");
                else if(decision.Family=="Spring pin")Check(Notes.InchPlaces(decision,facts,"HS")==3,"Spring-pin diameter uses three inch places");
                else Check(Notes.InchPlaces(decision,facts,"HS")==2,"Pilot drill diameter uses two inch places");
                foreach(bool dual in new[]{false,true})
                {
                    NotePlan note=Notes.Build(book,facts,dual);
                    Check(note.FullSizeStacks==(dual&&(decision.IsDowel||decision.Family=="Spring pin"||decision.Family=="Koenig plug"||decision.Family=="O-ring face seal")),"Only generated typed stacks request full note text height");
                    Check(note.InchPlaces==2,"All notes share the two-place inch unit style");
                    Check(Notes.OmitSingleTypical(note.Text,1)==note.Text.Replace("\rTYP(%QC)","").Replace("\r(%QC)PLC'S EQ. SP. AS SHOWN","").Replace("\r(%QC)PLC'S EQ. SP.",""),"Every hole family omits its quantity/spacing lines at quantity one");
                    Check(Notes.OmitSingleTypical(note.Text,2)==note.Text,"Every hole family retains its linked quantity line above one");
                    Check(Notes.ApplyQuantity(new[]{note.Text},false,2)[0]==note.Text,"New callouts-only template uses TYP");
                    var bc=Notes.Build(book,facts,dual,true);
                    Check(!Notes.HasTypical(bc.Text)&&bc.Text.Split('\r').Count(line=>line==equalSpacing)==1,"Every family uses one linked spacing line in B.C mode");
                    Check(Notes.ApplyQuantity(new[]{note.Text},true,2)[0]==bc.Text,"Mode conversion matches initial B.C generation without changing machining content");
                    Check(Notes.ApplyQuantity(new[]{bc.Text},false,2)[0]==note.Text,"Mode conversion returns to the exact callouts-only note");
                    Check(Notes.ApplyPrecision(note.Text,decision,facts,dual)==note.Text,"Precision formatting is idempotent without rescaling tolerances");
                    Check(Notes.ApplyWordSpacing(note.Text)==note.Text,"Every new hole family already has stable word spacing");
                    foreach(Match word in Regex.Matches(note.Text,@"(?<before> *)\bDRILL\b(?<after> *)"))
                        Check(word.Groups["before"].Length==2&&word.Groups["after"].Length==2,"Every template has exactly two spaces around DRILL");
                    foreach(Match word in Regex.Matches(note.Text,@"\bDIA\b(?<after> *)"))
                        Check(word.Groups["after"].Length==3,"Every template has exactly three spaces after DIA");
                    foreach(Match word in Regex.Matches(note.Text,@"\b(?:THR'D|SPOTFACE|C['’]?BORE)\b(?<after> *)"))
                        Check(word.Groups["after"].Length>=2,"Thread, spotface and counterbore templates have two following spaces");
                    foreach(Match m in Regex.Matches(note.Text,@"%\{%(?<field>HS|HD|BS|BD|TD)(?<options>[^{}]*)\}"))
                    {
                        int digits=Notes.InchPlaces(decision,facts,m.Groups["field"].Value);
                        Check(!dual||digits==2,"Only two-place native numeric fields remain in dual notes");
                        Check(m.Groups["options"].Value.EndsWith("/@"+(dual?1:digits)),"Each native machining field has its required precision");
                    }
                }
            }
            foreach(Preset p in book.Presets.Where(p=>p.Family=="Dowel"))
            {
                HoleFacts hole=Facts(p);Decision choice=book.Match(hole);Check(choice.IsDowel,"Recognize "+p.Name);
                foreach(bool dual in new[]{false,true})
                {
                    NotePlan n=Notes.Build(book,hole,dual);Typical(n);Check(n.InchPlaces==2,"Dowel depth style precision");
                    Check(n.Text.Contains(choice.Fit=="PF"?"P.F.":"S.F."),"Fit note");
                    Check(!n.Text.Contains("TYP(2)")&&!n.Text.Contains("FROM OPP."),"No guessed quantity or direction");
                    Check(n.Text.Contains(dual?"%{/ST":"/@4"),"Dowel diameter has fixed dual limits or native four-place inch limits");
                    string field=hole.Type==1?"HS":"BS";Limits(n.Text,field,(hole.Type==1?hole.Diameter:hole.Bore).Value,choice.Minimum,choice.Maximum,dual);
                    if(!dual)Check(!n.Text.Contains("[")&&!n.Text.Contains("/DU"),"Inch-only pin fit and fields");
                }
            }
            foreach(Preset p in book.Presets.Where(p=>p.Family=="SAE port"))
            {
                var hole=Facts(p);
                foreach(bool dual in new[]{false,true})
                {
                    var note=Notes.Build(book,hole,dual);Typical(note);Check(note.Text.Contains("#"+p.Port),"Port size");
                    Check(note.Text.Contains(hole.Type==8?"%TS":RuleBook.PortDesignation(p.Port)),"Correct thread source");
                    Check(note.InchPlaces==2,"SAE inch precision");
                    Check(note.Text.Contains("%BS")&&note.Text.Contains("%BD"),"Port dimensions stay native");
                }
            }
            foreach(Preset p in book.Presets.Where(p=>p.Family=="O-ring face seal"))
            foreach(bool dual in new[]{false,true})
            {var h=Facts(p);var n=Notes.Build(book,h,dual);Typical(n);Limits(n.Text,"BD",h.BoreDepth.Value,.050,.054,dual,3);}
            foreach(Preset p in book.Presets.Where(p=>p.Family=="Spring pin"))
            foreach(bool dual in new[]{false,true})
            {var n=Notes.Build(book,Facts(p),dual);Typical(n);Check(n.Text.Contains("(FOR 3/8 SPRING PIN)"),"Spring-pin purpose line retained with TYP");}
            foreach(Preset p in book.Presets.Where(p=>p.Family=="Koenig plug"))
            {
                var h=Facts(p);h.BoreDepth=.27;
                foreach(bool dual in new[]{false,true})
                {
                    var n=Notes.Build(book,h,dual);Typical(n);Check(n.Text.Split('\r').Count(s=>s==LinkedCallouts.KoenigNote)==1,"Exactly one Koenig caution");
                    Check((dual?n.Text.Contains("%{/ST"):n.Text.Contains("%BS"))&&n.Text.Contains("%BD"),"Koenig seat limits retained and depth linked");
                }
            }
            foreach(Preset p in book.Presets.Where(p=>p.Family=="SHCS counterbore"))
            foreach(bool dual in new[]{false,true})
            {
                var note=Notes.Build(book,Facts(p),dual,true);Check(!Notes.HasTypical(note.Text),"B.C counterbore has no TYP line in either unit format");
                Check(note.Text.Split('\r').Count(line=>line==equalSpacing)==1,"Counterbore retains exactly one saved equal-spacing quantity line");
                Check(note.Text.Contains("%HS")&&note.Text.Contains("%BS")&&note.Text.Contains("%BD")&&note.Text.Contains("%ZH"),"Counterbore size and depths remain linked");
                Check(note.Text.Split('\r').Count(line=>line=="(FOR X S.H.C.S.)")==1,"Counterbore retains exactly one literal saved screw-size line");
                Check(note.Text.EndsWith(equalSpacing+"\r(FOR X S.H.C.S.)",StringComparison.Ordinal),"Counterbore keeps screw-size line after its only quantity line");
                Check(note.InchPlaces==2&&note.Dual==dual,"Counterbore precision and unit mode retained");
            }
            // The new sample uses the saved M8 .34/.53 diameter pair with a
            // .35 recess, rather than the preset's .34. Depth is part-specific;
            // the exact diameter pair and native unthreaded type identify it.
            var changedCounterbore=new HoleFacts{Type=2,Diameter=.34000001,Depth=2.00000001,Bore=.53000001,BoreDepth=.35000001};
            Check(book.Match(changedCounterbore).Slot==0,"Hole-table default still requires its original depth match");
            foreach(bool dual in new[]{false,true})
            {
                var note=Notes.Build(book,changedCounterbore,dual,true);
                Check(note.Category=="SHCS counterbore","Sample M8 counterbore recognized at .35 depth");
                Check(note.Text.Contains(dual?"%{%BD/DU/@1}":"%{%BD/@2}"),"Changed counterbore depth remains parametric in both unit modes");
                Check(note.Text.Contains("%HS")&&note.Text.Contains("%BS")&&note.Text.Contains("%ZH"),"All other counterbore machining values remain linked");
                Check(note.Text.Contains(equalSpacing)&&!Notes.HasTypical(note.Text)&&note.Text.Contains("(FOR X S.H.C.S.)"),"Variable-depth note keeps the approved quantity and purpose lines");
            }
            foreach(Preset p in book.Presets.Where(p=>p.Family=="SHCS counterbore"))
            foreach(double depthFactor in new[]{.75,1.5})
            {
                var hole=Facts(p);hole.BoreDepth=p.BoreDepth*depthFactor;
                Check(book.Match(hole).Slot==0,"Changed SHCS depths do not alter table behavior");
                Check(Notes.Recognize(book,hole).Family=="SHCS counterbore","Saved SHCS diameter pairs allow shallower and deeper recesses");
            }
            foreach(double? depth in new double?[]{null,0,-.35,Double.NaN,Double.PositiveInfinity,Double.NegativeInfinity,.052})
            {
                var hole=new HoleFacts{Type=2,Diameter=.34,Bore=.53,BoreDepth=depth};
                bool blocked=false;try{Notes.Build(book,hole,false);}catch(InvalidOperationException){blocked=true;}
                Check(blocked,"Missing/invalid depths and unidentified face-seal recesses remain for review");
            }
            foreach(var hole in new[]{new HoleFacts{Type=2,Diameter=.3401,Bore=.53,BoreDepth=.35},
                new HoleFacts{Type=2,Diameter=.34,Bore=.5301,BoreDepth=.35},
                new HoleFacts{Type=5,Diameter=.34,Bore=.53,BoreDepth=.35,Thread="M8"},
                new HoleFacts{Type=2,Diameter=.34,Bore=.53,BoreDepth=.35,Thread="M8"},
                new HoleFacts{Type=7,Diameter=.34,Bore=.53,BoreDepth=.35}})
            {
                Check(book.Match(hole,true).Family!="SHCS counterbore","Variable depth never relaxes diameter, thread or native-type evidence");
            }
            var counterboreCollision=new Preset{Family="SAE port",Kind="CounterBore",Bore=.53,Port=2,Slot=2};
            book.Presets.Add(counterboreCollision);
            try
            {
                Check(book.Match(changedCounterbore,true).Reason=="Conflicting saved preset matches.","Variable-depth SHCS candidates participate in family conflict checks");
                bool blocked=false;try{Notes.Build(book,changedCounterbore,false);}catch(InvalidOperationException){blocked=true;}
                Check(blocked,"A conflicting counterbore is never assigned a generic saved note");
            }
            finally{book.Presets.Remove(counterboreCollision);}
            // 21931-01: native quarter-inch PF counterdrill with a .42 seat
            // instead of the preset's .38. Preserve its modeled machining
            // depths and chart limits; never identify PF from depth or name.
            var deeperDowel=new HoleFacts{Type=7,Diameter=.18800001,Depth=.38000001,
                Bore=.24900001,BoreDepth=.42000001,Angle=118.00000001};
            Check(book.Match(deeperDowel).Slot==0,"Changed dowel depth leaves hole-table default recognition unchanged");
            var dowelChoice=Notes.Recognize(book,deeperDowel);
            Check(dowelChoice.IsDowel&&dowelChoice.Pin=="1/4 inch"&&dowelChoice.Fit=="PF"&&
                RuleBook.Near(dowelChoice.Minimum,.2495)&&RuleBook.Near(dowelChoice.Maximum,.25),"Saved diameter pair identifies quarter-inch PF with exact chart limits");
            foreach(bool dual in new[]{false,true})foreach(bool bc in new[]{false,true})
            {
                var note=Notes.Build(book,deeperDowel,dual,bc);
                Check(note.Text.Contains(dual?"%{%BD/DU/@1}":"%{%BD/@2}"),"Changed dowel seat depth remains a two-inch/one-metric-place native field");
                Check(note.Text.Contains("%HS")&&note.Text.Contains("%ZH"),"Pilot diameter and smart drill depth stay parametric");
                Check(note.Text.Contains("MAX P.F. FOR 1/4 DOWEL"),"Saved quarter-inch PF manufacturing note is retained");
                Check(dual?note.Text.Contains(".2500^.2495"):note.Text.Contains("%BS/LT"),"Dual fixed and inch linked four-place fit limits retained");
                Check(!Notes.ApplyQuantity(new[]{note.Text},bc,1)[0].Contains("%QC"),"Single dowel omits the complete quantity line in either menu mode");
            }
            foreach(Preset p in book.Presets.Where(p=>p.Family=="Dowel"))
            foreach(int type in new[]{1,7})
            foreach(double factor in new[]{.75,1.5})
            {
                double seat=p.Kind=="CounterDrill"?p.Bore:p.Diameter;
                double seatDepth=(p.Kind=="CounterDrill"?p.BoreDepth:p.Depth)*factor;
                var h=new HoleFacts{Type=type,Diameter=type==1?seat:.123,Depth=type==1?seatDepth:2,
                    Bore=type==7?(double?)seat:null,BoreDepth=type==7?(double?)seatDepth:null};
                if(type==7&&RuleBook.Near(h.Bore,.474))
                {Check(Notes.Recognize(book,h).Family=="Koenig plug","Native Counterdrill resolves .474 to Koenig at every tested seat depth");continue;}
                var choice=Notes.Recognize(book,h);
                Check(choice.IsDowel&&choice.Pin==p.Pin&&choice.Fit==p.Fit,"All inch/metric PF/SF saved and chart diameters keep their identity at changed simple/relieved depths");
                Check(RuleBook.Near(choice.Minimum,p.Minimum)&&RuleBook.Near(choice.Maximum,p.Maximum),"Changing depth preserves exact finished fit limits");
                foreach(bool dual in new[]{false,true})
                {
                    var plan=Notes.Build(book,h,dual);
                    Check(plan.Text.Contains(type==1?"%ZH":dual?"%{%BD/DU/@1}":"%{%BD/@2}"),"All dowel depths remain native after variable-depth recognition");
                }
            }
            foreach(double? depth in new double?[]{null,0,-.42,Double.NaN,Double.PositiveInfinity,Double.NegativeInfinity})
            {
                var h=new HoleFacts{Type=7,Diameter=.188,Bore=.249,BoreDepth=depth};
                bool blocked=false;try{Notes.Build(book,h,false);}catch(InvalidOperationException){blocked=true;}
                Check(blocked,"Missing or invalid dowel seat depth stays for review");
                h=new HoleFacts{Type=1,Diameter=.24975,Depth=depth};
                Check(!book.Match(h,variableDowelDepth:true).IsDowel,"Simple dowels also require a positive finite seat depth");
            }
            foreach(var h in new[]{new HoleFacts{Type=1,Diameter=.2491,Depth=.42},
                new HoleFacts{Type=7,Diameter=.188,Bore=.2491,BoreDepth=.42},
                new HoleFacts{Type=7,Diameter=.188,Bore=.249,BoreDepth=.42,Thread="1/4-20 UNC"},
                new HoleFacts{Type=1,Diameter=.24975,Depth=.42,Thread="1/4-20 UNC"},
                new HoleFacts{Type=8,Diameter=.188,Bore=.249,BoreDepth=.42},
                new HoleFacts{Type=2,Diameter=.188,Bore=.249,BoreDepth=.42}})
            {
                Check(!book.Match(h,variableDowelDepth:true).IsDowel,"Variable dowel depth still requires exact seat diameter and unthreaded simple/counterdrill type");
            }
            var springCollision=new Preset{Family="Spring pin",Kind="Simple",Diameter=.31325,Depth=.50,Slot=1};
            book.Presets.Add(springCollision);
            try{Check(book.Match(new HoleFacts{Type=1,Diameter=.31325,Depth=.50},variableDowelDepth:true).Reason=="Conflicting saved preset matches.",
                "A known spring-pin combination conflicting with a dowel seat stays for review");}
            finally{book.Presets.Remove(springCollision);}
            var plugCollision=new Preset{Family="Koenig plug",Kind="CounterDrill",Bore=.249,Slot=3};
            book.Presets.Add(plugCollision);
            try{Check(book.Match(deeperDowel,variableDowelDepth:true).Reason=="Conflicting saved preset matches.","Variable-depth dowel still rejects conflicting families");}
            finally{book.Presets.Remove(plugCollision);}
            // User-approved exception: native type distinguishes the .474
            // 12mm SF dowel from the 12mm Koenig seat, independent of depth.
            foreach(double depth in new[]{.27,.52,.60,.91})
            foreach(int type in new[]{1,7})
            {
                var h=new HoleFacts{Type=type,Diameter=type==1?.474:.375,Depth=type==1?depth:2,
                    Bore=type==7?(double?).474:null,BoreDepth=type==7?(double?)depth:null};
                var choice=Notes.Recognize(book,h);bool dowel=type==1;
                Check(dowel?choice.IsDowel&&choice.Pin=="12 mm"&&choice.Fit=="SF":choice.Family=="Koenig plug",
                    "Exact .474 seat uses native Simple=dowel, Counterdrill=Koenig");
                Check(BoltCircleDimensions.InchPlaces(choice)==(dowel?4:3),"Resolved family supplies the correct B.C diameter precision");
                foreach(bool dual in new[]{false,true})foreach(bool bc in new[]{false,true})
                {
                    var plan=Notes.Build(book,h,dual,bc);
                    Check(plan.Text.Contains(dowel?"S.F. FOR 12mm DOWEL":LinkedCallouts.KoenigNote),"Resolved note retains its family's manufacturing instruction");
                    Check(!plan.Text.Contains(dowel?LinkedCallouts.KoenigNote:"DOWEL"),"Other family's instruction is never mixed into the note");
                    Check(plan.Text.Contains(dowel?"%ZH":dual?"%{%BD/DU/@1}":"%{%BD/@2}"),"Actual resolved seat depth remains parametric in either unit mode");
                    Check(bc?plan.Text.Contains(equalSpacing)&&!Notes.HasTypical(plan.Text):Notes.HasTypical(plan.Text)&&!plan.Text.Contains("PLC'S"),"Native-type rule preserves both quantity modes");
                }
            }
            Check(book.Match(new HoleFacts{Type=7,Diameter=.375,Bore=.474,BoreDepth=.60}).Slot==0,
                "Hole-table default keeps its previous .60-depth overlap review");
            // Resolving this specific dowel alias must not suppress a third,
            // genuinely conflicting family at the same diameter.
            var overlappingDowel=new Preset{Family="Dowel",Kind="Simple",Pin="Different pin",Fit="PF",Diameter=.474,Depth=.52,Slot=2};
            book.Presets.Add(overlappingDowel);
            try{Check(book.Match(new HoleFacts{Type=7,Diameter=.375,Bore=.474,BoreDepth=.52},variableDowelDepth:true).Reason=="Conflicting saved preset matches.",
                "Native-type exception remains specific to the approved 12mm SF overlap");}
            finally{book.Presets.Remove(overlappingDowel);}
            foreach(double? threadDepth in new double?[]{.88,null})
            foreach(bool dual in new[]{false,true})
            {
                var hole=new HoleFacts{Type=4,Diameter=.4219,Depth=threadDepth.HasValue?(double?)1.08:null,Thread="1/2-13 UNC",ThreadDepth=threadDepth};
                var note=Notes.Build(book,hole,dual,true);Check(!Notes.HasTypical(note.Text),"B.C thread has no TYP line in either unit format");
                string saved=LinkedCallouts.ReadSaved(dual?"HC -THR'D M[I]":"HC -THR'D");
                Check(note.Text==Notes.ApplyWordSpacing(Notes.ApplyPrecision(Notes.FormatFields(saved.Replace("TYP(%QC)",equalSpacing),dual),Notes.Recognize(book,hole),hole,dual).Replace("%RT","\r")),"Thread retains saved thread fields and spacing wording without a tap-drill line");
                Check(note.Text.Split('\r').Count(line=>line==equalSpacing)==1,"Thread uses exactly one linked spacing line in either mode");
                Check(!note.Text.Contains("%HS")&&!note.Text.Contains("DRILL")&&note.Text.Contains("%TS")&&note.Text.Contains("%ZT"),"Blind and through threads show linked designation/depth without the tap drill");
                Check(note.InchPlaces==2&&note.Dual==dual,"Thread depth uses two-place inch precision");
            }
            foreach(var simple in new[]{new HoleFacts{Type=1,Diameter=.3125,Depth=1},new HoleFacts{Type=1,Diameter=.4375,Depth=.75},
                new HoleFacts{Type=1,Diameter=.2,Depth=null}})
            foreach(bool dual in new[]{false,true})
            {
                var note=Notes.Build(book,simple,dual);
                Typical(note);
                Check(note.Category=="Simple drilled hole","Ordinary drilled-hole fallback");
                Check(note.Text==Notes.ApplyWordSpacing(Notes.ApplyPrecision(Notes.FormatFields(LinkedCallouts.ReadSaved(dual?"HC -DRILL M[I]":"HC -DRILL").Replace("(%QC)PLC'S EQ. SP.","TYP(%QC)"),dual),Notes.Recognize(book,simple),simple,dual).Replace("%RT","\r")),"Complete requested saved drill note uses only its original quantity line");
                Check(note.Text.Contains("%HS")&&note.Text.Contains("%ZH")&&note.Text.Contains("%QC"),"Drill size, smart depth and quantity remain linked");
                Check(note.Text.Contains("TYP(%QC)")&&!note.Text.Contains("PLC'S"),"Mode-specific drill quantity wording");
                Check(note.InchPlaces==2&&note.Dual==dual,"Drill precision and unit mode");
            }
            // A special-family conflict must never degrade to a generic drill.
            Preset existing=book.Presets.First(p=>p.Family=="Dowel"&&p.Kind=="Simple");
            var ambiguous=Facts(existing);var collision=new Preset{Family="Spring pin",Kind="Simple",Diameter=existing.Diameter,Depth=existing.Depth};
            book.Presets.Add(collision);bool rejected=false;
            try{Notes.Build(book,ambiguous,false);}catch(InvalidOperationException){rejected=true;}finally{book.Presets.Remove(collision);}
            Check(rejected,"Conflicting simple-hole families stay for review");
            foreach(var unsupported in new[]{new HoleFacts{Type=2,Diameter=.3,Bore=.7,BoreDepth=.1},new HoleFacts{Type=3,Diameter=.3,Sink=.5},
                new HoleFacts{Type=1,Diameter=.2,Thread="1/4-20 UNC"},new HoleFacts{Type=1,Diameter=.2,Bore=.5},
                new HoleFacts{Type=1,Diameter=null},new HoleFacts{Type=1,Diameter=Double.NaN},new HoleFacts{Type=1,Diameter=Double.PositiveInfinity},
                new HoleFacts{Type=1,Diameter=.2,Depth=-1}})
            {
                rejected=false;try{Notes.Build(book,unsupported,false);}catch(InvalidOperationException){rejected=true;}
                Check(rejected,"Malformed or non-simple evidence cannot use drill fallback");
            }
            Check(book.Match(new HoleFacts{Type=1,Diameter=.3125,Depth=1}).Slot==0,"Shared hole-table behavior unchanged");
            var conflict=new HoleFacts {Type=5,Diameter=.25,Bore=.979,BoreDepth=.13,Thread="7/16-20 UNF"};
            rejected=false;try{Notes.Build(book,conflict,false);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Conflicting port evidence rejected");
            var threadNote=Notes.Build(book,new HoleFacts{Type=4,Diameter=.4219,Depth=1.08,Thread="1/2-13 UNC",ThreadDepth=.88},true);
            Check(!threadNote.Text.Contains("%HS")&&threadNote.Text.Contains("%TS")&&threadNote.Text.Contains("%ZT"),"Thread designation and smart depth retained without tap drill");
            foreach(string sep in new[]{"\r","\n","\r\n","%RT"})
            foreach(string drill in new[]{"%DI%HS DRILL %ZH","%DI%{%HS/@2}  DRILL  %ZH","%DI%{%HS/DU/@1}  DRILL  %{%HD/DU/@1} DP.","%DI%HS DRILL THRU"})
            foreach(int field in new[]{0,1,2,3})
            {
                var input=new[]{"FROM OPP. SIDE"+sep+"%TS THR'D  %ZT"+sep+"TYP(%QC)","","",""};
                input[field]=drill+sep+input[field];var choice=new Decision{Category="Threaded hole"};
                var migrated=Notes.ApplyThreadRule(input,choice);
                Check(!migrated.Any(t=>t.Contains("DRILL")),"Legacy tap drill removed across native fields and line endings");
                Check(migrated[0].Contains("%TS THR'D  %ZT")&&migrated[0].Contains("FROM OPP. SIDE"),"Migration retains thread fields and opposite-side header");
                Check(migrated.SequenceEqual(Notes.ApplyThreadRule(migrated,choice)),"Tap-drill migration is idempotent");
                foreach(int count in new[]{1,6})
                {var result=Notes.ApplyQuantity(migrated,true,count);Check(!result.Any(Notes.HasTypical)&&result.Sum(t=>t.Split(new[]{sep},StringSplitOptions.None).Count(l=>l==equalSpacing))==(count==1?0:1),"Migrated thread has only one linked spacing line, omitted at one");}
                Check(Notes.ApplyThreadRule(input,new Decision{Family="SAE port"}).SequenceEqual(input),"Special port machining instructions retained");
            }
            var customThread=new[]{"%TS THR'D %ZT\rDO NOT DRILL THROUGH CROSS HOLE"};
            Check(Notes.ApplyThreadRule(customThread,new Decision{Category="Threaded hole"}).SequenceEqual(customThread),"Custom drill instructions are not mistaken for a tap-drill size line");
            var fake=new FakeNote{Callout=1};Check(TurboCallout.Automation.IsBlank(fake),"All-empty note eligible");
            foreach(string name in new[]{"BalloonText","BalloonTextLower","BalloonTextPrefix","BalloonTextSuffix"})
            {Property.Set(fake,name,"existing");Check(!TurboCallout.Automation.IsBlank(fake),"Protect existing "+name);Property.Set(fake,name,"");}
            fake.Callout=0;Check(!TurboCallout.Automation.IsBlank(fake),"Ignore item balloons");fake.Callout=1;
            fake.LinkToPartsList=true;Check(!TurboCallout.Automation.IsBlank(fake),"Ignore parts-list links");fake.LinkToPartsList=false;
            fake.DisplayByItemNumber=true;Check(!TurboCallout.Automation.IsBlank(fake),"Ignore item-number balloons");
            Console.WriteLine(checks+" checks passed.");return 0;
        }
        catch(Exception error){Console.WriteLine(error);return 1;}
    }
}
