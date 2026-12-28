using CommonLibraries.Accounts.Models.Accounts;

namespace CommonLibraries.Accounts.Services.Mail;

/// <summary>An email to send. It names no account when it was asked for with a name or an address, because there may be none.</summary>
/// <param name="Purpose">What the link in the email is for.</param>
/// <param name="Address">The public address of the application, for the link.</param>
/// <param name="AccountId">The account, when it is known.</param>
/// <param name="NameOrEmailKey">Otherwise the comparison form of a user name or an email address.</param>
internal sealed record MailOrder(AccountTokenPurpose Purpose, string Address, Guid? AccountId, string? NameOrEmailKey);
