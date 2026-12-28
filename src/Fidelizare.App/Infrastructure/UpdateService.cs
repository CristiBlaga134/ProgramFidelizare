using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using Fidelizare.Core.Services;
using Fidelizare.Data.Sqlite;

namespace Fidelizare.App.Infrastructure;

/// <summary>
/// Actualizarea programului din GitHub Releases.
///
/// Drumul complet: la pornire se întreabă GitHub care e ultima versiune publicată.
/// Dacă e mai nouă, fereastra principală o anunță. La cerere, installerul se
/// descarcă, i se verifică amprenta SHA-256, se face o copie a bazei de date și
/// se pornește instalarea silențioasă; programul se închide, iar installerul îl
/// repornește la final. Fără internet nu se întâmplă nimic: verificarea eșuează
/// în tăcere și programul lucrează ca până acum.
/// </summary>
public static class UpdateService
{
    public const string Repository = "CristiBlaga134/ProgramFidelizare";
    public const string KeyAutoCheck = "update.auto_check";

    private const string LatestReleaseUrl = $"https://api.github.com/repos/{Repository}/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>Versiunea care rulează acum, cu trei componente.</summary>
    public static Version CurrentVersion =>
        ReleaseInfo.Normalize(typeof(UpdateService).Assembly.GetName().Version ?? new Version(1, 0, 0));

    public static bool IsAutoCheckEnabled()
    {
        using var uow = AppServices.Current.Factory.Create();
        return uow.Settings.Get(KeyAutoCheck) != "0";
    }

    public static void SetAutoCheck(bool enabled)
    {
        using var uow = AppServices.Current.Factory.Create();
        uow.Settings.Set(KeyAutoCheck, enabled ? "1" : "0");
        uow.Commit();
    }

    /// <summary>
    /// Ultima versiune publicată, dacă e mai nouă decât cea instalată; altfel null.
    /// Excepțiile de rețea ajung la apelant: verificarea manuală le arată, cea
    /// automată le ignoră.
    /// </summary>
    public static async Task<ReleaseInfo?> CheckAsync(CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var response = await Http.SendAsync(request, timeout.Token);

        // Nicio versiune publicată încă.
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(timeout.Token);
        var release = ReleaseInfo.Parse(json);

        return release is not null && release.IsNewerThan(CurrentVersion) ? release : null;
    }

    /// <summary>
    /// Verificarea făcută din oficiu, la autentificare și în timpul zilei. Nu spune
    /// nimic dacă e oprită din Administrare, dacă nu există internet sau dacă GitHub
    /// nu răspunde: un program de casă nu se oprește pentru asta.
    /// </summary>
    public static async Task<ReleaseInfo?> CheckQuietlyAsync()
    {
        try
        {
            return IsAutoCheckEnabled() ? await CheckAsync(CancellationToken.None) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Descarcă installerul și îi verifică amprenta. O versiune fără amprentă
    /// publicată, sau cu una care nu se potrivește, nu se instalează: fișierul ar
    /// putea fi incomplet sau altul decât cel publicat.
    /// </summary>
    /// <returns>Calea installerului verificat.</returns>
    public static async Task<string> DownloadAsync(
        ReleaseInfo release, IProgress<double> progress, CancellationToken cancellation)
    {
        if (!release.CanInstall)
        {
            throw new InvalidOperationException(
                "Versiunea publicată nu are installer sau amprentă SHA-256, deci nu poate fi instalată automat. " +
                "Se poate descărca de pe pagina versiunii.");
        }

        var checksumText = await Http.GetStringAsync(release.ChecksumUrl, cancellation);
        var expected = ReleaseInfo.ParseChecksum(checksumText)
            ?? throw new InvalidOperationException("Fișierul cu amprenta installerului nu are forma așteptată.");

        var folder = Path.Combine(Path.GetTempPath(), "ProgramFidelizare-actualizare");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, release.SetupFileName!);

        using (var response = await Http.GetAsync(release.SetupUrl, HttpCompletionOption.ResponseHeadersRead, cancellation))
        {
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength ?? release.SetupSize;

            await using var source = await response.Content.ReadAsStreamAsync(cancellation);
            await using var target = File.Create(path);

            var buffer = new byte[81920];
            long received = 0;
            int read;

            while ((read = await source.ReadAsync(buffer, cancellation)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellation);
                received += read;

                if (total > 0)
                    progress.Report((double)received / total);
            }
        }

        string actual;
        await using (var stream = File.OpenRead(path))
            actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));

        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            TryDelete(path);
            throw new InvalidOperationException(
                "Installerul descărcat nu are amprenta publicată. Fișierul a fost șters și nu s-a instalat nimic. " +
                "Încearcă din nou mai târziu.");
        }

        return path;
    }

    /// <summary>Copie a bazei de date chiar înainte de instalare, numită după versiunea care urmează.</summary>
    public static string BackupBeforeUpdate(ReleaseInfo release)
    {
        var services = AppServices.Current;
        var destination = Path.Combine(
            AutoBackup.MainFolder,
            $"fidelizare-inainte-de-v{release.Version}-{services.Clock.Now:yyyy-MM-dd-HHmm}.db");

        DatabaseBackup.Create(services.DatabasePath, destination);
        return destination;
    }

    /// <summary>
    /// Pornește installerul în mod silențios. Windows cere drepturi de administrator;
    /// dacă cererea e refuzată, întoarce false și programul rămâne deschis.
    /// </summary>
    public static bool LaunchInstaller(string setupPath)
    {
        var log = Path.Combine(Path.GetDirectoryName(setupPath)!, "instalare.log");

        try
        {
            Process.Start(new ProcessStartInfo(setupPath)
            {
                // Necesar pentru cererea de drepturi de administrator (UAC).
                UseShellExecute = true,
                Arguments = $"/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /LOG=\"{log}\"",
            });

            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // ERROR_CANCELLED: utilizatorul a refuzat cererea de drepturi.
            return false;
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };

        // GitHub refuză cererile fără User-Agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"ProgramFidelizare/{CurrentVersion}");
        return client;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }
}
