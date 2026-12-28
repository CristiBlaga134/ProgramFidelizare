using Fidelizare.Core.Abstractions;
using Fidelizare.Core.Model;

namespace Fidelizare.Core.Services;

/// <summary>Cifrele unei perioade, așa cum le-ar cere patronul magazinului.</summary>
public sealed class PeriodReport
{
    public DateTime From { get; init; }
    public DateTime To { get; init; }

    public int PurchaseCount { get; init; }
    public decimal GrossSales { get; init; }
    public decimal NetSales { get; init; }
    public decimal DiscountsGiven { get; init; }

    /// <summary>Valoarea medie a unui bon, pe vânzările neanulate.</summary>
    public decimal AverageBasket => PurchaseCount == 0 ? 0m : Math.Round(NetSales / PurchaseCount, 2);

    public int PointsIssued { get; init; }
    public int PointsRedeemed { get; init; }
    public int PointsExpired { get; init; }

    public int RedemptionCount { get; init; }

    /// <summary>Reducerile acordate prin recompense, incluse deja în DiscountsGiven.</summary>
    public decimal RewardDiscountValue { get; init; }

    public int NewCustomers { get; init; }

    /// <summary>Câți clienți distincți au cumpărat în perioadă.</summary>
    public int ActiveCustomers { get; init; }

    public int VoidedPurchases { get; init; }
}

/// <summary>Starea programului la un moment dat.</summary>
public sealed class ProgramOverview
{
    public int TotalCustomers { get; init; }
    public int ActiveCustomers { get; init; }

    /// <summary>Câți clienți au cumpărat în ultimele 90 de zile.</summary>
    public int RecentlyActiveCustomers { get; init; }

    /// <summary>Punctele nefolosite din tot programul.</summary>
    public int OutstandingPoints { get; init; }

    /// <summary>
    /// Valoarea în lei a punctelor nefolosite. Este suma pe care magazinul o
    /// datorează clienților sub formă de reduceri viitoare, deci merită urmărită
    /// la fel ca stocul: dacă crește necontrolat, regulile sunt prea generoase.
    /// </summary>
    public decimal OutstandingLiability { get; init; }

    /// <summary>Puncte care expiră în următoarele 30 de zile, pe tot programul.</summary>
    public int PointsExpiringSoon { get; init; }

    public IReadOnlyList<TierBreakdown> ByTier { get; init; } = [];
}

/// <summary>Din cât în cât se împarte perioada pe grafic și în tabel.</summary>
public enum TrendStep
{
    Hour,
    Day,
    Month,
}

/// <summary>Cifrele unei ore, zile sau luni, pentru grafice și pentru tabelul de sub ele.</summary>
public sealed class TrendPoint
{
    public DateTime Start { get; init; }

    public int PurchaseCount { get; set; }
    public decimal NetSales { get; set; }
    public decimal DiscountsGiven { get; set; }
    public int PointsIssued { get; set; }
    public int PointsRedeemed { get; set; }
    public int NewCustomers { get; set; }

    public decimal AverageBasket => PurchaseCount == 0 ? 0m : Math.Round(NetSales / PurchaseCount, 2);
}

/// <summary>De câte ori s-a folosit o recompensă într-o perioadă.</summary>
public sealed record RewardUsage(string Name, int Count, int Points, decimal DiscountValue);

public sealed class TierBreakdown
{
    public required string TierName { get; init; }
    public required string ColorHex { get; init; }
    public int CustomerCount { get; init; }
    public decimal TotalSpend { get; init; }
}

public sealed class TopCustomerRow
{
    public required Customer Customer { get; init; }
    public decimal Spend { get; init; }
    public int PurchaseCount { get; init; }
    public required string TierName { get; init; }
}

/// <summary>
/// Citește cifrele programului. Nu modifică nimic, deci toate metodele deschid o
/// unitate de lucru pe care nu o confirmă.
/// </summary>
public sealed class ReportingService
{
    private readonly IUnitOfWorkFactory _factory;
    private readonly IClock _clock;

