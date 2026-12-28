using System.Runtime.CompilerServices;

namespace ShotDesk.Verification;

/// <summary>Kleine, abhängigkeitsfreie Assertion-Hilfen für den Verification-Runner.</summary>
internal sealed class VerificationException : Exception
{
    public VerificationException(string message)
        : base(message)
    {
    }
}

/// <summary>Kennzeichnet einen Test, der in der aktuellen Umgebung nicht ausführbar ist.</summary>
internal sealed class SkipException : Exception
{
    public SkipException(string message)
        : base(message)
    {
    }
}

internal static class Check
{
    public static void True(bool condition, string message, [CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (!condition)
        {
            throw new VerificationException($"{message} (Ausdruck: {expression})");
        }
    }

    public static void False(bool condition, string message, [CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (condition)
        {
            throw new VerificationException($"{message} (Ausdruck: {expression})");
        }
    }

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new VerificationException($"{message} – erwartet: <{expected}>, tatsächlich: <{actual}>");
        }
    }

    public static void Near(double expected, double actual, double tolerance, string message)
    {
        if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
        {
            throw new VerificationException($"{message} – erwartet: {expected} ± {tolerance}, tatsächlich: {actual}");
        }
    }

    public static TException Throws<TException>(Action action, string message)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new VerificationException($"{message} – erwartet wurde {typeof(TException).Name}, geworfen wurde {ex.GetType().Name}: {ex.Message}");
        }

        throw new VerificationException($"{message} – es wurde keine Ausnahme geworfen, erwartet wurde {typeof(TException).Name}.");
    }
}
