using System.Diagnostics;
using System.Windows;
using Fidelizare.App.Infrastructure;
using Fidelizare.Core.Services;

namespace Fidelizare.App.Views;

/// <summary>
/// Anunțul unei versiuni noi și instalarea ei. Nimic nu se întâmplă fără clic:
/// actualizarea închide programul, deci momentul îl alege cine lucrează la casă.
/// </summary>
public partial class UpdateWindow : Window
{
    private readonly ReleaseInfo _release;
    private CancellationTokenSource? _download;

    public UpdateWindow(ReleaseInfo release)
    {
        InitializeComponent();
        this.FitToWorkArea();

        _release = release;

        HeadingText.Text = $"Versiunea {release.Version} este disponibilă";
        VersionText.Text =
            $"Ai acum versiunea {UpdateService.CurrentVersion}." +
            (release.PublishedAt is { } at ? $" Versiunea nouă a fost publicată pe {at:dd.MM.yyyy}." : string.Empty) +
            (release.SetupSize > 0 ? $" Descărcarea are {release.SetupSize / 1_048_576d:N0} MB." : string.Empty);

        NotesBox.Text = string.IsNullOrWhiteSpace(release.Notes)
            ? "Nu există o descriere a schimbărilor."
            : release.Notes.Trim();

        PageButton.Visibility = release.PageUrl is null ? Visibility.Collapsed : Visibility.Visible;

        if (!release.CanInstall)
        {
            UpdateButton.IsEnabled = false;
            ShowError("Versiunea nu are installer sau amprentă publicată, deci nu se poate instala automat. " +
                      "O poți descărca de pe pagina versiunii.");
        }
    }

    /// <summary>Adevărat dacă installerul a pornit, deci programul trebuie să se închidă.</summary>
    public bool InstallStarted { get; private set; }

    private async void OnUpdate(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;
        UpdateButton.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        _download = new CancellationTokenSource();

        try
        {
            StatusText.Text = "Se face copia de siguranță a datelor…";
            var backup = await Task.Run(() => UpdateService.BackupBeforeUpdate(_release));

            StatusText.Text = "Se descarcă versiunea nouă…";
            var progress = new Progress<double>(value =>
            {
                DownloadProgress.Value = value;
                StatusText.Text = $"Se descarcă versiunea nouă… {value:P0}";
            });

            var setup = await UpdateService.DownloadAsync(_release, progress, _download.Token);

            StatusText.Text = "Amprenta a fost verificată. Pornește instalarea…";

            if (!UpdateService.LaunchInstaller(setup))
            {
                ShowError("Instalarea are nevoie de drepturi de administrator, iar cererea a fost refuzată. " +
                          "Programul a rămas deschis. Încearcă din nou cu cineva care are parola de administrator Windows.");
                UpdateButton.IsEnabled = true;
                ProgressPanel.Visibility = Visibility.Collapsed;
                return;
            }

            StatusText.Text = $"Instalarea a pornit. Copia datelor: {backup}";

            // Installerul înlocuiește executabilul, deci programul trebuie să se
            // închidă. O face fereastra principală, după ce se închide acest dialog.
            InstallStarted = true;
            DialogResult = true;
        }
        catch (OperationCanceledException)
        {
            ProgressPanel.Visibility = Visibility.Collapsed;
            UpdateButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            ShowError($"Actualizarea nu s-a putut face: {ex.Message}");
            ProgressPanel.Visibility = Visibility.Collapsed;
            UpdateButton.IsEnabled = true;
        }
        finally
        {
            _download?.Dispose();
            _download = null;
        }
    }

    private void OnLater(object sender, RoutedEventArgs e)
    {
        _download?.Cancel();
        DialogResult = false;
    }

    private void OnOpenPage(object sender, RoutedEventArgs e)
    {
        if (_release.PageUrl is null)
            return;

        try
        {
            Process.Start(new ProcessStartInfo(_release.PageUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError($"Pagina nu a putut fi deschisă: {ex.Message}");
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _download?.Cancel();
        base.OnClosing(e);
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
    }
}
