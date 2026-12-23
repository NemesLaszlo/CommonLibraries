namespace CommonLibraries.Core.Services.Request;

/// <summary>Gives the id that connects a response with its log lines.</summary>
public interface IRequestIdService
{
    /// <summary>The id of the current request; outside a request, an id that stays the same for this instance.</summary>
    string RequestId { get; }
}
