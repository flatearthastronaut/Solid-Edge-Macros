using System;
using System.Windows.Forms;
[assembly: System.Reflection.AssemblyTitle("Turbo Callouts")]
[assembly: System.Reflection.AssemblyVersion("1.13.0.0")]
namespace TurboCallout
{
    internal static class Program
    {
        [STAThread] static void Main()
        {
            Hammill.Automation.SingleInstanceWindow.Run(@"Local\Hammill.Macros.Turbo Callouts", "Turbo Callouts", delegate
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var form = new MainForm()) Application.Run(form);
            });
        }
    }
}
