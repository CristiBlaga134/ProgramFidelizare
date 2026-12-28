using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Fidelizare.App.Infrastructure;
using Fidelizare.Core.Services;

namespace Fidelizare.App.Views;

/// <summary>Un nivel pregătit pentru afișare în bara de distribuție.</summary>
public sealed class TierShare
{
    public required string TierName { get; init; }
    public required string ColorHex { get; init; }
    public int CustomerCount { get; init; }
    public double SharePercent { get; init; }
    public required string Label { get; init; }
}

/// <summary>O recompensă în lista celor folosite, cu bara față de cea mai cerută.</summary>
public sealed record RewardBar(string Name, double SharePercent, string Label);

/// <summary>Un rând din tabelul de sub grafice.</summary>
public sealed record TrendRow(string Label, TrendPoint Point);

/// <summary>Tabloul de bord: graficele și cifrele perioadei alese, apoi starea programului.</summary>
public partial class ReportsView : UserControl, IRefreshable
{
    private IReadOnlyList<TrendPoint> _trend = [];
    private TrendStep _step;

    public ReportsView()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    public void Refresh()
    {
        try
        {
            LoadOverview();
            LoadAudit();
            LoadPeriod();
        }
        catch (Exception ex)
        {
            Dialogs.Error($"Rapoartele nu au putut fi calculate: {ex.Message}");
        }
    }

    private void LoadOverview()
    {
        var overview = AppServices.Current.Reporting.GetOverview();

        TotalCustomersText.Text = overview.TotalCustomers.ToString();
        ActiveCustomersText.Text = $"{overview.ActiveCustomers} activi";

        RecentActiveText.Text = overview.RecentlyActiveCustomers.ToString();
        RecentShareText.Text = overview.TotalCustomers == 0
            ? "—"
            : $"{overview.RecentlyActiveCustomers * 100 / overview.TotalCustomers}% din total";

        OutstandingText.Text = overview.OutstandingPoints.ToString("N0");
        LiabilityText.Text = $"≈ {overview.OutstandingLiability:N2} lei de acordat în reduceri viitoare";

        ExpiringText.Text = overview.PointsExpiringSoon.ToString("N0");

        var total = Math.Max(1, overview.ByTier.Sum(t => t.CustomerCount));

        TierList.ItemsSource = overview.ByTier.Select(t => new TierShare
        {
            TierName = t.TierName,
            ColorHex = t.ColorHex,
            CustomerCount = t.CustomerCount,
            SharePercent = t.CustomerCount * 100d / total,
            Label = $"{t.CustomerCount} clienți · {t.TotalSpend:N0} lei",
        }).ToList();
    }

