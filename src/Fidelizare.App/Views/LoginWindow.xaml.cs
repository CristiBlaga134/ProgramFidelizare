using System.Windows;
using Fidelizare.App.Infrastructure;
using Fidelizare.Core.Services;

namespace Fidelizare.App.Views;

public partial class LoginWindow : Window
{
    private ReleaseInfo? _availableUpdate;

    public LoginWindow()
    {
        InitializeComponent();
        this.FitToWorkArea();

        var rules = AppServices.Current.Loyalty.GetRules();
        ProgramNameText.Text = rules.ProgramName;
        StoreNameText.Text = rules.StoreName;

        var logo = Branding.LoadLogo();
        if (logo is not null)
        {
            LogoImage.Source = logo;
            LogoImage.Visibility = Visibility.Visible;
        }

        Loaded += async (_, _) =>
        {
            UsernameBox.Focus();
            await CheckForUpdatesAsync();
        };
    }

    /// <summary>
    /// Versiunea nouă se anunță și aici, nu doar în fereastra principală: dacă tocmai
    /// autentificarea are o problemă, corectura ei nu ar mai ajunge altfel la magazin.
    /// Fără parolă se poate doar instala versiunea publicată, iar Windows cere oricum
    /// drepturi de administrator pentru asta.
    /// </summary>
    private async Task CheckForUpdatesAsync()
    {
        _availableUpdate = await UpdateService.CheckQuietlyAsync();

        if (_availableUpdate is null)
            return;

        UpdateBannerText.Text = $"Versiunea {_availableUpdate.Version} a programului este disponibilă.";
        UpdateBanner.Visibility = Visibility.Visible;
    }

    private void OnShowUpdate(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is null)
            return;

        var update = new UpdateWindow(_availableUpdate) { Owner = this };
        update.ShowDialog();

        // Fără autentificare, programul se închide singur, iar installerul poate
        // înlocui executabilul.
        if (update.InstallStarted)
            DialogResult = false;
    }

    private void OnLogin(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;
        InfoText.Visibility = Visibility.Collapsed;

        var services = AppServices.Current;
        var result = services.Auth.Login(UsernameBox.Text, PasswordBox.Password);

        if (result.Failed)
        {
            ErrorText.Text = result.Error;
            ErrorBanner.Visibility = Visibility.Visible;
            PasswordBox.Clear();
            PasswordBox.Focus();
            return;
        }

        var user = result.Value!;
        services.SignIn(user);

        // Un cont cu parolă resetată de administrator nu poate lucra până nu își
        // pune o parolă proprie: altfel cel care a resetat-o ar putea opera în numele lui.
        if (user.MustChangePassword)
        {
            var change = new ChangePasswordWindow(mandatory: true) { Owner = this };

            if (change.ShowDialog() != true)
            {
                services.SignOut();
                ErrorText.Text = "Schimbarea parolei este obligatorie la prima autentificare.";
                ErrorBanner.Visibility = Visibility.Visible;
                PasswordBox.Clear();
                return;
            }

            services.RefreshCurrentUser();
        }
        else if (services.Auth.NeedsRecoveryCode(user))
        {
            // Acum e singurul moment în care parola e la îndemână, deci codul se
            // poate face fără să fie cerută din nou. Cine alege „Mai târziu” intră
            // în program și este întrebat iar data viitoare.
            new RecoveryCodeWindow(user, PasswordBox.Password) { Owner = this }.ShowDialog();
        }

        DialogResult = true;
    }

    private void OnForgotPassword(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;
        InfoText.Visibility = Visibility.Collapsed;

        var recover = new RecoverPasswordWindow { Owner = this };

        if (recover.ShowDialog() != true)
            return;

        UsernameBox.Text = recover.RecoveredUsername;
        PasswordBox.Clear();
        PasswordBox.Focus();

        InfoText.Text = $"Parola pentru {recover.RecoveredUsername} a fost schimbată. Intră cu parola nouă.";
        InfoText.Visibility = Visibility.Visible;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
