namespace CommonLibraries.Accounts.Services.Mail;

/// <summary>What an email about an account needs.</summary>
/// <param name="Email">The address to send to.</param>
/// <param name="UserName">The name to sign in with. One address can belong to several accounts.</param>
/// <param name="DisplayName">The name to greet with.</param>
/// <param name="Link">The full address of the page. It can hold a secret, so it belongs in no log.</param>
public record AccountMail(string Email, string UserName, string DisplayName, string Link);
