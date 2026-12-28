using System.ComponentModel.DataAnnotations;
using CommonLibraries.Accounts.Services.Login.Local;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>A new password. Its length matters most, so there are no rules about digits or capital letters.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class NewPasswordAttribute : StringLengthAttribute
{
    public NewPasswordAttribute() : base(Passwords.MaxLength) => MinimumLength = Passwords.MinLength;
}
