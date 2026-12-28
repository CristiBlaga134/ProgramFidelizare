using Fidelizare.Core.Model;
using Fidelizare.Core.Services;

namespace Fidelizare.Tests;

/// <summary>
/// Cine ce are voie. Meniurile ascund ce nu e pentru rolul curent, dar limita adevărată
/// este în servicii: un buton uitat pe ecran nu trebuie să devină un drept.
/// </summary>
public class RoleTests
{
    private static AppUser Manager(TestEnvironment env) =>
        env.CreateUser("responsabil", "Responsabil de test", UserRole.Manager);

    [Fact]
    public void Doar_administratorul_schimba_regulile()
    {
        using var env = new TestEnvironment();
        var rules = env.Loyalty.GetRules();
        rules.LeiPerPoint = 1m;

        foreach (var actor in new[] { env.Cashier, Manager(env) })
        {
            var result = env.Loyalty.SaveRules(rules, actor);
            Assert.False(result.Success);
            Assert.Contains("administratorul", result.Error!);
        }

        Assert.Equal(10m, env.Loyalty.GetRules().LeiPerPoint);
        Assert.True(env.Loyalty.SaveRules(rules, env.Admin).Success);
    }

    [Fact]
    public void Datele_clientului_le_modifica_responsabilul_nu_casierul()
    {
        using var env = new TestEnvironment();
        var customer = env.Loyalty.GetCustomer(env.Enroll().Id)!;

        customer.IsActive = false;
        Assert.False(env.Loyalty.UpdateCustomer(customer, env.Cashier).Success);
        Assert.True(env.Loyalty.GetCustomer(customer.Id)!.IsActive);

        Assert.True(env.Loyalty.UpdateCustomer(customer, Manager(env)).Success);
        Assert.False(env.Loyalty.GetCustomer(customer.Id)!.IsActive);
    }

    [Fact]
    public void Casierul_poate_schimba_telefonul_si_emailul()
    {
        using var env = new TestEnvironment();
        var customer = env.Enroll(birthDate: new DateTime(1990, 5, 1));

        var result = env.Loyalty.UpdateContact(customer.Id, "0733 444 555", " noua@exemplu.ro ", env.Cashier);

        Assert.True(result.Success, result.Error);
        Assert.Equal(customer.Id, env.Loyalty.FindExact("0733444555")!.Id);
        Assert.Equal(customer.Id, env.Loyalty.FindExact("noua@exemplu.ro")!.Id);
        Assert.Null(env.Loyalty.FindExact("0722123456"));

        // Restul datelor rămân neatinse.
        var after = env.Loyalty.GetCustomer(customer.Id)!;
        Assert.Equal(customer.FullName, after.FullName);
        Assert.Equal(customer.CardCode, after.CardCode);
        Assert.Equal(new DateTime(1990, 5, 1), after.BirthDate);

        // Un număr schimbat fără știrea clientului trebuie să se vadă în jurnal.
        using var uow = env.Factory.Create();
        var entry = uow.Audit.GetRecent().First(a => a.Action == "CustomerUpdated");
        Assert.Equal(env.Cashier.Username, entry.UserName);
        Assert.Contains("0722123456 → 0733444555", entry.Details!);
    }

    [Theory]
    [InlineData("", "")]                                     // nu rămâne nimic după care să fie găsit
    [InlineData("nu are", "")]
    [InlineData("123", "")]
    [InlineData("", "fara-arond.ro")]
    [InlineData("0700 000 002", "")]                         // al altui client
    public void Datele_de_contact_gresite_nu_se_salveaza(string phone, string email)
    {
        using var env = new TestEnvironment();
        var customer = env.Enroll();
        env.Enroll("Altul", "Client", "0700000002");

        Assert.False(env.Loyalty.UpdateContact(customer.Id, phone, email, env.Cashier).Success);
        Assert.Equal("0722123456", env.Loyalty.GetCustomer(customer.Id)!.Phone);
    }

    [Fact]
    public void Contul_dezactivat_nu_se_modifica_de_la_casa()
    {
        using var env = new TestEnvironment();
        var customer = env.Loyalty.GetCustomer(env.Enroll().Id)!;
        customer.IsActive = false;
        env.Loyalty.UpdateCustomer(customer, env.Admin);

        Assert.False(env.Loyalty.UpdateContact(customer.Id, "0733444555", null, env.Cashier).Success);
    }
}
