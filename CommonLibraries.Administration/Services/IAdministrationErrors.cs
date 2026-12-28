namespace CommonLibraries.Administration.Services;

/// <summary>Builds errors with the application's own codes, for code that does not know the type of these codes.</summary>
internal interface IAdministrationErrors
{
    AppException Create(AdministrationError error, string message, object? details = null);
}
