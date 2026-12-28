using System.Security.Cryptography;

namespace Fidelizare.Core.Services;

/// <summary>
/// Codul de recuperare al unui administrator: 16 caractere, scrise pe hârtie, cu
/// care se poate pune o parolă nouă când cea veche s-a uitat.
///
/// Alfabetul nu are 0, O, 1 și I, care se confundă la citirea de pe hârtie. Cele
/// 32 de semne rămase dau 80 de biți pentru 16 caractere, deci codul nu se poate
/// ghici nici de cineva care are o copie a bazei de date.
/// </summary>
public static class RecoveryCode
{
    public const int Length = 16;

    private const int GroupSize = 4;
    private const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    /// <summary>Un cod nou, în forma de afișat: ABCD-EFGH-JKLM-NPQR.</summary>
    public static string Generate() => Format(RandomNumberGenerator.GetString(Alphabet, Length));

    /// <summary>
    /// Codul așa cum se verifică: fără cratime și spații, cu litere mari. Null dacă
    /// ce s-a tastat nu poate fi un cod.
    /// </summary>
    public static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var cleaned = new string(text
            .Where(c => c != '-' && !char.IsWhiteSpace(c))
            .Select(char.ToUpperInvariant)
            .ToArray());

        return cleaned.Length == Length && cleaned.All(Alphabet.Contains) ? cleaned : null;
    }

    private static string Format(string code) =>
        string.Join('-', code.Chunk(GroupSize).Select(group => new string(group)));
}
