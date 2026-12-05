using System.Runtime;
using System.Windows;
using YouOke.Mic.Core;

namespace YouOke.Desktop;

public partial class App : Application
{
    private Mutex? onlyOne;
    private MicController? mic;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Two copies would play the voice twice.
        onlyOne = new Mutex(initiallyOwned: true, "YouOke.Desktop", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("YouOke is already open.", "YouOke");
            Shutdown();
            return;
        }
        // The audio threads do not allocate, but tidying up after the window would still pause them.
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        mic = new MicController(SettingsFile.Load());
        MainWindow = new MainWindow(Site.FromArguments(e.Args), mic);
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        mic?.Dispose();
        onlyOne?.Dispose();
        base.OnExit(e);
    }
}
