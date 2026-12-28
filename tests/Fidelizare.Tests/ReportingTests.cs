using Fidelizare.Core.Model;
using Fidelizare.Core.Services;

namespace Fidelizare.Tests;

/// <summary>Raportul de perioadă, pentru tot magazinul și pentru un singur casier.</summary>
public class ReportingTests
{
    [Fact]
    public void Raportul_unui_casier_cuprinde_doar_vanzarile_lui()
    {
        using var env = new TestEnvironment();
        var reporting = new ReportingService(env.Factory, env.Clock);
        var other = env.CreateUser("ana", "Ana Popescu", UserRole.Cashier);

        var customer = env.Enroll();
        env.Buy(customer.Id, 300m); // casierul de test

        var sale = env.Loyalty.RecordPurchase(new PurchaseRequest
        {
            CustomerId = customer.Id,
            GrossAmount = 200m,
        }, other);
        Assert.True(sale.Success, sale.Error);

        var today = env.Clock.Today;
        var store = reporting.GetPeriodReport(today, today.AddDays(1));
        var mine = reporting.GetPeriodReport(today, today.AddDays(1), env.Cashier.Id);
        var hers = reporting.GetPeriodReport(today, today.AddDays(1), other.Id);

        Assert.Equal(2, store.PurchaseCount);
        Assert.Equal(500m, store.NetSales);

        Assert.Equal(1, mine.PurchaseCount);
        Assert.Equal(300m, mine.NetSales);
        Assert.Equal(30, mine.PointsIssued);

        Assert.Equal(1, hers.PurchaseCount);
        Assert.Equal(200m, hers.NetSales);
    }

    [Fact]
    public void Clientii_noi_ai_unui_utilizator_se_numara_din_jurnal()
    {
        using var env = new TestEnvironment();
        var reporting = new ReportingService(env.Factory, env.Clock);

        env.Enroll("Popescu", "Ioana", "0722000001");
        env.Enroll("Ionescu", "Maria", "0722000002");

        var today = env.Clock.Today;

        // TestEnvironment înscrie clienții cu contul de administrator.
        Assert.Equal(2, reporting.GetPeriodReport(today, today.AddDays(1), env.Admin.Id).NewCustomers);
        Assert.Equal(0, reporting.GetPeriodReport(today, today.AddDays(1), env.Cashier.Id).NewCustomers);
    }

    /// <summary>Trei zile de activitate, cu tot ce poate strica o sumă: retur, anulare, recompensă, bonus.</summary>
    private static (TestEnvironment Env, ReportingService Reporting, DateTime Start) BusyDays()
    {
        var env = new TestEnvironment();                       // marți, 10.03.2026, ora 11
        var start = env.Clock.Today;

        var reward = new Reward
        {
            Name = "Reducere 20", Kind = RewardKind.FixedAmountDiscount, Value = 20m, PointsCost = 100, IsActive = true,
        };
        using (var uow = env.Factory.Create())
        {
            reward.Id = uow.Rewards.Insert(reward);
            uow.Commit();
        }

        var ana = env.Enroll("Pop", "Ana", "0722000001");
        env.Buy(ana.Id, 800m);

        env.Clock.Advance(TimeSpan.FromDays(1));               // miercuri: nimic valabil
        var wrong = env.Buy(ana.Id, 5000m);
        env.Loyalty.VoidPurchase(wrong.Id, "test", env.Admin);

        env.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromHours(3));   // joi, ora 14
        env.Enroll("Stan", "Dan", "0722000002");
        var sale = env.Loyalty.RecordPurchase(new PurchaseRequest
        {
            CustomerId = ana.Id, GrossAmount = 320m, RewardId = reward.Id,
        }, env.Cashier);
        Assert.True(sale.Success, sale.Error);
        env.Loyalty.ReturnPurchase(
            new ReturnRequest { PurchaseId = sale.Value!.Purchase.Id, Amount = 100m, Reason = "test" }, env.Cashier);
        env.Loyalty.AdjustPoints(ana.Id, 7, "test", env.Admin);
        env.Loyalty.AdjustPoints(ana.Id, -3, "test", env.Admin);

        return (env, new ReportingService(env.Factory, env.Clock), start);
    }

    [Theory]
    [InlineData(TrendStep.Hour, 72)]
    [InlineData(TrendStep.Day, 3)]
    [InlineData(TrendStep.Month, 1)]
    public void Suma_graficului_da_cifrele_perioadei(TrendStep step, int buckets)
    {
        var (env, reporting, start) = BusyDays();
        using var _ = env;

        var report = reporting.GetPeriodReport(start, start.AddDays(3));
        var trend = reporting.GetTrend(start, start.AddDays(3), step);

        Assert.Equal(buckets, trend.Count);
        Assert.Equal(1000m, report.NetSales);                  // 800 + (320 - 20 - 100)

        Assert.Equal(report.NetSales, trend.Sum(t => t.NetSales));
        Assert.Equal(report.PurchaseCount, trend.Sum(t => t.PurchaseCount));
        Assert.Equal(report.DiscountsGiven, trend.Sum(t => t.DiscountsGiven));
        Assert.Equal(report.PointsIssued, trend.Sum(t => t.PointsIssued));
        Assert.Equal(report.PointsRedeemed, trend.Sum(t => t.PointsRedeemed));
        Assert.Equal(report.NewCustomers, trend.Sum(t => t.NewCustomers));
    }

    [Fact]
    public void Zilele_fara_vanzari_apar_cu_zero()
    {
        var (env, reporting, start) = BusyDays();
        using var _ = env;

        var days = reporting.GetTrend(start, start.AddDays(3), TrendStep.Day);

        Assert.Equal([800m, 0m, 200m], days.Select(d => d.NetSales).ToArray());
        Assert.Equal([1, 0, 1], days.Select(d => d.NewCustomers).ToArray());
        Assert.Equal(14, reporting.GetTrend(start, start.AddDays(3), TrendStep.Hour)
            .Last(h => h.PurchaseCount > 0).Start.Hour);
    }

    [Fact]
    public void Media_pe_zile_nu_numara_zilele_dinaintea_primei_vanzari()
    {
        // Luni, 02.03.2026. Magazinul începe să folosească programul miercuri.
        var monday = new DateTime(2026, 3, 2);
        var sales = new decimal[] { 0, 0, 100, 0, 0, 0, 0, 0, 0, 300, 0, 0, 0, 0 };
        var days = sales.Select((s, i) => new TrendPoint
        {
            Start = monday.AddDays(i), NetSales = s, PurchaseCount = s > 0 ? 1 : 0,
        }).ToList();

        var averages = ReportingService.GetWeekdayAverages(days);

        Assert.Equal(DayOfWeek.Monday, averages[0].Day);
        Assert.Equal(DayOfWeek.Sunday, averages[6].Day);
        Assert.Equal(200m, averages[2].Average);               // două miercuri: 100 și 300
        Assert.Equal(0m, averages[0].Average);
    }

    [Fact]
    public void Recompensele_se_numara_fara_cele_anulate()
    {
        var (env, reporting, start) = BusyDays();
        using var _ = env;

        var usage = Assert.Single(reporting.GetRewardUsage(start, start.AddDays(3)));
        Assert.Equal(new RewardUsage("Reducere 20", 1, 100, 20m), usage);

        int id;
        using (var uow = env.Factory.Create())
            id = uow.Redemptions.GetBetween(start, start.AddDays(3)).Single().Id;

        env.Loyalty.VoidRedemption(id, "test", env.Admin);
        Assert.Empty(reporting.GetRewardUsage(start, start.AddDays(3)));
    }
}
