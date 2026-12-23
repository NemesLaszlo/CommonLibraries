namespace CommonLibraries.AspNetCore.Cors.Settings;

/// <summary>What pages of other sites may do. Nothing is allowed until <see cref="AllowOrigins"/> is set.</summary>
public class CorsHeaders
{
    /// <summary>The sites, such as <c>https://app.example.com</c>, or <c>*</c> for all.</summary>
    public string[]? AllowOrigins { get; set; }

    /// <summary>The HTTP methods, or <c>*</c>. GET, HEAD and POST need no entry.</summary>
    public string[]? AllowMethods { get; set; }

    /// <summary>The request headers, or <c>*</c>.</summary>
    public string[]? AllowHeaders { get; set; }

    /// <summary>True to accept cookies and other credentials. Has no effect when <see cref="AllowOrigins"/> is <c>*</c>.</summary>
    public bool AllowCredentials { get; set; }

    /// <summary>How long a browser may remember the answer; an hour when it is 0.</summary>
    public int MaxAgeSeconds { get; set; }

    /// <summary>The rules that allow what this one or the other one allows.</summary>
    public CorsHeaders Merge(CorsHeaders other)
    {
        return new CorsHeaders
        {
            MaxAgeSeconds = Math.Max(MaxAgeSeconds, other.MaxAgeSeconds),
            AllowCredentials = other.AllowCredentials || AllowCredentials,
            AllowHeaders = merge(AllowHeaders, other.AllowHeaders),
            AllowMethods = merge(AllowMethods, other.AllowMethods),
            AllowOrigins = merge(AllowOrigins, other.AllowOrigins)
        };

        static string[]? merge(string[]? a, string[]? b)
        {
            if (a is null or [])
                return b ?? a;
            if (b is null or [])
                return a;
            return a.Contains("*") || b.Contains("*") ? ["*"] : [.. a.Union(b)];
        }
    }
}