    private void LoadPeriod()
    {
        var services = AppServices.Current;
        var today = services.Clock.Today;

        var (from, to, title) = PeriodSelector.SelectedIndex switch
        {
            1 => (today.AddDays(-6), today.AddDays(1), "Ultimele 7 zile"),
            2 => (today.AddDays(-29), today.AddDays(1), "Ultimele 30 de zile"),
            3 => (new DateTime(today.Year, today.Month, 1), today.AddDays(1), "Luna curentă"),
            4 => (new DateTime(today.Year, 1, 1), today.AddDays(1), "Anul curent"),
            _ => (today, today.AddDays(1), "Astăzi"),
        };

        PeriodTitle.Text = from.Date == to.Date.AddDays(-1)
            ? $"{title} — {from:dd.MM.yyyy}"
            : $"{title} — {from:dd.MM.yyyy} … {to.AddDays(-1):dd.MM.yyyy}";

        var report = services.Reporting.GetPeriodReport(from, to);
        LoadCharts(from, to);

        NetSalesText.Text = $"{report.NetSales:N2}";
        GrossSalesText.Text = report.DiscountsGiven > 0
            ? $"din care {report.DiscountsGiven:N2} lei reduceri"
            : "fără reduceri acordate";

        PurchaseCountText.Text = report.PurchaseCount.ToString();
        AverageBasketText.Text = report.PurchaseCount == 0
            ? "—"
            : $"bon mediu {report.AverageBasket:N2} lei · {report.ActiveCustomers} clienți";

        PointsIssuedText.Text = report.PointsIssued.ToString("N0");
        NewCustomersText.Text = report.NewCustomers == 1
            ? "un client nou înscris"
            : $"{report.NewCustomers} clienți noi înscriși";

        PointsRedeemedText.Text = report.PointsRedeemed.ToString("N0");
        RedemptionCountText.Text = report.RedemptionCount == 0
            ? "nicio recompensă acordată"
            : (report.RedemptionCount == 1 ? "o recompensă" : $"{report.RedemptionCount} recompense") +
              $" · {report.RewardDiscountValue:N2} lei";

        PointsExpiredText.Text = report.PointsExpired.ToString("N0");
        VoidedText.Text = report.VoidedPurchases == 0
            ? "nicio vânzare anulată"
            : report.VoidedPurchases == 1 ? "o vânzare anulată" : $"{report.VoidedPurchases} vânzări anulate";

        var top = services.Reporting.GetTopCustomers(from, to, 15);
        TopGrid.ItemsSource = top;
        TopGrid.Visibility = top.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        EmptyTopText.Visibility = top.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------------------------------------------------------------- Grafice

    private void LoadCharts(DateTime from, DateTime to)
    {
        var reporting = AppServices.Current.Reporting;
        var dayCount = (to - from).Days;

        // O zi se vede pe ore, un an pe luni; 365 de coloane nu ar spune nimic.
        _step = dayCount <= 1 ? TrendStep.Hour : dayCount <= 62 ? TrendStep.Day : TrendStep.Month;
        _trend = reporting.GetTrend(from, to, _step);

        if (_step == TrendStep.Hour)
            _trend = TrimHours(_trend, AppServices.Current.Clock.Now.Hour);

        ShowMainChart();

        PointsChart.Data = new ChartData
        {
            Form = ChartForm.Lines,
            Labels = _trend.Select(ShortLabel).ToList(),
            FullLabels = _trend.Select(FullLabel).ToList(),
            Series =
            [
                new ChartSeries("acordate", _trend.Select(t => (double)t.PointsIssued).ToList(), (Brush)FindResource("ChartIssued")),
                new ChartSeries("folosite", _trend.Select(t => (double)t.PointsRedeemed).ToList(), (Brush)FindResource("ChartRedeemed")),
            ],
            Format = v => v.ToString("N0"),
            EmptyText = "Niciun punct în perioada aleasă.",
        };

        LoadWeekdays(from, to, dayCount);
        LoadRewardUsage(from, to);

        TrendTableTitle.Text = _step switch
        {
            TrendStep.Hour => "Pe ore",
            TrendStep.Month => "Pe luni",
            _ => "Pe zile",
        };
        TrendTableCard.Visibility = _trend.Any(Used) ? Visibility.Visible : Visibility.Collapsed;
        TrendGrid.ItemsSource = _trend.Reverse().Select(t => new TrendRow(FullLabel(t), t)).ToList();
    }

    private void ShowMainChart()
    {
        var (name, value, format, empty) =
            ShowReceipts.IsChecked == true
                ? ("Bonuri", (Func<TrendPoint, double>)(t => t.PurchaseCount), (Func<double, string>)Receipts, "Niciun bon în perioada aleasă.")
                : ShowNewCustomers.IsChecked == true
                    ? ("Clienți noi", t => t.NewCustomers, NewCustomers, "Niciun client nou în perioada aleasă.")
                    : ("Încasări", t => (double)t.NetSales, v => $"{v:N2} lei", "Nicio vânzare în perioada aleasă.");

        MainChartTitle.Text = name + _step switch
        {
            TrendStep.Hour => " pe ore",
            TrendStep.Month => " pe luni",
            _ => " pe zile",
        } + (name == "Încasări" ? " (lei)" : string.Empty);

        MainChart.Data = new ChartData
        {
            Form = ChartForm.Columns,
            Labels = _trend.Select(ShortLabel).ToList(),
            FullLabels = _trend.Select(FullLabel).ToList(),
            Series = [new ChartSeries(name, _trend.Select(value).ToList())],
            Format = format,
            EmptyText = empty,
        };

        static string Receipts(double v) => v == 1 ? "un bon" : $"{v:N0} bonuri";
        static string NewCustomers(double v) => v == 1 ? "un client nou" : $"{v:N0} clienți noi";
    }

    private void LoadWeekdays(DateTime from, DateTime to, int dayCount)
    {
        var visible = dayCount >= 14;

        WeekdayCard.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        WeekdayGap.Width = new GridLength(visible ? 12 : 0);
        WeekdayColumn.Width = visible ? new GridLength(1, GridUnitType.Star) : new GridLength(0);

        if (!visible)
            return;

        var days = _step == TrendStep.Day ? _trend : AppServices.Current.Reporting.GetTrend(from, to, TrendStep.Day);
        var averages = ReportingService.GetWeekdayAverages(days);
        var names = CultureInfo.CurrentCulture.DateTimeFormat;

        WeekdayChart.Data = new ChartData
        {
            Form = ChartForm.Columns,
            Labels = averages.Select(a => Capitalize(names.GetDayName(a.Day))[..2]).ToList(),
            FullLabels = averages.Select(a => Capitalize(names.GetDayName(a.Day))).ToList(),
            Series = [new ChartSeries("medie", averages.Select(a => (double)a.Average).ToList())],
            Format = v => $"{v:N2} lei",
            EmptyText = "Nicio vânzare în perioada aleasă.",
        };
    }

    private void LoadRewardUsage(DateTime from, DateTime to)
    {
        var usage = AppServices.Current.Reporting.GetRewardUsage(from, to);
        var most = usage.Count == 0 ? 1 : usage.Max(u => u.Count);

        RewardList.ItemsSource = usage.Select(u => new RewardBar(
            u.Name,
            u.Count * 100d / most,
            (u.Count == 1 ? "o dată" : $"de {u.Count} ori") + $" · {PointsText.Of(u.Points)}")).ToList();

        EmptyRewardsText.Visibility = usage.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static bool Used(TrendPoint t) =>
        t.PurchaseCount > 0 || t.PointsIssued > 0 || t.PointsRedeemed > 0 || t.NewCustomers > 0;

    /// <summary>
    /// De la 8 până la ora de acum, lărgit dacă s-a lucrat și mai devreme. Orele care
    /// nu au venit încă nu se arată: un zero acolo ar însemna „nu s-a vândut nimic”.
    /// </summary>
    private static IReadOnlyList<TrendPoint> TrimHours(IReadOnlyList<TrendPoint> hours, int now)
    {
        var used = hours.Where(Used).Select(t => t.Start.Hour).ToList();
        var first = Math.Min(8, Math.Min(now, used.Count == 0 ? 8 : used.Min()));
        var last = Math.Max(now, used.Count == 0 ? now : used.Max());

        return hours.Where(t => t.Start.Hour >= first && t.Start.Hour <= last).ToList();
    }

    private string ShortLabel(TrendPoint point) => _step switch
    {
        TrendStep.Hour => $"{point.Start.Hour}:00",
        TrendStep.Month => Capitalize(point.Start.ToString("MMM").TrimEnd('.')),
        _ => point.Start.ToString("dd.MM"),
    };

    private string FullLabel(TrendPoint point) => _step switch
    {
        TrendStep.Hour => $"{point.Start.Hour}:00 – {point.Start.Hour + 1}:00",
        TrendStep.Month => Capitalize(point.Start.ToString("MMMM yyyy")),
        _ => Capitalize(point.Start.ToString("dddd, dd.MM.yyyy")),
    };

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];

    private void OnMetricChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
            ShowMainChart();
    }

