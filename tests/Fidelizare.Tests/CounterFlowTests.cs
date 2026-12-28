using Fidelizare.Core.Model;
using Fidelizare.Core.Services;

namespace Fidelizare.Tests;

/// <summary>
/// Conversația de la casă: „Aveți cont la noi?”, apoi bonul cu sau fără puncte, sau
/// un client nou. Testele urmăresc ce ar costa bani sau clienți: puncte scăzute fără
/// bon, reducere pierdută, aceeași persoană înscrisă de două ori.
/// </summary>
public class CounterFlowTests
{
    private static Reward Add(TestEnvironment env, RewardKind kind, decimal value, int cost = 100, decimal minPurchase = 0m)
    {
        var reward = new Reward
        {
            Name = $"Test {kind} {value:0}",
            Kind = kind,
            Value = value,
            PointsCost = cost,
            MinPurchaseAmount = minPurchase,
            IsActive = true,
        };

        using var uow = env.Factory.Create();
        reward.Id = uow.Rewards.Insert(reward);
        uow.Commit();
        return reward;
    }

    private static OperationResult<PurchaseOutcome> Sell(
        TestEnvironment env, Customer customer, decimal gross, Reward? reward, string? receipt = null) =>
        env.Loyalty.RecordPurchase(new PurchaseRequest
        {
            CustomerId = customer.Id,
            GrossAmount = gross,
            RewardId = reward?.Id,
            ReceiptNumber = receipt,
        }, env.Cashier);

    // ------------------------------------------------------- Vânzare cu puncte

    [Fact]
    public void Reducerea_din_puncte_se_aplica_odata_cu_vanzarea()
    {
        using var env = new TestEnvironment();
        var customer = env.Enroll();                 // 50 de puncte
        env.Buy(customer.Id, 800m);                  // încă 80
        var reward = Add(env, RewardKind.FixedAmountDiscount, 20m);

        var result = Sell(env, customer, 250m, reward);

        Assert.True(result.Success, result.Error);
        var purchase = result.Value!.Purchase;

        Assert.Equal(250m, purchase.GrossAmount);
        Assert.Equal(20m, purchase.DiscountAmount);
        Assert.Equal(230m, purchase.NetAmount);
        Assert.Equal(23, purchase.PointsEarned);     // pe suma încasată, nu pe total

        Assert.Equal(20m, result.Value.Redemption!.DiscountValue);
        Assert.Equal(130 - 100 + 23, env.Balance(customer.Id));
    }

    [Fact]
    public void Reducerea_procentuala_se_calculeaza_din_bonul_curent()
    {
        using var env = new TestEnvironment();
        var customer = env.Enroll();
        env.Buy(customer.Id, 800m);
        var reward = Add(env, RewardKind.PercentageDiscount, 10m);

        var purchase = Sell(env, customer, 300m, reward).Value!.Purchase;

        Assert.Equal(30m, purchase.DiscountAmount);
        Assert.Equal(270m, purchase.NetAmount);
    }

    [Fact]
    public void Produsul_gratuit_nu_scade_bonul()
    {
        using var env = new TestEnvironment();
        var customer = env.Enroll();
        env.Buy(customer.Id, 800m);
        var reward = Add(env, RewardKind.FreeProduct, 40m);

        var result = Sell(env, customer, 250m, reward).Value!;

        Assert.Equal(0m, result.Purchase.DiscountAmount);
        Assert.Equal(250m, result.Purchase.NetAmount);
        Assert.Equal(130 - 100 + 25, env.Balance(customer.Id));
    }

    [Fact]
    public void Vanzarea_respinsa_nu_lasa_puncte_scazute()
    {
        using var env = new TestEnvironment();
        var customer = env.Enroll();
        env.Buy(customer.Id, 800m, receipt: "B1");
        var reward = Add(env, RewardKind.FixedAmountDiscount, 20m, minPurchase: 150m);
        var before = env.Balance(customer.Id);

        // Bon sub minim: nu se scad puncte și nu se înregistrează nici vânzarea fără reducere.
        var sub = Sell(env, customer, 100m, reward);
        Assert.False(sub.Success);
        Assert.Contains("150", sub.Error!);

        // Bon deja înregistrat.
        Assert.False(Sell(env, customer, 300m, reward, "B1").Success);

        Assert.Equal(before, env.Balance(customer.Id));

        using var uow = env.Factory.Create();
        Assert.Single(uow.Purchases.GetForCustomer(customer.Id));
        Assert.Empty(uow.Redemptions.GetForCustomer(customer.Id, 10));
    }

