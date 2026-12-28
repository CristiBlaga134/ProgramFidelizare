using System.Globalization;

namespace Fidelizare.Core.Services;

/// <summary>
/// Datele cu care pornește un client nou, ghicite din ce s-a căutat deja la casă.
/// Clientul tocmai și-a spus telefonul sau e-mailul; nu i se cere a doua oară.
/// </summary>
public sealed class CustomerDraft
{
    public string LastName { get; init; } = string.Empty;

    public string FirstName { get; init; } = string.Empty;

    /// <summary>Telefonul sau e-mailul, așa cum a fost tastat.</summary>
    public string Contact { get; init; } = string.Empty;

    public static CustomerDraft FromSearch(string? text)
    {
        text = (text ?? string.Empty).Trim();

        if (text.Length == 0)
            return new CustomerDraft();

        // Un telefon scris greșit rămâne în câmp, ca să fie corectat, nu rescris.
        if (text.Contains('@') || !text.Any(char.IsLetter))
            return new CustomerDraft { Contact = text };

        // Litere amestecate cu cifre: nu e nici nume, nici telefon.
        if (text.Any(char.IsDigit))
            return new CustomerDraft();

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(w.ToLower(CultureInfo.CurrentCulture)))
            .ToList();

        return new CustomerDraft
        {
            LastName = words[0],
            FirstName = string.Join(' ', words.Skip(1)),
        };
    }

    /// <summary>
    /// Desparte câmpul unic „telefon sau e-mail”. Întoarce mesajul de eroare dacă
    /// textul nu poate fi niciuna, altfel null.
    /// </summary>
    public static string? ParseContact(string? text, out string? phone, out string? email)
    {
        phone = null;
        email = null;
        text = (text ?? string.Empty).Trim();

        if (text.Length == 0)
            return "Cere clientului telefonul sau e-mailul: după el îl găsești data viitoare.";

        if (text.Contains('@'))
        {
            email = text;
            return null;
        }

        // Fără verificarea aceasta, un text oarecare ar rămâne fără cifre și s-ar
        // pierde în tăcere la normalizarea telefonului.
        if (text.Any(char.IsLetter) || LoyaltyService.NormalizePhone(text).Length < 6)
            return "Telefonul sau e-mailul nu pare corect. Verifică-l cu clientul.";

        phone = text;
        return null;
    }
}
