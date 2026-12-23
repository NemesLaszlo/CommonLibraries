namespace CommonLibraries.AspNetCore.RequestBuffering;

/// <summary>Lets an action read the request body more than once. Needs <c>app.Common().UseRequestBuffering()</c>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class EnableRequestBufferingAttribute : Attribute
{
}
