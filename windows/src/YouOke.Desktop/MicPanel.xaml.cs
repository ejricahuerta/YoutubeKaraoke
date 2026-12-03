using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace YouOke.Desktop;

/// <summary>The microphone's settings, beside the main screen so the song stays in view.</summary>
public partial class MicPanel : UserControl
{
    private static readonly TimeSpan LevelEvery = TimeSpan.FromMilliseconds(33);

    private readonly DispatcherTimer levelTimer;

    public MicPanel()
    {
        InitializeComponent();
        levelTimer = new DispatcherTimer(LevelEvery, DispatcherPriority.Render, (_, _) => ShowLevel(), Dispatcher);
        levelTimer.Stop();
        IsVisibleChanged += (_, _) => levelTimer.IsEnabled = IsVisible;
    }

    public event EventHandler? Closed;

    private MicController Mic => (MicController)DataContext;

    /// <param name="isInsteadOfSites">The page asked for the mic: say why this opened.</param>
    public void Open(bool isInsteadOfSites)
    {
        SiteNote.Visibility = isInsteadOfSites ? Visibility.Visible : Visibility.Collapsed;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(OnSwitch));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape) return;
        e.Handled = true;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    private void ShowLevel() => Level.Width = Mic.ReadLevel() * ((FrameworkElement)Level.Parent).ActualWidth;

    private void OnDone(object sender, RoutedEventArgs e) => Closed?.Invoke(this, EventArgs.Empty);

    private void OnReset(object sender, RoutedEventArgs e) => Mic.ResetSound();

    private async void OnMeasure(object sender, RoutedEventArgs e) => await Mic.MeasureDelay();
}
