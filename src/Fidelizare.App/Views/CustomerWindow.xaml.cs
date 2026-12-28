using System.Windows;
using Fidelizare.App.Infrastructure;
using Fidelizare.Core.Model;

namespace Fidelizare.App.Views;

/// <summary>
/// Formularul de înscriere și de modificare a unui client.
///
/// Aceeași fereastră servește ambele scopuri: câmpurile sunt identice, iar
/// diferența este doar dacă la salvare se creează un client nou sau se
/// actualizează unul existent.
/// </summary>
public partial class CustomerWindow : Window
{
    private readonly Customer? _existing;
    private readonly CustomFieldsEditor _customFields;

    /// <param name="existing">Clientul de modificat, sau null pentru unul nou.</param>
    /// <param name="draft">Datele deja scrise la casă, când înscrierea continuă aici.</param>
    public CustomerWindow(Customer? existing = null, Customer? draft = null)
    {
        InitializeComponent();
        this.FitToWorkArea();

        _existing = existing;
        _customFields = new CustomFieldsEditor(CustomFieldsPanel);

        if (existing is null)
        {
            var rules = AppServices.Current.Loyalty.GetRules();

            TitleText.Text = "Client nou";
            SubtitleText.Text = rules.WelcomeBonusPoints > 0
                ? $"La înscriere clientul primește {rules.WelcomeBonusPoints} puncte."
                : "Completează datele clientului.";

            SaveButton.Content = "Înscrie clientul";
        }
        else
        {
            TitleText.Text = "Modifică datele clientului";
            SubtitleText.Text = $"Înscris pe {existing.EnrolledAt:dd.MM.yyyy}.";
            SaveButton.Content = "Salvează";
            ActiveCheck.Visibility = Visibility.Visible;
            ActiveCheck.IsChecked = existing.IsActive;

            // Clientul primit poate veni din lista de clienți, care nu încarcă și
            // valorile câmpurilor proprii. Reluat de aici, formularul le arată pe
            // cele reale — altfel ar apărea goale, iar salvarea le-ar șterge.
            existing = AppServices.Current.Loyalty.GetCustomer(existing.Id) ?? existing;
        }

        if ((existing ?? draft) is { } source)
            Fill(source);

        _customFields.Build(AppServices.Current.Loyalty.GetCustomFields(), (existing ?? draft)?.CustomValues);

        Loaded += (_, _) => LastNameBox.Focus();
    }

    private void Fill(Customer source)
    {
        LastNameBox.Text = source.LastName;
        FirstNameBox.Text = source.FirstName;
        PhoneBox.Text = source.Phone ?? string.Empty;
        EmailBox.Text = source.Email ?? string.Empty;
        NotesBox.Text = source.Notes ?? string.Empty;
        BirthDatePicker.SelectedDate = source.BirthDate;
        ConsentCheck.IsChecked = source.MarketingConsent;
    }

    /// <summary>Clientul rezultat, disponibil după închiderea cu succes a ferestrei.</summary>
    public Customer? SavedCustomer { get; private set; }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        ErrorBanner.Visibility = Visibility.Collapsed;

        var services = AppServices.Current;

        var customer = new Customer
        {
            Id = _existing?.Id ?? 0,
            LastName = LastNameBox.Text.Trim(),
            FirstName = FirstNameBox.Text.Trim(),
            Phone = PhoneBox.Text.Trim(),
            Email = EmailBox.Text.Trim(),

            // Codul intern nu se vede și nu se schimbă; la un client nou se generează singur.
            CardCode = _existing?.CardCode ?? string.Empty,
            Notes = string.IsNullOrWhiteSpace(NotesBox.Text) ? null : NotesBox.Text.Trim(),
            BirthDate = BirthDatePicker.SelectedDate,
            MarketingConsent = ConsentCheck.IsChecked == true,
            IsActive = _existing is null || ActiveCheck.IsChecked == true,
            EnrolledAt = _existing?.EnrolledAt ?? services.Clock.Now,
            ConsentAt = _existing?.ConsentAt,
        };

        foreach (var (fieldId, value) in _customFields.Read())
            customer.CustomValues[fieldId] = value;

        if (_existing is null)
        {
            if (services.Loyalty.FindExisting(null, customer.Email) is { } sameEmail &&
                !Dialogs.Confirm($"{sameEmail.Customer.FullName} are deja cont cu acest e-mail.\n\n" +
                                 "Faci totuși un cont nou?"))
            {
                return;
            }

            var result = services.Loyalty.EnrollAtCounter(customer, services.RequireUser);

            if (result.Failed)
            {
                ShowError(result.Error!);
                return;
            }

            SavedCustomer = result.Value;
        }
        else
        {
            var result = services.Loyalty.UpdateCustomer(customer, services.RequireUser);

            if (result.Failed)
            {
                ShowError(result.Error!);
                return;
            }

            SavedCustomer = customer;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
    }
}