    public ReportingService(IUnitOfWorkFactory factory, IClock clock)
    {
        _factory = factory;
        _clock = clock;
    }

    /// <summary>
    /// Raport pe un interval. Capătul „până la” este exclusiv, deci o zi se cere ca [zi, zi+1).
    /// </summary>
    /// <param name="userId">
    /// Dacă e dat, doar operațiunile făcute de acel utilizator: casierul își vede
    /// propriile vânzări, nu încasările magazinului. Expirările nu au autor, deci
    /// în acest caz rămân zero.
    /// </param>
    public PeriodReport GetPeriodReport(DateTime fromInclusive, DateTime toExclusive, int? userId = null)
    {
        using var uow = _factory.Create();

        var purchases = uow.Purchases.GetBetween(fromInclusive, toExclusive)
            .Where(p => userId is null || p.RecordedByUserId == userId)
            .ToList();
        var valid = purchases.Where(p => !p.IsVoided).ToList();

        var transactions = uow.Points.GetTransactionsBetween(fromInclusive, toExclusive)
            .Where(t => userId is null || (t.UserId == userId && t.Type != PointTransactionType.Expired))
            .ToList();
        var redemptions = uow.Redemptions.GetBetween(fromInclusive, toExclusive)
            .Where(r => !r.IsVoided && (userId is null || r.UserId == userId))
            .ToList();

        // Înscrierea nu are autor pe client, ci doar în jurnal.
        var newCustomers = userId is null
            ? uow.Customers
                .Search(new CustomerQuery { IncludeInactive = true, Take = int.MaxValue })
                .Count(c => c.EnrolledAt >= fromInclusive && c.EnrolledAt < toExclusive)
            : uow.Audit.GetBetween(fromInclusive, toExclusive)
                .Count(a => a.Action == "CustomerEnrolled" && a.UserId == userId);

        return new PeriodReport
        {
            From = fromInclusive,
            To = toExclusive,
            PurchaseCount = valid.Count,
            GrossSales = valid.Sum(p => p.GrossAmount),
            NetSales = valid.Sum(p => p.RemainingAmount),
            DiscountsGiven = valid.Sum(p => p.DiscountAmount),
            VoidedPurchases = purchases.Count - valid.Count,
            ActiveCustomers = valid.Select(p => p.CustomerId).Distinct().Count(),

            // Punctele se socotesc ca vânzările: bonurile anulate nu contează, iar
            // returul scade din ziua vânzării. La ele se adaugă bonusurile și corecțiile
            // în plus. Punctele întoarse la anularea unei recompense nu sunt acordate a
            // doua oară, deci rămân în afară.
            PointsIssued = valid.Sum(KeptPoints) + transactions.Where(IsBonus).Sum(t => t.Points),
            PointsRedeemed = redemptions.Sum(r => r.PointsSpent),
            PointsExpired = transactions
                .Where(t => t.Type == PointTransactionType.Expired)
                .Sum(t => -t.Points),

            RedemptionCount = redemptions.Count,
            RewardDiscountValue = redemptions.Sum(r => r.DiscountValue),
            NewCustomers = newCustomers,
        };
    }

    public PeriodReport GetToday() => GetPeriodReport(_clock.Today, _clock.Today.AddDays(1));

    public PeriodReport GetCurrentMonth()
    {
        var start = new DateTime(_clock.Today.Year, _clock.Today.Month, 1);
        return GetPeriodReport(start, start.AddMonths(1));
    }

