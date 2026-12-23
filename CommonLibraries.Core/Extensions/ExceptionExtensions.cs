using System.Diagnostics.CodeAnalysis;

namespace CommonLibraries;

/// <summary>Finds an exception among the inner exceptions of another one.</summary>
public static class ExceptionExtensions
{
    /// <summary>The first exception of type <typeparamref name="T"/>, this one included, or null.</summary>
    public static T? GetInnerException<T>(this Exception exception) where T : Exception
    {
        for (var current = exception; current != null; current = current.InnerException)
            if (current is T match)
                return match;
        return null;
    }

    /// <summary>True when an exception of type <typeparamref name="T"/> was found, this one included.</summary>
    public static bool TryGetInnerException<T>(this Exception exception, [NotNullWhen(true)] out T? match) where T : Exception
    {
        match = GetInnerException<T>(exception);
        return match != null;
    }
}
