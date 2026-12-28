using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Accounts.Services.Mail;

/// <summary>
/// Sends emails one after the other, after the requests that ordered them have got their answers. An email that cannot be sent, or
/// that waits while the application stops, is lost; the user can ask for another one.
/// </summary>
internal sealed class MailQueue(IServiceScopeFactory scopes, ILogger<MailQueue> log) : BackgroundService
{
    private const int MostWaiting = 1000;

    private static readonly TimeSpan longestTime = TimeSpan.FromMinutes(1);

    private readonly Channel<MailOrder> _orders = Channel.CreateBounded<MailOrder>(new BoundedChannelOptions(MostWaiting) { SingleReader = true });

    public void Add(MailOrder order)
    {
        if (!_orders.Writer.TryWrite(order))
            log.LogWarning("An email about an account was not sent, because {Count} others are waiting. Check that the mail server answers; " +
                "the user can ask for the email again", MostWaiting);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var order in _orders.Reader.ReadAllAsync(stoppingToken))
            try
            {
                using var time = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                time.CancelAfter(longestTime);
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IAccountMailService>().SendAsync(order, time.Token);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning(ex, "An email for {Purpose} was not sent. Check the settings of the mail server; the user can ask for the email again",
                    order.Purpose);
            }
    }
}
