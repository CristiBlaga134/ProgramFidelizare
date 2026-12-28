using Fidelizare.Core.Model;
using Fidelizare.Core.Services;

namespace Fidelizare.Tests;

/// <summary>Recuperarea parolei de administrator cu codul scris pe hârtie.</summary>
public class PasswordRecoveryTests
{
    private const string OldPassword = "parola123";
    private const string NewPassword = "altaparola9";

    /// <summary>Un cod bine format, dar care nu aparține nimănui.</summary>
    private const string WrongCode = "2222-3333-4444-5555";

    [Fact]
    public void Codul_pune_o_parola_noua_iar_cea_veche_nu_mai_merge()
    {
        using var env = new TestEnvironment();
        var code = GiveCode(env, env.Admin);

        var result = env.Auth.RecoverPassword(code, NewPassword);

        Assert.True(result.Success, result.Error);
        Assert.Equal(env.Admin.Username, result.Value!.Username);
        Assert.True(env.Auth.Login(env.Admin.Username, NewPassword).Success);
        Assert.False(env.Auth.Login(env.Admin.Username, OldPassword).Success);
    }

    [Fact]
    public void Codul_se_poate_folosi_o_singura_data_si_apoi_se_cere_altul()
    {
        using var env = new TestEnvironment();
        Assert.True(env.Auth.NeedsRecoveryCode(env.Admin));

        var code = GiveCode(env, env.Admin);
        Assert.False(env.Auth.NeedsRecoveryCode(env.Admin));

        Assert.True(env.Auth.RecoverPassword(code, NewPassword).Success);

        Assert.False(env.Auth.RecoverPassword(code, "atreiaparola7").Success);
        Assert.True(env.Auth.Login(env.Admin.Username, NewPassword).Success);
        Assert.True(env.Auth.NeedsRecoveryCode(env.Admin));
    }

    [Fact]
    public void Un_cod_nou_il_anuleaza_pe_cel_vechi()
    {
        using var env = new TestEnvironment();
        var old = GiveCode(env, env.Admin);
        var current = GiveCode(env, env.Admin);

        Assert.False(env.Auth.RecoverPassword(old, NewPassword).Success);
        Assert.True(env.Auth.RecoverPassword(current, NewPassword).Success);
    }

    [Fact]
    public void Codul_schimba_doar_parola_contului_caruia_ii_apartine()
    {
        using var env = new TestEnvironment();
        var second = env.CreateUser("patron", "Patronul magazinului", UserRole.Admin);

        GiveCode(env, env.Admin);
        var code = GiveCode(env, second);

        var result = env.Auth.RecoverPassword(code, NewPassword);

        Assert.True(result.Success, result.Error);
        Assert.Equal(second.Id, result.Value!.Id);
        Assert.True(env.Auth.Login(env.Admin.Username, OldPassword).Success);
        Assert.False(env.Auth.NeedsRecoveryCode(env.Admin));
    }

    [Fact]
    public void Codul_cere_parola_contului_si_rolul_de_administrator()
    {
        using var env = new TestEnvironment();

        Assert.False(env.Auth.SetRecoveryCode(env.Admin.Id, RecoveryCode.Generate(), "gresita123").Success);
        Assert.False(env.Auth.SetRecoveryCode(env.Cashier.Id, RecoveryCode.Generate(), OldPassword).Success);
        Assert.False(env.Auth.NeedsRecoveryCode(env.Cashier));
        Assert.True(env.Auth.NeedsRecoveryCode(env.Admin));
    }

    [Fact]
    public void Contul_retrogradat_isi_pierde_codul_si_dupa_ce_redevine_administrator()
    {
        using var env = new TestEnvironment();
        var second = env.CreateUser("patron", "Patronul magazinului", UserRole.Admin);
        var code = GiveCode(env, second);

        second.Role = UserRole.Cashier;
        Assert.True(env.Auth.UpdateUser(second, env.Admin).Success);
        Assert.False(env.Auth.RecoverPassword(code, NewPassword).Success);

        second.Role = UserRole.Admin;
        Assert.True(env.Auth.UpdateUser(second, env.Admin).Success);
        Assert.False(env.Auth.RecoverPassword(code, NewPassword).Success);
    }