    [Fact]
    public void Punctele_aduse_de_bon_nu_platesc_reducerea_de_pe_acelasi_bon()
    {
        using var env = new TestEnvironment();
        var customer = env.Enroll();                 // doar 50 de puncte
        var reward = Add(env, RewardKind.FixedAmountDiscount, 20m);

        var result = Sell(env, customer, 5000m, reward);

        Assert.False(result.Success);
        Assert.Equal(50, env.Balance(customer.Id));
    }

    // --------------------------------------------------------- Ce se propune

    [Fact]
    public void Oferta_contine_doar_ce_poate_folosi_clientul_si_urmatoarea_recompensa()
    {
        using var env = new TestEnvironment();
        var customer = env.Enroll();
        env.Buy(customer.Id, 800m);                  // 130 de puncte

        // Catalogul implicit: 100 (bon de la 50 de lei), 250, 400, 500, 700 (doar Gold).
        var offer = env.Loyalty.GetRewardOffer(customer.Id);

        Assert.Equal(100, Assert.Single(offer.Available).PointsCost);
        Assert.NotNull(offer.Next);
        Assert.Equal(offer.Next!.PointsCost - 130, offer.PointsToNext);
        Assert.True(offer.PointsToNext > 0);
    }

    [Fact]
    public void Un_client_nou_afla_cat_mai_are_pana_la_prima_recompensa()
    {
        using var env = new TestEnvironment();
        var offer = env.Loyalty.GetRewardOffer(env.Enroll().Id);

        Assert.Empty(offer.Available);
        Assert.Equal(50, offer.PointsToNext);        // are 50, pragul e 100
    }

    // ---------------------------------------------------------- Client nou

    [Fact]
    public void La_casa_telefonul_sau_emailul_este_obligatoriu()
    {
        using var env = new TestEnvironment();

        var fara = env.Loyalty.EnrollAtCounter(new Customer { LastName = "Pop", FirstName = "Ana" }, env.Cashier);
        Assert.False(fara.Success);

        var cuEmail = env.Loyalty.EnrollAtCounter(
            new Customer { LastName = "Pop", FirstName = "Ana", Email = "ana@exemplu.ro" }, env.Cashier);
        Assert.True(cuEmail.Success, cuEmail.Error);
        Assert.Equal(50, env.Balance(cuEmail.Value!.Id));
    }

    [Fact]
    public void Clientul_se_gaseste_dupa_email_complet()
    {
        using var env = new TestEnvironment();
        Customer Enroll(string first, string email) => env.Loyalty.EnrollAtCounter(
            new Customer { LastName = "Pop", FirstName = first, Email = email }, env.Cashier).Value!;

        var ana = Enroll("Ana", "ana@exemplu.ro");
        Enroll("Mariana", "mariana@exemplu.ro");     // conține „ana@exemplu.ro”

        Assert.Equal(ana.Id, env.Loyalty.FindExact(" ANA@exemplu.ro ")!.Id);

        // Doi clienți cu același e-mail: programul nu alege singur.
        Enroll("Dan", "ana@exemplu.ro");
        Assert.Null(env.Loyalty.FindExact("ana@exemplu.ro"));
    }

    [Fact]
    public void Datele_de_contact_deja_folosite_sunt_recunoscute()
    {
        using var env = new TestEnvironment();
        var customer = env.Loyalty.EnrollAtCounter(new Customer
        {
            LastName = "Pop", FirstName = "Ana", Phone = "0722 111 222", Email = "ana@exemplu.ro",
        }, env.Cashier).Value!;

        var samePhone = env.Loyalty.FindExisting("0722111222", null)!;
        Assert.Equal(customer.Id, samePhone.Customer.Id);
        Assert.True(samePhone.SamePhone);

        Assert.False(env.Loyalty.FindExisting(null, "ANA@exemplu.ro")!.SamePhone);
        Assert.Null(env.Loyalty.FindExisting("0733000000", "altul@exemplu.ro"));
        Assert.Null(env.Loyalty.FindExisting(null, null));
    }

