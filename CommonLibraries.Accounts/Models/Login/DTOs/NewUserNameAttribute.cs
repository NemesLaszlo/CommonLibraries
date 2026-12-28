using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>A user name for a new account: letters and digits of every language, and <c>.</c>, <c>_</c> and <c>-</c>.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class NewUserNameAttribute() : RegularExpressionAttribute(@"^[\p{L}\p{M}\p{N}._-]{3,40}$");
