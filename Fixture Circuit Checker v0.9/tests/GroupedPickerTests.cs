using System;
using System.Linq;
using System.Windows.Forms;

namespace FixtureChecker
{
    internal static partial class WindowSmoke
    {
        // Existing integration checks must count real assembly occurrences,
        // including children of groups that are initially collapsed.
        static DataGridViewRow[] PickerInstances(DataGridView grid)
        {
            for (int i=0;i<grid.RowCount;i++)
            {
                var row=grid.Rows[i];
                if (row.Tag is PartChoice[] && (string)row.Cells["ExpandPart"].Value=="+")
                    Click(grid,row,grid.Columns["ExpandPart"].Index);
            }
            return grid.Rows.Cast<DataGridViewRow>().Where(r=>r.Tag is PartChoice).ToArray();
        }

        static void CheckGroupedPicker(Form host,PartPicker picker)
        {
            // The same file can occur under different parent assemblies,
            // with different instance names, visibility and activation.
            const string file=@"C:\Fixtures\Riser.par";
            var parts=new[] {
                new PartChoice { Name="Side:1 / Riser.par:1", SourceFile=file, Available=true, Colors=new[]{"Violet"} },
                new PartChoice { Name="Side:2 / Riser.par:1", SourceFile=@"c:\fixtures\RISER.par", Available=true, NeedsActivation=true },
                new PartChoice { Name="Side:3 / Spare:2", SourceFile=file, Available=true, Visible=false },
                new PartChoice { Name="Side:4 / Riser.par:1", SourceFile=file, Reason="Unsupported" },
                new PartChoice { Name="Riser.par:9", SourceFile=@"C:\Other\Riser.par", Available=true },
                new PartChoice { Name="Chuck:1 / Plate.par:1", SourceFile="Plate.par", Available=true },
                new PartChoice { Name="Chuck:2 / Plate.par:1", SourceFile="Plate.par", Available=true },
                new PartChoice { Name="Block:1 / Missing.par:1", Reason="Missing link" },
                new PartChoice { Name="Block:2 / Missing.par:1", Reason="Missing link" }
            };
            picker.LoadChoices(parts.ToList());
            WithChecklist(host,dialog=>{
                var grid=Find<DataGridView>(dialog,"PartChoices");
                var search=Find<TextBox>(dialog,"SearchParts");
                Func<DataGridViewRow> riser=()=>grid.Rows.Cast<DataGridViewRow>()
                    .Single(r=>r.Tag is PartChoice[] && ((PartChoice[])r.Tag).Contains(parts[0]));
                Func<int,DataGridViewRow> instance=n=>grid.Rows.Cast<DataGridViewRow>().Single(r=>r.Tag==parts[n]);
                Func<int,bool> chosen=n=>(bool)instance(n).Cells[0].Value;
                int expander=grid.Columns["ExpandPart"].Index;
                Require(grid.RowCount==5 && ((PartChoice[])riser().Tag).Length==4 && chosen(4) &&
                    (CheckState)riser().Cells[0].Value==CheckState.Indeterminate,
                    "Group by full source path only. Hidden members start unchecked.");
                Click(grid,riser(),expander);
                Require(grid.RowCount==9 && chosen(0) && chosen(1) && !chosen(2) && !chosen(3),
                    "Expanding changed the selection or added unavailable members.");
                Capture(dialog,"parts-grouped");
                Click(grid,riser());
                Require(!chosen(0) && !chosen(1) && !chosen(2) && chosen(4) &&
                    (CheckState)riser().Cells[0].Value==CheckState.Unchecked,"Clearing one group touched another file.");
                Click(grid,riser(),1);
                Require(chosen(0) && chosen(1) && !chosen(2) && !chosen(3),"Group selected hidden or unavailable members.");
                Click(grid,instance(2));
                Click(grid,instance(3));
                Require(chosen(2) && !chosen(3) && (CheckState)riser().Cells[0].Value==CheckState.Checked,
                    "Hidden members require manual selection and unavailable ones stay disabled.");
                Click(grid,riser());
                Require(!chosen(0) && !chosen(1) && !chosen(2),"A manually checked hidden instance survived clearing its group.");
                Click(grid,instance(0),1);
                Click(grid,riser(),expander);
                search.Text="Side:2";
                Require(grid.RowCount==1 && !chosen(1),"Parent path filter must return the exact instance.");
                Click(grid,instance(1));
                search.Clear();
                Require(grid.RowCount==5,"Filtering changed the expansion state.");
                Click(grid,riser(),expander);
                Click(grid,instance(0));
                Require(!chosen(0) && chosen(1) && (CheckState)riser().Cells[0].Value==CheckState.Indeterminate,
                    "Partial selection was lost after filtering.");
                Press(dialog,"ConfirmParts");
            });
            var expected=new[]{parts[1],parts[4],parts[5],parts[6]}.Select(p=>p.Name).ToArray();
            Require(!picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(expected),
                "A group name replaced individual occurrence paths or changed their order.");
            WithChecklist(host,dialog=>{
                var grid=Find<DataGridView>(dialog,"PartChoices");
                Require(PickerInstances(grid).Length==parts.Length,"Reopening lost occurrences.");
                Press(dialog,"SelectAllVisibleParts");
                Press(dialog,"CancelParts");
            });
            Require(!picker.AllVisibleSelected && picker.SelectedNames.SequenceEqual(expected),
                "Cancel did not restore individual group selections.");
            picker.LoadChoices(Enumerable.Range(1,40).Select(i=>new PartChoice {
                Name="Side:"+i+" / Block.par:1",SourceFile="Block"+((i-1)/2)+".par",Available=true }).ToList());
            WithChecklist(host,dialog=>{
                var grid=Find<DataGridView>(dialog,"PartChoices");
                int last=grid.RowCount-1;
                grid.FirstDisplayedScrollingRowIndex=last;
                Click(grid,grid.Rows[last],grid.Columns["ExpandPart"].Index);
                Require(grid.Rows[last].Displayed && grid.Rows[last+1].Displayed &&
                    grid.Rows[last+1].Tag is PartChoice,"Opening the bottom group left its first instance out of view.");
                Press(dialog,"ConfirmParts");
            });
            Require(picker.AllVisibleSelected && picker.SelectedNames.Length==40,
                "Expanding without editing must retain All Visible Parts.");
            Console.WriteLine("PASS picker grouping, expansion, hidden selections, availability, search and cancellation.");
        }
    }
}
