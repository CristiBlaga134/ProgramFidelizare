using System.Windows;
using Fidelizare.App.Infrastructure;

namespace Fidelizare.App.Views;

/// <summary>
/// „Am uitat parola”, din ecranul de autentificare: administratorul își pune o
/// parolă nouă cu codul de recuperare. Celorlalți le spune la cine să meargă.
/// </summary>
public partial class RecoverPasswordWindow : Window
{
    public RecoverPasswordWindow()
    {
        InitializeComponent();
        this.FitToWorkArea();

        Loaded += (_, _) => CodeBox.Focus();
    }

    /// <summary>Contul a cărui parolă s-a schimbat, ca numele să apară deja completat la autentificare.</summary>
    public string? RecoveredUsername { get; private set; }

    private void OnRecover(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;

        if (PasswordBox.Password != ConfirmBox.Password)
        {
            ShowError("Cele două parole nu coincid.");
            ConfirmBox.Clear();
            ConfirmBox.Focus();
            return;
        }

        var result = AppServices.Current.Auth.RecoverPassword(CodeBox.Text, PasswordBox.Password);

        if (result.Failed)
        {
            ShowError(result.Error!);
            return;
        }

        RecoveredUsername = result.Value!.Username;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
    }
}
