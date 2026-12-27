using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Accounts.Database;

/// <summary>Who a user is in the directory or at a provider.</summary>
public class AccountLogin : DbModel<AccountLogin>
{
    /// <summary>The id.</summary>
    public Guid Id { get; set; }

    /// <summary>The account.</summary>
    public Guid AccountId { get; set; }

    /// <summary>The directory or the provider.</summary>
    [MaxLength(50)]
    public string Provider { get; set; } = "";

    /// <summary>Who vouches for the subject: the issuer of the provider's tokens, or the directory.</summary>
    [MaxLength(500)]
    public string Issuer { get; set; } = "";

    /// <summary>The id of the user there, which never changes.</summary>
    [MaxLength(500)]
    public string Subject { get; set; } = "";

    /// <summary>
    /// The SHA-256 of provider, issuer and subject. Two logins never have the same. The three columns cannot be unique
    /// themselves, because some databases take <c>abc</c> and <c>ABC</c> for the same, and these are two users.
    /// </summary>
    [MaxLength(ComparisonForm.Length)]
    public string IdentityKey { get; set; } = "";

    /// <summary>Makes an <see cref="IdentityKey"/>. The values are stored, so this can never change, or users lose their accounts.</summary>
    internal static string IdentityKeyOf(string provider, string issuer, string subject)
    {
        // With their lengths, so no two identities give the same text.
        var text = string.Concat(new[] { provider, issuer, subject }.Select(part => $"{part.Length}:{part}"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<AccountLogin> builder)
    {
        builder.HasIndex(l => l.IdentityKey).IsUnique();
        builder.BelongsToAccount();
    }
}
