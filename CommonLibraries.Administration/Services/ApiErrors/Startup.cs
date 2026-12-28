using CommonLibraries.Administration.Services.Settings;
using CommonLibraries.Administration.Settings;

namespace CommonLibraries.Administration.Services.ApiErrors;

/// <summary>Registers the API errors.</summary>
internal static class ApiErrorsStartup
{
    public static void AddApiErrors(SettingFields fields) => fields.Add<ApiErrorSettings>(ApiErrorSettings.Section, s => s.KeepFor);
}
