using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using YouOke.Mic.Core;

namespace YouOke.Desktop;

/// <summary>
/// The main screen, with the microphone beside it. The site runs unchanged in Windows' own
/// browser engine; the voice does not go through it.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>The person opened this app to play videos: do not wait for a press to let them have sound.</summary>
    private const string BrowserArguments = "--autoplay-policy=no-user-gesture-required";
    private const string RuntimePage = "https://developer.microsoft.com/microsoft-edge/webview2/";

    private readonly Site site;
    private bool isFullScreen;
    private WindowState stateBefore;

    public MainWindow(Site site, MicController mic)
    {
        this.site = site;
        DataContext = mic;
        InitializeComponent();
        Loaded += async (_, _) => await ShowSite();
    }

    private async Task ShowSite()
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, SettingsFile.BrowserFolder, new CoreWebView2EnvironmentOptions(BrowserArguments));
            await Page.EnsureCoreWebView2Async(environment);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            if (MessageBox.Show(this, "YouOke needs the Microsoft Edge WebView2 Runtime. Open its download page?", "YouOke", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                OpenInBrowser(RuntimePage);
            Close();
            return;
        }

        var page = Page.CoreWebView2;
        page.Settings.IsStatusBarEnabled = false;
        page.NavigationStarting += (_, e) =>
        {
            if (site.TargetOf(e.Uri) == LinkTarget.Here) return;
            e.Cancel = true;
            OpenInBrowser(e.Uri);
        };
        page.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (site.TargetOf(e.Uri) == LinkTarget.Here) page.Navigate(e.Uri);
            else OpenInBrowser(e.Uri);
        };
        // The site's own microphone would play the voice a second time, and late. This app's takes its place.
        page.PermissionRequested += (_, e) =>
        {
            if (e.PermissionKind != CoreWebView2PermissionKind.Microphone) return;
            e.State = CoreWebView2PermissionState.Deny;
            e.SavesInProfile = false;
            e.Handled = true;
            Dispatcher.BeginInvoke(() => ShowPanel(isInsteadOfSites: true));
        };
        page.ContainsFullScreenElementChanged += (_, _) => SetFullScreen(page.ContainsFullScreenElement);
        page.Navigate(site.Home.AbsoluteUri);
    }

    private void OpenInBrowser(string address)
    {
        if (site.TargetOf(address) == LinkTarget.Browser) Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
    }

    // Keys pressed in the page come here too, when they are not for typing.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F11) SetFullScreen(!isFullScreen);
        else if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control) TogglePanel();
        else
        {
            base.OnPreviewKeyDown(e);
            return;
        }
        e.Handled = true;
    }

    private void OnFullScreenButton(object sender, RoutedEventArgs e) => SetFullScreen(!isFullScreen);

    private void OnMicButton(object sender, RoutedEventArgs e) => TogglePanel();

    private void OnPanelClosed(object? sender, EventArgs e)
    {
        Panel.Visibility = Visibility.Collapsed;
        Page.Focus();
    }

    private void TogglePanel()
    {
        if (Panel.Visibility == Visibility.Visible) OnPanelClosed(this, EventArgs.Empty);
        else ShowPanel(isInsteadOfSites: false);
    }

    private void ShowPanel(bool isInsteadOfSites)
    {
        Panel.Visibility = Visibility.Visible;
        Panel.Open(isInsteadOfSites);
    }

    /// <summary>The whole of the screen the window is on, without the bar.</summary>
    private void SetFullScreen(bool on)
    {
        if (on == isFullScreen) return;
        isFullScreen = on;
        Bar.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (on) stateBefore = WindowState;
        // Windows only covers the taskbar when the window is maximized after it has lost its frame.
        WindowState = WindowState.Normal;
        WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = on ? ResizeMode.NoResize : ResizeMode.CanResize;
        WindowState = on ? WindowState.Maximized : stateBefore;
    }
}
