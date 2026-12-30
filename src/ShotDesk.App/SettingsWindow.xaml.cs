using System.Windows;
using System.Windows.Controls;
using ShotDesk.Core;

namespace ShotDesk.App;

/// <summary>
/// Modaler Dialog zur Auswahl des globalen Aufnahme-Hotkeys. Er validiert die
/// Eingabe selbstständig und gibt die gewählte Kombination erst nach „Übernehmen“
/// über <see cref="SelectedHotkey"/> zurück; die eigentliche Registrierung erfolgt
/// anschließend im Hauptfenster, damit ein belegter Hotkey sauber abgelehnt werden kann.
/// </summary>
public partial class SettingsWindow : Window
{
    private bool _isInitializing = true;

    public SettingsWindow(HotkeyGesture currentHotkey, bool automaticUpdateCheck = true)
    {
        InitializeComponent();

        KeyComboBox.ItemsSource = HotkeyCatalog.All;
        SetSelection(currentHotkey.IsValid ? currentHotkey : HotkeyGesture.Default);
        AutomaticUpdateCheckBox.IsChecked = automaticUpdateCheck;
        _isInitializing = false;
        UpdatePreview();
    }

    /// <summary>Die bestätigte Auswahl; erst nach <see cref="Window.DialogResult"/> = <c>true</c> gesetzt.</summary>
    public HotkeyGesture? SelectedHotkey { get; private set; }

    /// <summary>Die aktuell im Dialog eingestellte Option „Beim Start automatisch nach Updates suchen“.</summary>
    public bool AutomaticUpdateCheck => AutomaticUpdateCheckBox.IsChecked == true;

    /// <summary>Setzt die Bedienelemente auf eine Kombination, ohne Ereignisse auszulösen.</summary>
    private void SetSelection(HotkeyGesture gesture)
    {
        ControlCheckBox.IsChecked = gesture.Modifiers.HasFlag(HotkeyModifiers.Control);
        AltCheckBox.IsChecked = gesture.Modifiers.HasFlag(HotkeyModifiers.Alt);
        ShiftCheckBox.IsChecked = gesture.Modifiers.HasFlag(HotkeyModifiers.Shift);
        KeyComboBox.SelectedValue = gesture.Key;
    }

    private void OnHotkeyInputChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        UpdatePreview();
    }

    private void OnKeySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        UpdatePreview();
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;
        try
        {
            SetSelection(HotkeyGesture.Default);
        }
        finally
        {
            _isInitializing = false;
        }

        UpdatePreview();
    }

    private void OnApplyClick(object sender, RoutedEventArgs e)
    {
        if (!TryBuildHotkey(out HotkeyGesture gesture, out string? error))
        {
            ShowValidation(error ?? "Der gewählte Hotkey ist ungültig.");
            return;
        }

        SelectedHotkey = gesture;
        DialogResult = true;
    }

    private void UpdatePreview()
    {
        if (!TryBuildHotkey(out HotkeyGesture gesture, out string? error))
        {
            PreviewText.Text = "unvollständig";
            ValidationText.Text = error;
            ValidationText.Visibility = Visibility.Visible;
            ApplyButton.IsEnabled = false;
            return;
        }

        PreviewText.Text = gesture.DisplayName;
        ValidationText.Visibility = Visibility.Collapsed;
        ApplyButton.IsEnabled = true;
    }

    private bool TryBuildHotkey(out HotkeyGesture gesture, out string? error)
    {
        HotkeyModifiers modifiers = HotkeyModifiers.None;
        if (ControlCheckBox.IsChecked == true)
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (AltCheckBox.IsChecked == true)
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (ShiftCheckBox.IsChecked == true)
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (KeyComboBox.SelectedValue is not HotkeyKey key)
        {
            gesture = default;
            error = "Bitte eine Taste auswählen.";
            return false;
        }

        var candidate = new HotkeyGesture(modifiers, key);
        if (!candidate.IsValid)
        {
            gesture = default;
            error = "Bitte mindestens eine Modifikatortaste (Strg, Alt oder Umschalt) auswählen.";
            return false;
        }

        gesture = candidate;
        error = null;
        return true;
    }

    private void ShowValidation(string message)
    {
        ValidationText.Text = message;
        ValidationText.Visibility = Visibility.Visible;
    }
}
