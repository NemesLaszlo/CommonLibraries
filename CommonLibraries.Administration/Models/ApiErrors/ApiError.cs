using System.ComponentModel.DataAnnotations;
using CommonLibraries.Administration.Database;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommonLibraries.Administration.Models.ApiErrors;

/// <summary>An error that the API answered with. What somebody typed is never part of it.</summary>
public class ApiError : DbModel<ApiError>
{
    internal const int CodeLength = 100;
    internal const int MessageLength = 500;
    internal const int ExceptionTypeLength = 200;
    internal const int MethodLength = 10;
    internal const int PathLength = 500;
    internal const int ServerLength = 64;
    internal const int RequestIdLength = 64;

    /// <summary>The id.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>When it happened (UTC).</summary>
    public DateTime At { get; set; }

    /// <summary>The HTTP status of the answer.</summary>
    public int Status { get; set; }

    /// <summary>The application's error code, or null for an error outside the controllers.</summary>
    [MaxLength(CodeLength)]
    public string? Code { get; set; }

    /// <summary>The message that the caller got, without its details. Null for an error outside the controllers.</summary>
    [MaxLength(MessageLength)]
    public string? Message { get; set; }

    /// <summary>The class of an exception that nobody expected. Its text is in the log only.</summary>
    [MaxLength(ExceptionTypeLength)]
    public string? ExceptionType { get; set; }

    /// <summary>The HTTP method.</summary>
    [MaxLength(MethodLength)]
    public string Method { get; set; } = "";

    /// <summary>The path, without the query string.</summary>
    [MaxLength(PathLength)]
    public string Path { get; set; } = "";

    /// <summary>The account that sent the request, or null for a visitor.</summary>
    public Guid? AccountId { get; set; }

    /// <summary>The server that answered.</summary>
    [MaxLength(ServerLength)]
    public string Server { get; set; } = "";

    /// <summary>The id of the request, which the answer and its lines in the log have too.</summary>
    [MaxLength(RequestIdLength)]
    public string RequestId { get; set; } = "";

    /// <inheritdoc />
    protected override void OnModelCreating(EntityTypeBuilder<ApiError> builder)
    {
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasIndex(e => e.At);
        builder.HasIndex(e => new { e.Code, e.At });
        builder.HasIndex(e => new { e.AccountId, e.At });
        builder.HasIndex(e => e.RequestId);
        builder.IsAdministrationTable("ApiErrors");
    }
}