    [Fact]
    public void Resetarea_parolei_de_catre_alt_administrator_anuleaza_codul()
    {
        using var env = new TestEnvironment();
        var second = env.CreateUser("patron", "Patronul magazinului", UserRole.Admin);
        var code = GiveCode(env, second);

        Assert.True(env.Auth.ResetPassword(second.Id, "temporara1", env.Admin).Success);

        Assert.False(env.Auth.RecoverPassword(code, NewPassword).Success);
    }

    [Fact]
    public void Prea_multe_coduri_gresite_blocheaza_recuperarea_cinci_minute()
    {
        using var env = new TestEnvironment();
        var code = GiveCode(env, env.Admin);

        for (var i = 0; i < 5; i++)
            Assert.False(env.Auth.RecoverPassword(WrongCode, NewPassword).Success);

        var blocked = env.Auth.RecoverPassword(code, NewPassword);
        Assert.False(blocked.Success);
        Assert.Contains("Prea multe", blocked.Error!);

        env.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.True(env.Auth.RecoverPassword(code, NewPassword).Success);
    }

    [Fact]
    public void Parola_gresita_de_cinci_ori_nu_blocheaza_recuperarea_iar_ea_deblocheaza_contul()
    {
        using var env = new TestEnvironment();
        var code = GiveCode(env, env.Admin);

        for (var i = 0; i < 5; i++)
            env.Auth.Login(env.Admin.Username, "gresita123");
        Assert.Contains("Prea multe", env.Auth.Login(env.Admin.Username, OldPassword).Error!);

        Assert.True(env.Auth.RecoverPassword(code, NewPassword).Success);
        Assert.True(env.Auth.Login(env.Admin.Username, NewPassword).Success);
    }

    [Fact]
    public void O_parola_noua_prea_slaba_nu_consuma_codul()
    {
        using var env = new TestEnvironment();
        var code = GiveCode(env, env.Admin);

        Assert.False(env.Auth.RecoverPassword(code, "scurta").Success);
        Assert.True(env.Auth.RecoverPassword(code, NewPassword).Success);
    }

    [Fact]
    public void In_baza_de_date_si_in_jurnal_nu_ramane_codul()
    {
        using var env = new TestEnvironment();
        var code = GiveCode(env, env.Admin);
        var bare = RecoveryCode.Normalize(code)!;

        using var uow = env.Factory.Create();
        Assert.DoesNotContain(uow.Settings.GetAll().Values, v => v.Contains(code) || v.Contains(bare));
        Assert.DoesNotContain(uow.Audit.GetRecent(), a => (a.Details ?? "").Contains(code) || (a.Details ?? "").Contains(bare));
        Assert.Contains(uow.Audit.GetRecent(), a => a.Action == "RecoveryCodeCreated");
    }

    [Fact]
    public void Codurile_generate_sunt_diferite_si_nu_au_semne_care_se_confunda()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => RecoveryCode.Generate()).ToList();

        Assert.Equal(200, codes.Distinct().Count());
        Assert.All(codes, c => Assert.Matches("^[2-9A-HJ-NP-Z]{4}(-[2-9A-HJ-NP-Z]{4}){3}$", c));
    }

    [Theory]
    [InlineData("abcd-efgh-jklm-npqr", "ABCDEFGHJKLMNPQR")]
    [InlineData("  ABCD EFGH JKLM NPQR ", "ABCDEFGHJKLMNPQR")]
    [InlineData("ABCDEFGHJKLMNPQR", "ABCDEFGHJKLMNPQR")]
    [InlineData("ABCD-EFGH-JKLM", null)]
    [InlineData("ABCD-EFGH-JKLM-NPQ0", null)]
    [InlineData("", null)]
    public void Codul_se_citeste_indiferent_cum_e_tastat(string typed, string? expected) =>
        Assert.Equal(expected, RecoveryCode.Normalize(typed));

    private static string GiveCode(TestEnvironment env, AppUser user)
    {
        var code = RecoveryCode.Generate();
        var result = env.Auth.SetRecoveryCode(user.Id, code, OldPassword);
        Assert.True(result.Success, result.Error);
        return code;
    }
}
