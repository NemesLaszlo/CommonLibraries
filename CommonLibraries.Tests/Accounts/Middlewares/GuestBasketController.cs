using CommonLibraries.Accounts.Middlewares;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Tests.Accounts.Middlewares;

[ApiController]
[Route("guest-basket")]
[RequireSameOrigin]
public class GuestBasketController : ControllerBase
{
    [HttpGet]
    [HttpPost]
    public string Use() => "in";
}
