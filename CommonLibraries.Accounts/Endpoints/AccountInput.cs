using System.ComponentModel.DataAnnotations;
using CommonLibraries.Accounts.Login.Local;

namespace CommonLibraries.Accounts.Endpoints;

/// <summary>A user name for a new account: letters and digits of every language, and <c>.</c>, <c>_</c> and <c>-</c>.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class NewUserNameAttribute() : RegularExpressionAttribute(@"^[\p{L}\p{M}\p{N}._-]{3,40}$");

/// <summary>A new password. Its length matters most, so there are no rules about digits or capital letters.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class NewPasswordAttribute : StringLengthAttribute
{
    public NewPasswordAttribute() : base(Passwords.MaxLength) => MinimumLength = Passwords.MinLength;
}

/// <summary>
/// One plain email address. Mail programs also read <c>Ada &lt;ada@example.com&gt;</c> and lists, and so one mailbox could have
/// several forms.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class PlainEmailAttribute() : RegularExpressionAttribute("""^[^\s@<>()\[\],;:\\"]+@[^\s@<>()\[\],;:\\"]+$""");
