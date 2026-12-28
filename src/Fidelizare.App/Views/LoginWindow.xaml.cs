using System.Windows;
using Fidelizare.App.Infrastructure;

namespace Fidelizare.App.Views;

public partial class LoginWindow : Window
{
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

        Loaded += (_, _) => UsernameBox.Focus();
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