    [Theory]
    [InlineData("0722 123 456", "0722 123 456", "", "")]
    [InlineData("+40722123456", "+40722123456", "", "")]
    [InlineData("0722123", "0722123", "", "")]               // telefon scris pe jumătate
    [InlineData("ana@exemplu.ro", "ana@exemplu.ro", "", "")]
    [InlineData("popescu ana maria", "", "Popescu", "Ana Maria")]
    [InlineData("MAG-0001", "", "", "")]
    [InlineData("", "", "", "")]
    public void Clientul_nou_porneste_de_la_ce_s_a_cautat(
        string searched, string contact, string lastName, string firstName)
    {
        var draft = CustomerDraft.FromSearch(searched);

        Assert.Equal(contact, draft.Contact);
        Assert.Equal(lastName, draft.LastName);
        Assert.Equal(firstName, draft.FirstName);
    }

    [Fact]
    public void Campul_unic_se_desparte_in_telefon_sau_email()
    {
        Assert.Null(CustomerDraft.ParseContact("0722 123 456", out var phone, out var email));
        Assert.Equal("0722 123 456", phone);
        Assert.Null(email);

        Assert.Null(CustomerDraft.ParseContact("ana@exemplu.ro", out phone, out email));
        Assert.Null(phone);
        Assert.Equal("ana@exemplu.ro", email);

        // Nu se pierde nimic în tăcere: ce nu e nici telefon, nici e-mail este refuzat.
        Assert.NotNull(CustomerDraft.ParseContact("", out _, out _));
        Assert.NotNull(CustomerDraft.ParseContact("ana.exemplu.ro", out _, out _));
        Assert.NotNull(CustomerDraft.ParseContact("0722", out _, out _));
    }

    // -------------------------------------------------------------- Diverse

    [Fact]
    public void Returul_se_alege_din_bonurile_din_care_a_mai_ramas_ceva()
    {
        using var env = new TestEnvironment();
        var customer = env.Enroll();
        var anulata = env.Buy(customer.Id, 100m);
        var partiala = env.Buy(customer.Id, 200m);
        var intreaga = env.Buy(customer.Id, 300m);

        env.Loyalty.VoidPurchase(anulata.Id, "test", env.Admin);
        env.Loyalty.ReturnPurchase(
            new ReturnRequest { PurchaseId = partiala.Id, Amount = 50m, Reason = "test" }, env.Cashier);

        var list = env.Loyalty.GetReturnablePurchases(customer.Id);

        Assert.Equal([intreaga.Id, partiala.Id], list.Select(p => p.Id).ToArray());
        Assert.Equal(150m, list[1].RemainingAmount);
    }

    [Fact]
    public void Numarul_bonului_nu_se_cere_decat_daca_magazinul_alege()
    {
        using var env = new TestEnvironment();
        Assert.False(env.Loyalty.GetRules().AskReceiptNumber);

        env.SetRules(r => r.AskReceiptNumber = true);
        Assert.True(env.Loyalty.GetRules().AskReceiptNumber);
    }

    [Fact]
    public void Miile_se_despart_la_puncte() => Assert.Equal($"{4400:N0} de puncte", PointsText.Of(4400));

    [Theory]
    [InlineData(0, "0 puncte")]
    [InlineData(1, "1 punct")]
    [InlineData(19, "19 puncte")]
    [InlineData(20, "20 de puncte")]
    [InlineData(100, "100 de puncte")]
    [InlineData(101, "101 puncte")]
    [InlineData(155, "155 de puncte")]
    public void Punctele_se_scriu_cum_se_spun(int points, string expected) =>
        Assert.Equal(expected, PointsText.Of(points));
}
