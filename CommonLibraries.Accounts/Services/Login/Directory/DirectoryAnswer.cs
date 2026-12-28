namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>What the directory says about somebody.</summary>
internal enum DirectoryAnswer
{
    /// <summary>The person may sign in, or stay signed in.</summary>
    Found,

    /// <summary>There is nobody, or nobody any more.</summary>
    NotFound,

    /// <summary>The person is disabled there, or the account has expired. A login does not check the password then.</summary>
    Disabled,

    /// <summary>The directory refused the password. That is also its answer for a person it has locked.</summary>
    WrongPassword,

    /// <summary>The directory cannot be reached, or refuses the service account. This says nothing about the person.</summary>
    NoAnswer
}
