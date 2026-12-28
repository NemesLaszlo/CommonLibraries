using CommonLibraries.Accounts;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Login;

/// <summary>Fails with an error of the accounts, and with the same error of the application itself.</summary>
[ApiController]
[Route("account-errors")]
public class AccountErrorsController(IServiceProvider services) : ControllerBase
{
    [HttpGet("library")]
    public string GetLibrary() => throw services.GetRequiredService<IAccountErrors>().Create(AccountError.NotAllowed, "No", new { Id = 5 });

    [HttpGet("application")]
    public string GetApplication() => throw new AppException<TestError>(TestError.InvalidInput, new { Id = 5 }, "No", 403);
}
