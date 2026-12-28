namespace CommonLibraries;

/// <summary>What can go wrong on the administration pages. The application gives each a code of its own when it registers them.</summary>
public enum AdministrationError
{
    /// <summary>The input does not fit (400).</summary>
    InvalidInput,

    /// <summary>There is no such thing (404).</summary>
    NotFound,

    /// <summary>Somebody else saved in the meantime, so the page has to be loaded again (409).</summary>
    ChangedMeanwhile
}
