using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace CommonLibraries.AspNetCore.Swagger;

/// <summary>
/// Sorts controllers into API documents: into the one of <see cref="CustomSwaggerDocumentAttribute"/>, otherwise into the
/// default one. Add it to <c>MvcOptions.Conventions</c>.
/// </summary>
public class SwaggerDocumentConvention(string defaultDocumentName) : IControllerModelConvention
{
    /// <summary>The document of controllers without the attribute.</summary>
    public string DefaultDocumentName { get; } = defaultDocumentName;

    /// <inheritdoc />
    public void Apply(ControllerModel controller) =>
        controller.ApiExplorer.GroupName = controller.Attributes.OfType<CustomSwaggerDocumentAttribute>().FirstOrDefault()?.DocumentName
            ?? DefaultDocumentName;
}