    private void LoadAudit() =>
        AuditGrid.ItemsSource = AppServices.Current.Reporting.GetAuditTrail(200);

    private void OnPeriodChanged(object sender, SelectionChangedEventArgs e)
    {
        // Evenimentul se declanșează și la construirea ferestrei, înainte ca
        // celelalte elemente să existe.
        if (!IsLoaded)
            return;

        try
        {
            LoadPeriod();
        }
        catch (Exception ex)
        {
            Dialogs.Error($"Raportul nu a putut fi calculat: {ex.Message}");
        }
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => Refresh();

    /// <summary>
    /// Un tabel înghite rotița mouse-ului și când nu mai are ce derula, iar pagina ar
    /// părea blocată. Ajuns la capăt, tabelul lasă pagina să meargă mai departe.
    /// </summary>
    private void OnGridWheel(object sender, MouseWheelEventArgs e)
    {
        var inner = FindScrollViewer((DependencyObject)sender);
        var atEnd = inner is null || (e.Delta > 0
            ? inner.VerticalOffset <= 0
            : inner.VerticalOffset >= inner.ScrollableHeight);

        if (!atEnd)
            return;

        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset - e.Delta);
        e.Handled = true;
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ScrollViewer ?? FindScrollViewer(child)) is { } found)
                return found;
        }

        return null;
    }
}
