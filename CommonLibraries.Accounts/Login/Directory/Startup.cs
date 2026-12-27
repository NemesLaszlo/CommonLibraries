using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CommonLibraries.Accounts.Login.Directory;

/// <summary>Registers the LDAP server or Active Directory as a source of users.</summary>
internal static class DirectoryServicesExtensions
{
    public static void AddDirectoryLogin(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<DirectoryConnector>();
        services.AddSingleton<IUserDirectory, UserDirectory>();
        services.AddSingleton<DirectoryStartCheck>();
        services.AddSingleton<DirectoryStatus>();
        services.AddSingleton<IDirectoryStatus>(provider => provider.GetRequiredService<DirectoryStatus>());
    }
}
