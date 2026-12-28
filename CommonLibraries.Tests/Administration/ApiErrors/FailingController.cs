using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CommonLibraries.Tests.Administration.ApiErrors;

/// <summary>A page of the application where everything goes wrong.</summary>
[Route("test/failing")]
public class FailingController : ControllerBase
{
    [HttpGet("{status:int}")]
    public string Expected(int status) => throw new AppException<TestError>(TestError.NotFound, new { typed = "marked-details" }, "There is no such book", status);

    [HttpGet("unexpected")]
    public string Unexpected() => throw new InvalidOperationException("marked-exception");

    [HttpGet("long-name")]
    public string LongName() => throw new
        AnExceptionWithANameThatIsMuchLongerThanItsColumnBecauseSomebodyWantedToSayEverythingInOneNameAndNobodyStoppedThemWhenItWasTimeToStopSoItWentOnAndOnAndOnUntilThereWasNothingLeftToSayAboutTheReasonOfThisFailureException();

    [HttpGet("generic")]
    public string Generic() => throw new GenericException<Dictionary<string, int>>();

    [HttpGet("many")]
    public string Many() => throw new AggregateException(new FormatException("marked-exception"), new IOException());

    [HttpGet("own-form")]
    public string OwnForm() => throw new OwnFormException();

    [HttpGet("built")]
    public IActionResult Built() => StatusCode(500, "The action made this answer itself");

    [HttpGet("aborted")]
    public string Aborted()
    {
        HttpContext.Abort();
        throw new InvalidOperationException();
    }

    [HttpPost("invitations/{invitationToken}/{number:int}")]
    public string Invitation([FromBody] Dictionary<string, string> body) => throw new AppException<TestError>(TestError.General, body,
        "No answer from https://shop:marked-url-password@pay.example.com/cb?code=marked-url-code&page=2\r\nTry again", 502);

    private sealed class
        AnExceptionWithANameThatIsMuchLongerThanItsColumnBecauseSomebodyWantedToSayEverythingInOneNameAndNobodyStoppedThemWhenItWasTimeToStopSoItWentOnAndOnAndOnUntilThereWasNothingLeftToSayAboutTheReasonOfThisFailureException
        : Exception;

    private sealed class GenericException<T> : Exception;

    /// <summary>An error whose answer has another form than those of the library.</summary>
    private sealed class OwnFormException() : AppException("This shop is closed", 503)
    {
        public override object BuildDto(string? requestId) => new { closed = true };
    }
}
