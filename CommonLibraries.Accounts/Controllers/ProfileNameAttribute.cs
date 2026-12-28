using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace CommonLibraries.Accounts.Controllers;

/// <summary>Names the controller in the OpenAPI document, where the name of a generic type would look strange.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class ProfileNameAttribute : Attribute, IControllerModelConvention
{
    public void Apply(ControllerModel controller) => controller.ControllerName = "Profile";
}
