using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace TokiCast.WinUI3;

public partial class App : Application
{
    public static MainWindow? MainWindow { get; private set; }

    public App()
    {
        InitializeComponent();
        // 全局兜底：未处理异常不再直接闪退，弹窗显示错误信息。
        UnhandledException += OnUnhandledException;
    }

    private async void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        try
        {
            var root = MainWindow?.Content?.XamlRoot;
            if (root is null) return;
            var dialog = new ContentDialog
            {
                Title = "出错了",
                Content = $"应用遇到了未处理的错误：\n{e.Message}\n\n请把这段错误信息发给开发者。",
                CloseButtonText = "知道了",
                XamlRoot = root,
            };
            await dialog.ShowAsync();
        }
        catch
        {
            // 弹窗本身失败时不再抛，避免二次崩溃。
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
#if DEBUG
        var resultPath = Environment.GetEnvironmentVariable("TOKICAST_CI_LOCAL_DATA_RESULT");
        if (!string.IsNullOrWhiteSpace(resultPath))
        {
            _ = RunLocalDataTestAsync(resultPath);
            return;
        }
#endif
        MainWindow = new MainWindow();
        MainWindow.Activate();
    }
#if DEBUG
    private async Task RunLocalDataTestAsync(string path)
    {
        try
        {
            await Services.LocalTransportSmoke.RunAsync().WaitAsync(TimeSpan.FromSeconds(45));
            System.IO.File.WriteAllText(path, "PASS: two peers, offer/answer, chat both ways, cursor, closure");
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(path, "FAIL: " + ex);
            Environment.Exit(1);
        }
    }
#endif
}
