using Fidelizare.Core.Model;
using Fidelizare.Core.Services;

namespace Fidelizare.Tests;

/// <summary>
/// „Am greșit”: casierul își desface singur ultimul bon, câteva minute. Două lucruri
/// contează: soldul clientului revine exact la ce era, iar butonul nu devine o cale
/// de a umbla la bonurile altora sau la cele vechi.
/// </summary>
public class UndoSaleTests
{
    private static Customer CustomerWithPoints(TestEnvironment env, string phone = "0722123456")
    {
        var customer = env.Enroll(phone: phone);               // 50 de puncte

        // Punctele vin dintr-un bon mai vechi, făcut de altcineva.
        var result = env.Loyalty.RecordPurchase(
            new PurchaseRequest { CustomerId = customer.Id, GrossAmount = 800m }, env.Admin);
        Assert.True(result.Success, result.Error);
        env.Clock.Advance(TimeSpan.FromHours(1));

        return customer;                                       // 130 de puncte
    }

    private static Reward AddReward(TestEnvironment env, RewardKind kind = RewardKind.FixedAmountDiscount)
    {
        var reward = new Reward { Name = "Test", Kind = kind, Value = 20m, PointsCost = 100, IsActive = true };

        using var uow = env.Factory.Create();
        reward.Id = uow.Rewards.Insert(reward);
        uow.Commit();
        return reward;
    }

    private static Purchase Sell(TestEnvironment env, Customer customer, decimal gross, Reward? reward = null)
    {
        var result = env.Loyalty.RecordPurchase(new PurchaseRequest
        {
            CustomerId = customer.Id,
            GrossAmount = gross,
            RewardId = reward?.Id,
        }, env.Cashier);

        Assert.True(result.Success, result.Error);
        return result.Value!.Purchase;
    }

    private static OperationResult<CustomerSummary> Undo(TestEnvironment env, AppUser? actor = null)
    {
        var shown = env.Loyalty.GetUndoableSale(actor ?? env.Cashier);
        Assert.NotNull(shown);
        return env.Loyalty.UndoSale(shown!, actor ?? env.Cashier);
    }

    [Fact]
    public void Bonul_gresit_se_desface_cu_tot_cu_reducere()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        var purchase = Sell(env, customer, 250m, AddReward(env));
        Assert.Equal(130 - 100 + 23, env.Balance(customer.Id));

        env.Clock.Advance(TimeSpan.FromMinutes(3));
        var result = Undo(env);

        Assert.True(result.Success, result.Error);
        Assert.Equal(130, result.Value!.PointsBalance);
        Assert.Equal(130, env.Balance(customer.Id));

        using var uow = env.Factory.Create();
        Assert.True(uow.Purchases.GetById(purchase.Id)!.IsVoided);
        Assert.True(Assert.Single(uow.Redemptions.GetForCustomer(customer.Id)).IsVoided);
        Assert.Equal(800m, uow.Purchases.GetLifetimeSpend(customer.Id));

