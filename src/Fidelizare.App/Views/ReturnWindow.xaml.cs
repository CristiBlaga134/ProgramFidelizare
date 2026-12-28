using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Fidelizare.App.Infrastructure;
using Fidelizare.Core.Abstractions;
using Fidelizare.Core.Model;
using Fidelizare.Core.Services;

namespace Fidelizare.App.Views;

/// <summary>
/// Returul unei părți dintr-un bon. Se deschide fie din fișa clientului, cu bonul
/// deja ales, fie de la casă, unde se alege bonul din lista clientului sau, dacă
/// magazinul trece numerele de bon, se caută direct după număr.
///
/// Programul nu știe ce produse au fost pe bon, deci se introduce valoarea celor
/// returnate, așa cum apare pe documentul de retur al casei de marcat.
/// </summary>
public partial class ReturnWindow : Window
{
    private readonly bool _receiptNumbers = AppServices.Current.Loyalty.GetRules().AskReceiptNumber;
    private Purchase? _purchase;

    /// <param name="purchase">Bonul ales deja, din fișa clientului.</param>
    /// <param name="customer">Clientul aflat pe ecranul de casă, dacă e vreunul.</param>
    public ReturnWindow(Purchase? purchase = null, Customer? customer = null)
    {
        InitializeComponent();
        this.FitToWorkArea();

        if (_receiptNumbers)
            SearchLabel.Text = "NUMĂRUL BONULUI, TELEFON, E-MAIL SAU NUME";

        if (purchase is not null)
        {
            ReceiptPanel.Visibility = Visibility.Collapsed;
            ShowPurchase(purchase);
            Loaded += (_, _) => AmountBox.Focus();
        }
        else if (customer is not null)
        {
            ReceiptPanel.Visibility = Visibility.Collapsed;
            ShowPurchasesOf(customer);
        }
        else
        {
            Loaded += (_, _) => ReceiptBox.Focus();
        }
    }

