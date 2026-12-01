using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PartDisplay
{
    internal sealed class ViewPicker : Form
    {
        private readonly ListView list = new ListView {
            Name = "DrawingViews",
            View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false,
            ShowItemToolTips = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, Dock = DockStyle.Fill,
            AccessibleName = "Drawing views to receive settings from other views"
        };

        internal ViewPicker(List<Engine.ViewPlan> views, Icon icon)
        {
            Text = "Part Display – Drawing views";
            Icon = icon;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = false;
            ClientSize = new Size(650, 154 + 22 * Math.Min(10, Math.Max(4, views.Count)));
            MinimumSize = new Size(550, 255);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            layout.Controls.Add(new Label { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8),
                Text = "Each tag applies in its own view. Check views to also apply matching part settings from other views." }, 0, 0);

            list.Columns.Add("Sheet", 94);
            list.Columns.Add("Drawing view", 240);
            list.Columns.Add("Model", 178);
            list.Columns.Add("Local tags", 76);
            foreach (Engine.ViewPlan view in views)
            {
                var row = new ListViewItem(new[] { view.Sheet, view.Description, view.Model, view.Targets.Count.ToString() });
                row.Tag = view;
                row.ToolTipText = view.Label + (view.CanReceive ? "" : " – No tagged parts from another view of this assembly.");
                if (!view.CanReceive) row.ForeColor = SystemColors.GrayText;
                list.Items.Add(row);
            }
            list.ItemCheck += delegate(object sender, ItemCheckEventArgs e) {
                if (!((Engine.ViewPlan)list.Items[e.Index].Tag).CanReceive) e.NewValue = CheckState.Unchecked;
            };
            layout.Controls.Add(list, 0, 1);

            var buttons = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 5,
                Margin = new Padding(0, 8, 0, 0) };
            for (int i = 0; i < 5; i++) buttons.ColumnStyles.Add(i == 2
                ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
            var all = new Button { Name = "SelectAll", Text = "Select all", AutoSize = true };
            var clear = new Button { Name = "Clear", Text = "Clear", AutoSize = true };
            var apply = new Button { Name = "Apply", Text = "Apply", AutoSize = true, DialogResult = DialogResult.OK };
            var cancel = new Button { Name = "Cancel", Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            all.Click += delegate { CheckViews(true); };
            clear.Click += delegate { CheckViews(false); };
            buttons.Controls.Add(all, 0, 0);
            buttons.Controls.Add(clear, 1, 0);
            buttons.Controls.Add(apply, 3, 0);
            buttons.Controls.Add(cancel, 4, 0);
            layout.Controls.Add(buttons, 0, 2);
            AcceptButton = apply;
            CancelButton = cancel;
        }

        private void CheckViews(bool check)
        {
            foreach (ListViewItem item in list.Items)
                item.Checked = check && ((Engine.ViewPlan)item.Tag).CanReceive;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (DialogResult == DialogResult.OK)
                foreach (ListViewItem row in list.Items) ((Engine.ViewPlan)row.Tag).Receive = row.Checked;
            base.OnFormClosing(e);
        }
    }
}
