namespace CommonLibraries.Accounts.Endpoints;

/// <summary>The signed-in user.</summary>
internal sealed class SignedInUserDTO
{
    public Guid Id { get; set; }

    public string UserName { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public string? Email { get; set; }

    public bool EmailConfirmed { get; set; }

    /// <summary>All permissions of the user, also those that another one includes.</summary>
    public string[] Permissions { get; set; } = [];

    /// <summary>False when the application has to ask for its own fields first.</summary>
    public bool ProfileComplete { get; set; }
}

/// <summary>One session of the signed-in user.</summary>
internal sealed class SessionDTO
{
    public Guid Id { get; set; }

    /// <summary>The browser and the system, such as "Chrome on Windows"; null when they are not known.</summary>
    public string? Device { get; set; }

    public DateTime Created { get; set; }

    /// <summary>To about five minutes.</summary>
    public DateTime LastSeen { get; set; }

    public DateTime Ends { get; set; }

    /// <summary>True for the session of this request.</summary>
    public bool Current { get; set; }
}