    private void OnReceiptKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        FindReceipt();
        e.Handled = true;
    }

    private void OnFindReceipt(object sender, RoutedEventArgs e) => FindReceipt();

    private void FindReceipt()
    {
        HideError();
        ClearPurchase();
        PurchasesPanel.Visibility = Visibility.Collapsed;

        var text = ReceiptBox.Text.Trim();
        if (text.Length == 0)
        {
            ShowError("Scrie telefonul, e-mailul sau numele clientului.");
            return;
        }

        var loyalty = AppServices.Current.Loyalty;

        // Bonul are întâietate doar unde se trec numere de bon; altfel un număr
        // vechi ar putea fi confundat cu un telefon.
        if (_receiptNumbers && loyalty.FindPurchaseByReceipt(text) is { } byReceipt)
        {
            ShowPurchase(byReceipt);
            AmountBox.Focus();
            return;
        }

        if (FindCustomer(text) is { } customer)
        {
            ShowPurchasesOf(customer);
            return;
        }

        if (loyalty.FindPurchaseByReceipt(text) is { } purchase)
        {
            ShowPurchase(purchase);
            AmountBox.Focus();
            return;
        }

        ShowError($"Nu am găsit „{text}”. Caută clientul după telefon sau e-mail.");
    }

    /// <summary>Clientul căutat; un nume purtat de mai mulți nu alege pe nimeni.</summary>
    private static Customer? FindCustomer(string text)
    {
        var loyalty = AppServices.Current.Loyalty;

        if (loyalty.FindExact(text) is { } exact)
            return exact;

        var matches = loyalty.SearchCustomers(new CustomerQuery { SearchText = text, Take = 2 });
        return matches.Count == 1 ? matches[0] : null;
    }

    private void ShowPurchasesOf(Customer customer)
    {
        var purchases = AppServices.Current.Loyalty.GetReturnablePurchases(customer.Id);

        if (purchases.Count == 0)
        {
            ShowError($"{customer.FullName} nu are niciun bon din care să se poată face retur.");
            return;
        }

        PurchasesTitle.Text = $"{customer.FullName}: din ce bon returnează?";
        PurchasesList.ItemsSource = purchases;
        PurchasesPanel.Visibility = Visibility.Visible;

        // Cel mai des se returnează din ultima cumpărare.
        PurchasesList.SelectedIndex = 0;
    }

    private void OnPurchaseSelected(object sender, SelectionChangedEventArgs e)
    {
        if (PurchasesList.SelectedItem is not Purchase purchase)
            return;

        HideError();
        ShowPurchase(purchase);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => AmountBox.Focus());
    }

    private void ShowPurchase(Purchase purchase)
    {
        _purchase = purchase;

        var customer = AppServices.Current.Loyalty.GetCustomer(purchase.CustomerId);

        CustomerText.Text = customer is null
            ? "Client necunoscut"
            : customer.FullName;

        PurchaseText.Text =
            (purchase.ReceiptNumber is null ? "Bonul" : $"Bonul {purchase.ReceiptNumber}") +
            $" din {purchase.OccurredAt:dd.MM.yyyy HH:mm}: {purchase.NetAmount:N2} lei încasați, " +
            $"{PointsText.Of(purchase.PointsEarned)}.";

        ReturnedText.Text = purchase.HasReturns
            ? $"Returnat deja: {purchase.ReturnedAmount:N2} lei ({PointsText.Of(purchase.PointsReturned)}). " +
              $"Mai pot fi returnați {purchase.RemainingAmount:N2} lei."
            : string.Empty;

        PurchaseCard.Visibility = Visibility.Visible;

        var blocker = purchase.IsVoided
            ? purchase.HasReturns && purchase.RemainingAmount == 0
                ? "Bonul a fost deja returnat integral."
                : "Vânzarea este anulată, nu se mai poate face retur pe ea."
            : null;

        if (blocker is not null)
        {
            ReturnPanel.Visibility = Visibility.Collapsed;
            ApplyButton.IsEnabled = false;
            ShowError(blocker);
            return;
        }

        ReturnPanel.Visibility = Visibility.Visible;
        ApplyButton.IsEnabled = true;
        UpdatePreview();
    }

    private void ClearPurchase()
    {
        _purchase = null;
        PurchaseCard.Visibility = Visibility.Collapsed;
        ReturnPanel.Visibility = Visibility.Collapsed;
        ApplyButton.IsEnabled = false;
    }

    private void OnReturnAll(object sender, RoutedEventArgs e)
    {
        if (_purchase is null)
            return;

        AmountBox.Text = AmountParser.Format(_purchase.RemainingAmount);
        ReasonBox.Focus();
    }

    private void OnAmountChanged(object sender, RoutedEventArgs e) => UpdatePreview();

    /// <summary>Arată dinainte câte puncte se vor retrage, ca să i se poată explica clientului.</summary>
    private void UpdatePreview()
    {
        if (_purchase is null || PreviewText is null)
            return;

        if (!AmountParser.TryParse(AmountBox.Text, out var amount) || amount <= 0)
        {
            PreviewText.Text = $"Maximum {_purchase.RemainingAmount:N2} lei.";
            return;
        }

        if (amount > _purchase.RemainingAmount)
        {
            PreviewText.Text = $"Suma depășește ce a rămas din bon ({_purchase.RemainingAmount:N2} lei).";
            return;
        }

        var points = PointsCalculator.PointsToReverseForReturn(_purchase, amount);
        PreviewText.Text = points == 0
            ? "Nu se retrage niciun punct."
            : $"Se vor retrage {PointsText.Of(points)}.";
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        HideError();

        if (_purchase is null)
            return;

        if (!AmountParser.TryParse(AmountBox.Text, out var amount) || amount <= 0)
        {
            ShowError("Introdu valoarea produselor returnate.");
            AmountBox.Focus();
            return;
        }

        var services = AppServices.Current;
        var result = services.Loyalty.ReturnPurchase(new ReturnRequest
        {
            PurchaseId = _purchase.Id,
            Amount = amount,
            Reason = ReasonBox.Text,
        }, services.RequireUser);

        if (result.Failed)
        {
            ShowError(result.Error!);
            return;
        }

        var outcome = result.Value!;
        var message =
            $"Returul de {outcome.Return.Amount:N2} lei a fost înregistrat. " +
            $"S-au retras {PointsText.Of(outcome.Return.PointsReversed - outcome.Return.PointsShortfall)}; " +
            $"clientul are acum {PointsText.Of(outcome.Summary.PointsBalance)}.";

        if (outcome.FullyReturned)
            message += "\n\nBonul a fost returnat integral.";

        if (outcome.Return.PointsShortfall > 0)
        {
            Dialogs.Warn(message + $"\n\n{outcome.Return.PointsShortfall} puncte fuseseră deja cheltuite " +
                         "și nu au mai putut fi retrase. Soldul a fost adus la zero.");
        }
        else
        {
            Dialogs.Info(message);
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
    }

    private void HideError() => ErrorBanner.Visibility = Visibility.Collapsed;
}
