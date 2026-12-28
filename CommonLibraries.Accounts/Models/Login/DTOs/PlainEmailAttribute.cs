using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Accounts.Models.Login.DTOs;

/// <summary>
/// One plain email address. Mail programs also read <c>Ada &lt;ada@example.com&gt;</c> and lists, and so one mailbox could have
/// several forms.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class PlainEmailAttribute() : RegularExpressionAttribute("""^[^\s@<>()\[\],;:\\"]+@[^\s@<>()\[\],;:\\"]+$""");
