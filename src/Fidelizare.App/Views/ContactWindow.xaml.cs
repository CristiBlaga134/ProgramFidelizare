using System.Windows;
using Fidelizare.App.Infrastructure;
using Fidelizare.Core.Model;

namespace Fidelizare.App.Views;

/// <summary>
/// Telefonul și e-mailul clientului de la casă. Restul datelor se schimbă din fișa
/// clientului, de către responsabil.
/// </summary>
public partial class ContactWindow : Window
{
    private readonly Customer _customer;

    public ContactWindow(Customer customer)
    {
        InitializeComponent();
        this.FitToWorkArea();

        _customer = customer;
        NameText.Text = customer.FullName;
        PhoneBox.Text = customer.Phone ?? string.Empty;
        EmailBox.Text = customer.Email ?? string.Empty;

        Loaded += (_, _) =>
        {
            PhoneBox.Focus();
            PhoneBox.SelectAll();
        };
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;

        var services = AppServices.Current;

        // Același e-mail poate fi al familiei, deci se întreabă, nu se refuză.
        if (services.Loyalty.FindExisting(null, EmailBox.Text) is { } other && other.Customer.Id != _customer.Id &&
            !string.Equals(EmailBox.Text.Trim(), _customer.Email, StringComparison.OrdinalIgnoreCase) &&
            !Dialogs.Confirm($"{other.Customer.FullName} are deja cont cu acest e-mail.\n\nÎl folosești și aici?"))
        {
            return;
        }

        var result = services.Loyalty.UpdateContact(_customer.Id, PhoneBox.Text, EmailBox.Text, services.RequireUser);

        if (result.Failed)
        {
            ErrorText.Text = result.Error;
            ErrorBanner.Visibility = Visibility.Visible;
            return;
        }

        DialogResult = true;
    }
}
