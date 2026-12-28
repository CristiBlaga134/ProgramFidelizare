using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Fidelizare.App.Infrastructure;
using Fidelizare.Core.Model;
using Fidelizare.Core.Services;
using Microsoft.Win32;

namespace Fidelizare.App.Views;

/// <summary>
/// Arată administratorului codul de recuperare, o singură dată.
///
/// Codul intră în folosință abia după „Am notat codul”. Dacă fereastra se închide
/// înainte, nu se schimbă nimic: un cod pe care nu l-a văzut nimeni ar da doar
/// impresia că parola se poate recupera.
/// </summary>
public partial class RecoveryCodeWindow : Window
{
    private readonly AppUser _user;
    private readonly string? _password;

    /// <param name="password">
    /// Parola, când tocmai a fost tastată la autentificare; altfel null și se cere aici.
    /// </param>
    public RecoveryCodeWindow(AppUser user, string? password = null)
    {
        InitializeComponent();
        this.FitToWorkArea();

        _user = user;
        _password = password;

        CodeBox.Text = RecoveryCode.Generate();
        ContextText.Text =
            $"Dacă {user.Username} își uită parola, cu acest cod își poate pune alta din ecranul de " +
            "autentificare. Fără cod și fără alt administrator, parola nu se mai poate recupera.";

        PasswordPanel.Visibility = password is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnWrittenChanged(object sender, RoutedEventArgs e) =>
        ConfirmButton.IsEnabled = WrittenCheck.IsChecked == true;

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;

        var result = AppServices.Current.Auth.SetRecoveryCode(
            _user.Id, CodeBox.Text, _password ?? PasswordBox.Password);

        if (result.Failed)
        {
            ShowError(result.Error!);
            PasswordBox.Clear();
            PasswordBox.Focus();
            return;
        }

        DialogResult = true;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(CodeBox.Text);
            StatusText.Text = "Codul a fost copiat.";
        }
        catch (COMException)
        {
            // Alt program ține clipboardul blocat; codul se poate scrie de mână.
            ShowError("Codul nu a putut fi copiat. Scrie-l de mână sau salvează-l într-un fișier.");
        }
    }

    private void OnSaveToFile(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Salvează codul de recuperare",
            FileName = "cod-recuperare.txt",
            Filter = "Text (*.txt)|*.txt",
            AddExtension = true,
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            File.WriteAllLines(dialog.FileName,
            [
                "Cod de recuperare pentru Programul de fidelizare",
                $"Magazin: {AppServices.Current.Loyalty.GetRules().StoreName}",
                $"Cont: {_user.Username}",
                $"Cod: {CodeBox.Text}",
                $"Făcut pe: {AppServices.Current.Clock.Now:dd.MM.yyyy}",
            ]);

            StatusText.Text = $"Salvat în {dialog.FileName}. Mută-l de pe acest calculator, pe un stick sau pe hârtie.";
        }
        catch (Exception ex)
        {
            ShowError($"Fișierul nu a putut fi salvat: {ex.Message}");
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
    }
}
