using System.Windows;
using Fidelizare.App.Infrastructure;

namespace Fidelizare.App.Views;

/// <summary>Fila Sistem: verificarea versiunilor noi.</summary>
public partial class AdminView
{
    private void LoadUpdates()
    {
        AutoUpdateCheck.IsChecked = UpdateService.IsAutoCheckEnabled();
        UpdateStatusText.Text = $"Versiunea instalată: {UpdateService.CurrentVersion}";
    }

    private void OnAutoUpdateChanged(object sender, RoutedEventArgs e) =>
        UpdateService.SetAutoCheck(AutoUpdateCheck.IsChecked == true);

    private async void OnCheckUpdateNow(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        UpdateStatusText.Text = "Se verifică…";

        try
        {
            var release = await UpdateService.CheckAsync(CancellationToken.None);

            if (release is null)
            {
                UpdateStatusText.Text = $"Ai cea mai nouă versiune ({UpdateService.CurrentVersion}).";
                return;
            }

            UpdateStatusText.Text = $"Versiunea {release.Version} este disponibilă.";

            if (Window.GetWindow(this) is MainWindow main)
            {
                main.OfferUpdate(release);
                main.ShowUpdate(release);
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = "Verificarea nu s-a putut face. Calculatorul are acces la internet?";
            Dialogs.Warn($"Verificarea versiunii noi nu a reușit: {ex.Message}");
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }
}
