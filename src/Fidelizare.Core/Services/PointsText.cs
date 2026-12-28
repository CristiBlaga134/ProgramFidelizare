namespace Fidelizare.Core.Services;

/// <summary>
/// Numărul de puncte scris cum se spune: „1 punct”, „15 puncte”, „155 de puncte”.
/// Mesajele de la casă se citesc cu voce tare clientului, deci trebuie să sune firesc.
/// </summary>
public static class PointsText
{
    public static string Of(int points)
    {
        if (points == 1)
            return "1 punct";

        var lastTwo = Math.Abs(points) % 100;
        return points == 0 || lastTwo is >= 1 and <= 19
            ? $"{points} puncte"
            : $"{points} de puncte";
    }
}
