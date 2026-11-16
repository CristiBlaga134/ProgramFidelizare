using Fidelizare.Core.Services;

namespace Fidelizare.Tests;

/// <summary>Citirea versiunilor publicate pe GitHub și decizia de actualizare.</summary>
public class ReleaseInfoTests
{
    private const string Hash = "3f786850e387550fdab836ed7e6dc881de23001b3f786850e387550fdab836ed";

    private static string ReleaseJson(string tag = "v1.2.0", bool prerelease = false, bool withChecksum = true) => $$"""
        {
          "tag_name": "{{tag}}",
          "name": "Program de fidelizare {{tag}}",
          "body": "Ce s-a schimbat față de v1.1.0:\n\n- Retur corectat",
          "html_url": "https://github.com/CristiBlaga134/ProgramFidelizare/releases/tag/{{tag}}",
          "draft": false,
          "prerelease": {{(prerelease ? "true" : "false")}},
          "published_at": "2026-11-16T09:30:00Z",
          "assets": [
            {
              "name": "ProgramFidelizare-Setup-1.2.0.exe",
              "size": 57829508,
              "browser_download_url": "https://github.com/x/releases/download/{{tag}}/ProgramFidelizare-Setup-1.2.0.exe"
            }{{(withChecksum ? """
            ,
            {
              "name": "ProgramFidelizare-Setup-1.2.0.exe.sha256",
              "size": 100,
              "browser_download_url": "https://github.com/x/releases/download/v1.2.0/ProgramFidelizare-Setup-1.2.0.exe.sha256"
            }
            """ : "")}}
          ]
        }
        """;

    [Fact]
    public void Versiunea_publicata_se_citeste_cu_installerul_si_amprenta()
    {
        var release = ReleaseInfo.Parse(ReleaseJson());

        Assert.NotNull(release);
        Assert.Equal(new Version(1, 2, 0), release.Version);
        Assert.Equal("v1.2.0", release.Tag);
        Assert.Equal("ProgramFidelizare-Setup-1.2.0.exe", release.SetupFileName);
        Assert.Equal(57829508, release.SetupSize);
        Assert.EndsWith(".exe.sha256", release.ChecksumUrl);
        Assert.Contains("Retur corectat", release.Notes);
        Assert.True(release.CanInstall);
    }

    [Fact]
    public void Fara_amprenta_versiunea_nu_se_poate_instala_automat()
    {
        var release = ReleaseInfo.Parse(ReleaseJson(withChecksum: false));

        Assert.NotNull(release);
        Assert.Null(release.ChecksumUrl);
        Assert.False(release.CanInstall);
    }

    [Fact]
    public void Versiunile_de_proba_si_etichetele_care_nu_sunt_versiuni_se_ignora()
    {
        Assert.Null(ReleaseInfo.Parse(ReleaseJson(prerelease: true)));
        Assert.Null(ReleaseInfo.Parse(ReleaseJson(tag: "test-final")));
    }

    [Theory]
    [InlineData("1.2.0", "1.1.9", true)]
    [InlineData("1.2.0", "1.2.0", false)]
    [InlineData("1.2.0", "1.2.0.0", false)]   // versiunea assembly-ului are patru componente
    [InlineData("1.2", "1.2.0", false)]
    [InlineData("1.10.0", "1.9.0", true)]     // comparație numerică, nu alfabetică
    [InlineData("1.0.1", "1.1.0", false)]
    public void Se_actualizeaza_doar_spre_o_versiune_mai_noua(string published, string installed, bool expected)
    {
        var release = new ReleaseInfo { Version = ReleaseInfo.ParseVersion(published)!, Tag = "v" + published };

        Assert.Equal(expected, release.IsNewerThan(Version.Parse(installed)));
    }

    [Theory]
    [InlineData("v1.2.0", "1.2.0")]
    [InlineData("1.2", "1.2.0")]
    [InlineData(" V2.0.3 ", "2.0.3")]
    public void Eticheta_se_transforma_in_versiune(string tag, string expected) =>
        Assert.Equal(Version.Parse(expected), ReleaseInfo.ParseVersion(tag));

    [Theory]
    [InlineData(Hash + "  ProgramFidelizare-Setup-1.2.0.exe")]
    [InlineData(Hash + " *ProgramFidelizare-Setup-1.2.0.exe\n")]
    [InlineData(Hash)]
    public void Amprenta_se_citeste_din_formele_obisnuite(string text) =>
        Assert.Equal(Hash, ReleaseInfo.ParseChecksum(text));

    [Theory]
    [InlineData("")]
    [InlineData("nu e o amprenta")]
    [InlineData("3f786850e387550fdab836ed7e6dc881de23001b")] // SHA-1, prea scurtă
    public void Amprenta_gresita_nu_se_accepta(string text) =>
        Assert.Null(ReleaseInfo.ParseChecksum(text));
}