    /// <summary>
    /// Starea generală a programului. Parcurge toți clienții, deci este gândită
    /// pentru un magazin, nu pentru un lanț cu sute de mii de clienți.
    /// </summary>
    public ProgramOverview GetOverview()
    {
        using var uow = _factory.Create();

        var rules = LoyaltyRules.Load(uow.Settings);
        var tiers = uow.Tiers.GetAll();
        var now = _clock.Now;
        var qualifyingStart = rules.GetQualifyingPeriodStart(now);
        var recentThreshold = now.AddDays(-90);

        var customers = uow.Customers.Search(new CustomerQuery { IncludeInactive = true, Take = int.MaxValue });

        var outstanding = 0;
        var expiringSoon = 0;
        var recentlyActive = 0;
        var active = 0;

        var counts = new Dictionary<string, (int Count, decimal Spend)>(StringComparer.Ordinal);
        foreach (var tier in tiers)
            counts[tier.Name] = (0, 0m);

        foreach (var customer in customers)
        {
            if (customer.IsActive)
                active++;

            outstanding += uow.Points.GetBalance(customer.Id);
            expiringSoon += uow.Points.GetPointsExpiringBefore(customer.Id, now.Date.AddDays(31));

            var spend = uow.Purchases.GetNetSpendSince(customer.Id, qualifyingStart);
            var tier = PointsCalculator.DetermineTier(spend, tiers);

            var current = counts[tier.Name];
            counts[tier.Name] = (current.Count + 1, current.Spend + spend);

            var last = uow.Purchases.GetLastPurchaseDate(customer.Id);
            if (last is not null && last >= recentThreshold)
                recentlyActive++;
        }

        return new ProgramOverview
        {
            TotalCustomers = customers.Count,
            ActiveCustomers = active,
            RecentlyActiveCustomers = recentlyActive,
            OutstandingPoints = outstanding,
            OutstandingLiability = PointsCalculator.EstimateValue(outstanding, rules),
            PointsExpiringSoon = expiringSoon,
            ByTier = tiers.Select(t => new TierBreakdown
            {
                TierName = t.Name,
                ColorHex = t.ColorHex,
                CustomerCount = counts[t.Name].Count,
                TotalSpend = counts[t.Name].Spend,
            }).ToList(),
        };
    }

    /// <summary>Clienții cu cel mai mare rulaj din perioada dată.</summary>
    public IReadOnlyList<TopCustomerRow> GetTopCustomers(DateTime fromInclusive, DateTime toExclusive, int take = 20)
    {
        using var uow = _factory.Create();

        var rules = LoyaltyRules.Load(uow.Settings);
        var tiers = uow.Tiers.GetAll();
        var qualifyingStart = rules.GetQualifyingPeriodStart(_clock.Now);

        var purchases = uow.Purchases.GetBetween(fromInclusive, toExclusive)
            .Where(p => !p.IsVoided)
            .GroupBy(p => p.CustomerId)
            .Select(g => new { CustomerId = g.Key, Spend = g.Sum(p => p.RemainingAmount), Count = g.Count() })
            .OrderByDescending(x => x.Spend)
            .Take(take)
            .ToList();

        var rows = new List<TopCustomerRow>(purchases.Count);

        foreach (var entry in purchases)
        {
            var customer = uow.Customers.GetById(entry.CustomerId);
            if (customer is null)
                continue;

            var qualifying = uow.Purchases.GetNetSpendSince(customer.Id, qualifyingStart);

            rows.Add(new TopCustomerRow
            {
                Customer = customer,
                Spend = entry.Spend,
                PurchaseCount = entry.Count,
                TierName = PointsCalculator.DetermineTier(qualifying, tiers).Name,
            });
        }

        return rows;
    }

