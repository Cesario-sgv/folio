using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Folio.Core;

namespace Folio
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool selfTest = false;
            foreach (var a in args)
                if (string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase)) selfTest = true;

            if (selfTest)
            {
                try { return SelfTest.Run(args); }
                catch (Exception ex)
                {
                    try { File.WriteAllText(Path.Combine(Environment.CurrentDirectory, "folio-selftest.txt"), "Falha inesperada no autoteste:\r\n" + ex); } catch { }
                    return 2;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ReportFatal(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ReportFatal(e.ExceptionObject as Exception);
            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                ReportFatal(ex);
                return 1;
            }
            return 0;
        }

        static void ReportFatal(Exception ex)
        {
            if (ex == null) return;
            string log = Path.Combine(Storage.Root, "folio-error.log");
            try
            {
                Directory.CreateDirectory(Storage.Root);
                File.AppendAllText(log, DateTime.Now.ToString("o") + "  " + ex + "\r\n\r\n");
            }
            catch { }
            try
            {
                MessageBox.Show("O Folio encontrou um problema inesperado.\r\n\r\n" + ex.Message +
                    "\r\n\r\nO erro foi registado em:\r\n" + log + "\r\n\r\nPodes reabrir a aplicação e continuar; as alterações já gravadas não se perdem.",
                    "Folio", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch { }
        }
    }
}
