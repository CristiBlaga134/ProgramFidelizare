using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Fidelizare.App.Infrastructure;
using Fidelizare.App.ViewModels;

namespace Fidelizare.App.Views;

/// <summary>
/// Ecranul de casă. Codul din spate se ocupă doar de lucrurile care țin de
/// tastatură și de ferestre; restul stă în modelul de vizualizare.
/// </summary>
public partial class PosView : UserControl, IRefreshable
{
    private readonly PosViewModel _model = new();
    private readonly CustomFieldsEditor _requiredFields;
    private readonly DispatcherTimer _undoTimer = new() { Interval = TimeSpan.FromSeconds(20) };

    public PosView()
    {
        InitializeComponent();
        DataContext = _model;
        _requiredFields = new CustomFieldsEditor(RequiredFieldsPanel);

        // Fișa completă, cu istoric și corecții, este treaba responsabilului.
        FullRecordButton.Visibility = AppServices.Current.RequireUser.CanManagePoints
            ? Visibility.Visible
            : Visibility.Collapsed;

        _model.StepChanged += (_, _) => OnStepChanged();

        // Cursorul stă mereu unde urmează să se scrie, ca lucrul să meargă fără mouse.
        Loaded += (_, _) => FocusStep();

        // „Am greșit” dispare singur când îi trece vremea, chiar dacă nimeni nu
        // atinge programul între timp.
        _undoTimer.Tick += (_, _) => RefreshUndoableQuietly();
        Loaded += (_, _) => _undoTimer.Start();
        Unloaded += (_, _) => _undoTimer.Stop();
    }

    private void RefreshUndoableQuietly()
    {
        try
        {
            _model.RefreshUndoable();
        }
        catch (Exception)
        {
            // O bază de date ocupată o clipă nu trebuie să scoată un mesaj la casă.
        }
    }

    public void Refresh()
    {
        _model.ReloadRules();
        _model.ReloadCustomer();
        _model.RefreshUndoable();
        FocusStep();
    }

    private void OnStepChanged()
    {
        if (_model.Step == PosStep.Enroll)
        {
            // La casă se cer doar câmpurile fără de care contul nu se poate salva.
            _requiredFields.Build(AppServices.Current.Loyalty.GetCustomFields().Where(f => f.IsRequired).ToList());
        }

        FocusStep();
    }

    /// <summary>
    /// Pune cursorul în primul câmp de completat. Amânat până după afișare: un câmp
    /// dintr-un pas abia deschis nu poate primi cursorul mai devreme.
    /// </summary>
    private void FocusStep() => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        var target = _model.Step switch
        {
            PosStep.Sale => GrossInput,
            PosStep.Enroll when _model.NewLastName.Length == 0 => NewLastNameBox,
            PosStep.Enroll when _model.NewFirstName.Length == 0 => NewFirstNameBox,
            PosStep.Enroll => NewContactBox,
            _ => SearchInput,
        };

        target.Focus();
        target.SelectAll();
    });

    /// <summary>Enter după telefon sau e-mail caută clientul, fără niciun clic.</summary>
    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        _model.Search();
        e.Handled = true;
    }

    /// <summary>Enter în câmpurile bonului înregistrează vânzarea, ca la o casă de marcat.</summary>
    private void OnAmountKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        if (_model.RecordSaleCommand.CanExecute(null))
            _model.RecordSaleCommand.Execute(null);

        e.Handled = true;
    }

    private void OnEnrollKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        _model.Enroll(_requiredFields.Read(), allowSameEmail: false);
        e.Handled = true;
    }

    private void OnEnroll(object sender, RoutedEventArgs e) =>
        _model.Enroll(_requiredFields.Read(), allowSameEmail: false);

    private void OnEnrollAnyway(object sender, RoutedEventArgs e) =>
        _model.Enroll(_requiredFields.Read(), allowSameEmail: true);

    /// <summary>Formularul complet, cu ce s-a scris deja: zi de naștere, observații, câmpurile magazinului.</summary>
    private void OnMoreDetails(object sender, RoutedEventArgs e)
    {
        var dialog = new CustomerWindow(draft: _model.BuildNewCustomer(_requiredFields.Read()))
        {
            Owner = Window.GetWindow(this),
        };

        if (dialog.ShowDialog() == true && dialog.SavedCustomer is not null)
            _model.ContinueWithNewCustomer(dialog.SavedCustomer);
    }

    private void OnChangeContact(object sender, RoutedEventArgs e)
    {
        if (_model.Summary is null)
            return;

        var dialog = new ContactWindow(_model.Summary.Customer) { Owner = Window.GetWindow(this) };

        if (dialog.ShowDialog() == true)
            _model.ReloadCustomer();

        FocusStep();
    }

    private void OnReturn(object sender, RoutedEventArgs e)
    {
        var dialog = new ReturnWindow(customer: _model.Summary?.Customer) { Owner = Window.GetWindow(this) };

        if (dialog.ShowDialog() == true)
        {
            _model.ReloadCustomer();
            _model.RefreshUndoable();
        }

        FocusStep();
    }

    private void OnOpenStaffAccounts(object sender, RoutedEventArgs e) =>
        (Window.GetWindow(this) as MainWindow)?.ShowUserAccounts();

    private void OnOpenCustomer(object sender, RoutedEventArgs e)
    {
        if (_model.Summary is null)
            return;

        var dialog = new CustomerDetailWindow(_model.Summary.Customer.Id)
        {
            Owner = Window.GetWindow(this),
        };

        dialog.ShowDialog();

        // Fișa permite corecții de puncte și anulări, deci soldul poate fi diferit.
        _model.ReloadCustomer();
        FocusStep();
    }
}