        // Autorul și motivul rămân în jurnal.
        var entry = uow.Audit.GetRecent().First(a => a.Action == "PurchaseVoided");
        Assert.Equal(env.Cashier.Username, entry.UserName);
    }

    [Fact]
    public void Dupa_corectura_bonul_se_poate_inregistra_din_nou()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        var reward = AddReward(env);

        Sell(env, customer, 2500m, reward);                    // un zero în plus
        Assert.True(Undo(env).Success);
        Sell(env, customer, 250m, reward);

        Assert.Equal(130 - 100 + 23, env.Balance(customer.Id));
    }

    [Fact]
    public void Se_desface_un_singur_pas()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);

        Sell(env, customer, 100m);
        env.Clock.Advance(TimeSpan.FromMinutes(1));
        Sell(env, customer, 200m);

        Assert.Equal(200m, env.Loyalty.GetUndoableSale(env.Cashier)!.Purchase!.GrossAmount);
        Assert.True(Undo(env).Success);

        // Bonul de dinainte nu devine și el anulabil.
        Assert.Null(env.Loyalty.GetUndoableSale(env.Cashier));
    }

    [Fact]
    public void Dupa_interval_este_nevoie_de_responsabil()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        Sell(env, customer, 100m);

        // Butonul era pe ecran, dar a fost apăsat prea târziu.
        var shown = env.Loyalty.GetUndoableSale(env.Cashier)!;
        env.Clock.Advance(TimeSpan.FromMinutes(11));

        Assert.Null(env.Loyalty.GetUndoableSale(env.Cashier));
        var result = env.Loyalty.UndoSale(shown, env.Cashier);
        Assert.False(result.Success);
        Assert.Contains("responsabil", result.Error!);
        Assert.Equal(140, env.Balance(customer.Id));
    }

    [Fact]
    public void Nu_se_poate_anula_bonul_altui_casier()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        Sell(env, customer, 100m);

        var other = env.CreateUser("casier2", "Al doilea casier", UserRole.Cashier);

        Assert.Null(env.Loyalty.GetUndoableSale(other));
        Assert.False(env.Loyalty.UndoSale(env.Loyalty.GetUndoableSale(env.Cashier)!, other).Success);
        Assert.Equal(140, env.Balance(customer.Id));
    }

    [Fact]
    public void Se_anuleaza_doar_ce_s_a_vazut_pe_ecran()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        Sell(env, customer, 100m);
        var shown = env.Loyalty.GetUndoableSale(env.Cashier)!;

        // Același cont, pe altă casă, mai înregistrează un bon.
        env.Clock.Advance(TimeSpan.FromMinutes(1));
        Sell(env, customer, 300m);

        Assert.False(env.Loyalty.UndoSale(shown, env.Cashier).Success);
        Assert.Equal(130 + 10 + 30, env.Balance(customer.Id));
    }

    [Fact]
    public void Zero_minute_opreste_butonul_iar_un_retur_il_ascunde()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        var purchase = Sell(env, customer, 100m);

        env.SetRules(r => r.SelfVoidMinutes = 0);
        Assert.Null(env.Loyalty.GetUndoableSale(env.Cashier));

        env.SetRules(r => r.SelfVoidMinutes = 10);
        Assert.NotNull(env.Loyalty.GetUndoableSale(env.Cashier));

        env.Loyalty.ReturnPurchase(
            new ReturnRequest { PurchaseId = purchase.Id, Amount = 40m, Reason = "test" }, env.Cashier);
        Assert.Null(env.Loyalty.GetUndoableSale(env.Cashier));
    }

    [Fact]
    public void Produsul_dat_fara_bon_se_poate_desface()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        var gift = AddReward(env, RewardKind.FreeProduct);

        env.Loyalty.RedeemReward(new RedeemRequest { CustomerId = customer.Id, RewardId = gift.Id }, env.Cashier);
        Assert.Equal(30, env.Balance(customer.Id));

        var shown = env.Loyalty.GetUndoableSale(env.Cashier)!;
        Assert.Null(shown.Purchase);
        Assert.NotNull(shown.Redemption);

        Assert.True(Undo(env).Success);
        Assert.Equal(130, env.Balance(customer.Id));
        Assert.Null(env.Loyalty.GetUndoableSale(env.Cashier));
    }

    [Fact]
    public void Anularea_facuta_de_responsabil_intoarce_si_punctele_folosite()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        var purchase = Sell(env, customer, 250m, AddReward(env));

        // Mult după interval, din fișa clientului.
        env.Clock.Advance(TimeSpan.FromDays(3));
        var result = env.Loyalty.VoidPurchase(purchase.Id, "Bon greșit", env.Admin);

        Assert.True(result.Success, result.Error);
        Assert.Equal(130, env.Balance(customer.Id));
    }

    [Fact]
    public void Casierul_nu_poate_lua_punctele_inapoi_pastrand_reducerea()
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        Sell(env, customer, 250m, AddReward(env));

        int redemptionId;
        using (var uow = env.Factory.Create())
            redemptionId = uow.Redemptions.GetForCustomer(customer.Id).Single().Id;

        var result = env.Loyalty.VoidRedemption(redemptionId, "test", env.Cashier);

        Assert.False(result.Success);
        Assert.Contains("bon", result.Error!);
        Assert.Equal(53, env.Balance(customer.Id));
    }

    [Fact]
    public void Raportul_nu_numara_ce_s_a_anulat()
    {
        using var env = new TestEnvironment();
        var reporting = new ReportingService(env.Factory, env.Clock);
        var customer = CustomerWithPoints(env);                // 50 bonus + 80 din bon
        var reward = AddReward(env);

        Sell(env, customer, 2500m, reward);
        Assert.True(Undo(env).Success);

        // Ca și cum bonul greșit nu ar fi existat.
        var afterUndo = reporting.GetToday();
        Assert.Equal(130, afterUndo.PointsIssued);
        Assert.Equal(0, afterUndo.PointsRedeemed);
        Assert.Equal(1, afterUndo.VoidedPurchases);

        var purchase = Sell(env, customer, 250m, reward);      // 230 de lei încasați, 23 de puncte
        env.Loyalty.ReturnPurchase(
            new ReturnRequest { PurchaseId = purchase.Id, Amount = 115m, Reason = "test" }, env.Cashier);

        var final = reporting.GetToday();
        Assert.Equal(130 + 11, final.PointsIssued);            // jumătate din 23, în jos
        Assert.Equal(100, final.PointsRedeemed);
        Assert.Equal(1, final.RedemptionCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void In_aceeasi_secunda_conteaza_ordinea_nu_ora(bool giftLast)
    {
        using var env = new TestEnvironment();
        var customer = CustomerWithPoints(env);
        var gift = AddReward(env, RewardKind.FreeProduct);

        void Give() => Assert.True(env.Loyalty.RedeemReward(
            new RedeemRequest { CustomerId = customer.Id, RewardId = gift.Id }, env.Cashier).Success);

        // Ceasul de test stă pe loc, deci ambele au exact aceeași oră.
        if (giftLast)
        {
            Sell(env, customer, 100m);
            Give();
        }
        else
        {
            Give();
            Sell(env, customer, 100m);
        }

        Assert.Equal(giftLast, env.Loyalty.GetUndoableSale(env.Cashier)!.Purchase is null);
    }
}
