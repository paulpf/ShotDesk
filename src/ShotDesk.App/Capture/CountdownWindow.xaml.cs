using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ShotDesk.App.Capture;

/// <summary>
/// Kleines, oberstes Hinweisfenster für die verzögerte Aufnahme. Es zählt die
/// verbleibenden Sekunden herunter und meldet entweder <see cref="Completed"/>
/// (Zeit abgelaufen, Aufnahme fortsetzen) oder <see cref="Cancelled"/> (Esc,
/// Abbrechen-Schaltfläche oder Schließen des Fensters). Das Fenster schließt sich
/// vor dem Fortsetzen selbst, damit es nicht im Screenshot erscheint.
/// </summary>
public partial class CountdownWindow : Window
{
    private readonly DispatcherTimer _timer;
    private int _remainingSeconds;
    private bool _isFinished;

    public CountdownWindow(int seconds)
    {
        if (seconds < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), "Der Countdown muss mindestens eine Sekunde dauern.");
        }

        _remainingSeconds = seconds;
        InitializeComponent();
        SecondsText.Text = seconds.ToString();
        MessageText.Text = $"Der Screenshot wird in {seconds} {(seconds == 1 ? "Sekunde" : "Sekunden")} aufgenommen.";

        _timer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _timer.Tick += OnTimerTick;
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    /// <summary>Wird ausgelöst, sobald die Wartezeit vollständig abgelaufen ist.</summary>
    public event EventHandler? Completed;

    /// <summary>Wird ausgelöst, wenn der Benutzer den Countdown abbricht oder das Fenster schließt.</summary>
    public event EventHandler? Cancelled;

    /// <summary>Verbleibende Sekunden; für Tests und Diagnose einsehbar.</summary>
    internal int RemainingSeconds => _remainingSeconds;

    /// <summary>True, sobald das Fenster abgeschlossen oder abgebrochen wurde.</summary>
    internal bool IsFinished => _isFinished;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _timer.Start();
        Activate();
        Focus();
        CancelButton.Focus();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        Loaded -= OnLoaded;
        Closed -= OnClosed;

        // Schließen ohne vorheriges Completed (z. B. Alt+F4) gilt als Abbruch.
        Cancel();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        AdvanceOneSecond();
    }

    /// <summary>Zählt eine Sekunde herunter und schließt bei Erreichen von null regulär ab.</summary>
    internal void AdvanceOneSecond()
    {
        if (_isFinished)
        {
            return;
        }

        _remainingSeconds = Math.Max(0, _remainingSeconds - 1);
        if (_remainingSeconds == 0)
        {
            Finish(completed: true);
            return;
        }

        SecondsText.Text = _remainingSeconds.ToString();
        MessageText.Text = $"Der Screenshot wird in {_remainingSeconds} {(_remainingSeconds == 1 ? "Sekunde" : "Sekunden")} aufgenommen.";
    }

    /// <summary>Bricht den Countdown ab; mehrfache Aufrufe sind unschädlich.</summary>
    internal void Cancel()
    {
        Finish(completed: false);
    }

    private void Finish(bool completed)
    {
        if (_isFinished)
        {
            return;
        }

        _isFinished = true;
        _timer.Stop();

        if (completed)
        {
            Completed?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            Cancelled?.Invoke(this, EventArgs.Empty);
        }

        Close();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Cancel();
    }
}
