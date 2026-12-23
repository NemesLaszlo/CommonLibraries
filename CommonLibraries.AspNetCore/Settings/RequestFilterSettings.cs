using CommonLibraries.AspNetCore.Filters;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CommonLibraries.AspNetCore.Settings;

/// <summary>Which filters run around every controller action, and how errors become responses.</summary>
public class RequestFilterSettings
{
    /// <summary>The built-in filters to use; all of them by default.</summary>
    public List<SystemFilter> SystemFilters { get; set; } = [.. Enum.GetValues<SystemFilter>()];

    /// <summary>
    /// Turns an exception that is not an <see cref="AppException"/> into one. The original exception is in the log, so the
    /// message for the caller can stay general. Without it, such exceptions go on to ASP.NET Core.
    /// </summary>
    public Func<Exception, AppException>? HandleUnhandledException { get; set; }

    /// <summary>Builds the error for a request whose input is not valid. Without it, the action runs and checks for itself.</summary>
    public Func<ActionExecutingContext, ModelStateDictionary, AppException>? HandleInvalidInput { get; set; }

    internal List<(object Filter, FilterPosition Position)> ExtraFilters { get; } = [];

    /// <summary>Adds a filter object of your own.</summary>
    public void AddFilter(IFilterMetadata filter, FilterPosition position) => ExtraFilters.Add((filter, position));

    /// <summary>Adds a filter of your own that gets its dependencies from the services.</summary>
    public void AddFilter<T>(FilterPosition position) where T : IFilterMetadata => ExtraFilters.Add((typeof(T), position));
}

/// <summary>Where to put a filter of your own among the built-in ones.</summary>
public enum FilterPosition
{
    /// <summary>Before every other filter.</summary>
    Start,

    /// <summary>After the filter that sets JSON as the response type, before error handling.</summary>
    AfterProducesJson,

    /// <summary>Inside error handling: exceptions of the filter become error responses.</summary>
    AfterExceptionHandling,

    /// <summary>After the input was checked, right before the action.</summary>
    End
}

/// <summary>Sets up <see cref="RequestFilterSettings"/>, one call after the other.</summary>
public class RequestFilterSettingsBuilder
{
    /// <summary>The settings built so far.</summary>
    public RequestFilterSettings Settings { get; } = new();

    /// <summary>Sets <see cref="RequestFilterSettings.HandleInvalidInput"/>.</summary>
    public RequestFilterSettingsBuilder SetInvalidInputHandler(Func<ActionExecutingContext, ModelStateDictionary, AppException> handler)
    {
        Settings.HandleInvalidInput = handler;
        return this;
    }

    /// <summary>Sets <see cref="RequestFilterSettings.HandleUnhandledException"/>.</summary>
    public RequestFilterSettingsBuilder SetUnhandledExceptionHandler(Func<Exception, AppException> handler)
    {
        Settings.HandleUnhandledException = handler;
        return this;
    }

    /// <summary>Uses only these built-in filters.</summary>
    public RequestFilterSettingsBuilder SetSystemFilters(IEnumerable<SystemFilter> filters)
    {
        Settings.SystemFilters = [.. filters];
        return this;
    }

    /// <inheritdoc cref="RequestFilterSettings.AddFilter(IFilterMetadata,FilterPosition)" />
    public RequestFilterSettingsBuilder AddExtraFilter(IFilterMetadata filter, FilterPosition position)
    {
        Settings.AddFilter(filter, position);
        return this;
    }

    /// <inheritdoc cref="RequestFilterSettings.AddFilter{T}(FilterPosition)" />
    public RequestFilterSettingsBuilder AddExtraFilter<T>(FilterPosition position) where T : IFilterMetadata
    {
        Settings.AddFilter<T>(position);
        return this;
    }
}
