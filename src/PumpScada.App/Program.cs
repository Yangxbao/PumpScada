namespace PumpScada.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ShowFatal(e.ExceptionObject as Exception);

        AppRuntime? runtime = null;
        try
        {
            runtime = new AppRuntime(AppContext.BaseDirectory);
            using var form = new MainForm(runtime);
            runtime.Start();
            Application.Run(form);
        }
        catch (Exception ex)
        {
            ShowFatal(ex);
        }
        finally
        {
            runtime?.Dispose();
        }
    }

    private static void ShowFatal(Exception? exception)
    {
        MessageBox.Show(
            $"程序发生异常：\r\n\r\n{exception?.Message}\r\n\r\n{exception?.StackTrace}",
            "PumpScada",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
