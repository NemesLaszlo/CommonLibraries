namespace CommonLibraries.AspNetCore.Swagger;

/// <summary>Puts a controller into another API document than the default one.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class CustomSwaggerDocumentAttribute(string documentName) : Attribute
{
    /// <summary>The name of the document.</summary>
    public string DocumentName { get; } = documentName;
}
