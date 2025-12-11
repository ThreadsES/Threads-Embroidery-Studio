using Microsoft.UI.Xaml;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ThreadsES.WinUI;

public partial class App : MauiWinUIApplication
{
    public App()
    {
        InitializeComponent();
        UnhandledException += App_UnhandledException; // Always attach, not just DEBUG
    }

    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        var ex = e.Exception;
        Debug.WriteLine($"[UNHANDLED] {ex?.GetType().Name}: {e.Message}");
        if (ex != null) 
        {
            Debug.WriteLine($"HResult: 0x{ex.HResult:X8}");
            Debug.WriteLine(ex.ToString());
        }
        
        // Always try to handle and continue (especially COM exceptions)
        e.Handled = true;
        Debug.WriteLine("[UNHANDLED] Exception marked as handled, attempting to continue...");
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

