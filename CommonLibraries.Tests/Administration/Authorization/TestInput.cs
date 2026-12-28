using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Tests.Administration.Authorization;

internal sealed record TestInput([Required, MaxLength(5)] string? Text);
