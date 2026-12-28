namespace CommonLibraries.Administration.Services.AppConfig.LogLevels;

/// <summary>Lets the logger follow the levels of the app configuration page while the application runs.</summary>
internal interface IAppLogLevelService
{
    /// <summary>True when the library sets the levels of this application.</summary>
    bool CanChange { get; }

    /// <summary>The levels of this node, for people: <c>Default Information, Microsoft Warning, System Warning</c>.</summary>
    string Text { get; }

    /// <summary>Takes the levels over that the settings have now.</summary>
    void Apply();
}