    /// <summary>
    /// Perioada împărțită pe ore, zile sau luni. Se numără exact ca în
    /// <see cref="GetPeriodReport"/>, deci suma bucăților dă cifrele perioadei: un
    /// grafic care nu se potrivește cu totalul de deasupra lui nu ar fi crezut.
    ///
    /// Bucățile fără vânzări apar cu zero, altfel graficul ar lipi între ele zilele
    /// bune și ar ascunde perioadele slabe.
    /// </summary>
    public IReadOnlyList<TrendPoint> GetTrend(DateTime fromInclusive, DateTime toExclusive, TrendStep step)
    {
        using var uow = _factory.Create();

        var points = new SortedDictionary<DateTime, TrendPoint>();
        for (var start = Truncate(fromInclusive, step); start < toExclusive; start = Next(start, step))
            points[start] = new TrendPoint { Start = start };

        TrendPoint At(DateTime moment) => points[Truncate(moment, step)];

        foreach (var purchase in uow.Purchases.GetBetween(fromInclusive, toExclusive).Where(p => !p.IsVoided))
        {
            var point = At(purchase.OccurredAt);
            point.PurchaseCount++;
            point.NetSales += purchase.RemainingAmount;
            point.DiscountsGiven += purchase.DiscountAmount;
            point.PointsIssued += KeptPoints(purchase);
        }

        foreach (var bonus in uow.Points.GetTransactionsBetween(fromInclusive, toExclusive).Where(IsBonus))
            At(bonus.OccurredAt).PointsIssued += bonus.Points;

        foreach (var redemption in uow.Redemptions.GetBetween(fromInclusive, toExclusive).Where(r => !r.IsVoided))
            At(redemption.OccurredAt).PointsRedeemed += redemption.PointsSpent;

        foreach (var customer in uow.Customers.Search(new CustomerQuery { IncludeInactive = true, Take = int.MaxValue }))
        {
            if (customer.EnrolledAt >= fromInclusive && customer.EnrolledAt < toExclusive)
                At(customer.EnrolledAt).NewCustomers++;
        }

        return points.Values.ToList();
    }

    /// <summary>
    /// Media încasărilor pe fiecare zi a săptămânii, de luni până duminică. Zilele de
    /// dinaintea primei vânzări nu se pun la socoteală: programul nu era încă folosit,
    /// iar ele ar trage media în jos.
    /// </summary>
    public static IReadOnlyList<(DayOfWeek Day, decimal Average)> GetWeekdayAverages(IReadOnlyList<TrendPoint> days)
    {
        var used = days.SkipWhile(d => d.PurchaseCount == 0).ToList();

        return Enumerable.Range(1, 7)
            .Select(i => (DayOfWeek)(i % 7))
            .Select(day =>
            {
                var matching = used.Where(d => d.Start.DayOfWeek == day).ToList();
                return (day, matching.Count == 0 ? 0m : Math.Round(matching.Average(d => d.NetSales), 2));
            })
            .ToList();
    }

    /// <summary>Recompensele folosite în perioadă, cele mai cerute întâi.</summary>
    public IReadOnlyList<RewardUsage> GetRewardUsage(DateTime fromInclusive, DateTime toExclusive)
    {
        using var uow = _factory.Create();

        return uow.Redemptions.GetBetween(fromInclusive, toExclusive)
            .Where(r => !r.IsVoided)
            .GroupBy(r => r.RewardName)
            .Select(g => new RewardUsage(g.Key, g.Count(), g.Sum(r => r.PointsSpent), g.Sum(r => r.DiscountValue)))
            .OrderByDescending(u => u.Count).ThenByDescending(u => u.Points)
            .ToList();
    }

    /// <summary>Punctele rămase la client dintr-un bon, după retururi.</summary>
    private static int KeptPoints(Purchase purchase) => Math.Max(0, purchase.PointsEarned - purchase.PointsReturned);

    /// <summary>Punctele date fără bon: înscriere, zi de naștere, corecții în plus.</summary>
    private static bool IsBonus(PointTransaction transaction) =>
        transaction.Type is PointTransactionType.Welcome or PointTransactionType.Birthday
            or PointTransactionType.AdjustmentPlus;

    private static DateTime Truncate(DateTime moment, TrendStep step) => step switch
    {
        TrendStep.Hour => moment.Date.AddHours(moment.Hour),
        TrendStep.Month => new DateTime(moment.Year, moment.Month, 1),
        _ => moment.Date,
    };

    private static DateTime Next(DateTime start, TrendStep step) => step switch
    {
        TrendStep.Hour => start.AddHours(1),
        TrendStep.Month => start.AddMonths(1),
        _ => start.AddDays(1),
    };

    public IReadOnlyList<AuditEntry> GetAuditTrail(int take = 500)
    {
        using var uow = _factory.Create();
        return uow.Audit.GetRecent(take);
    }
}
