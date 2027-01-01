using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace CommonLibraries.Tests.Administration.Status;

/// <summary>Reads the status page as somebody who may.</summary>
internal static class StatusPage
{
    public static async Task<JsonNode> ReadStatusAsync(this WebApplication app, AdministrationDatabase database)
    {
        var cookie = await app.SignInWithAsync(database, "StatusReader");
        using var response = await app.SendAsync(HttpMethod.Get, "api/administration/status", cookie);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonNode>())!;
    }

    /// <summary>The value, the type and the state of a line.</summary>
    public static (string Value, string Type, string State) Line(this JsonNode page, string section, string name, string? subject = null)
    {
        var lines = page["sections"]!.AsArray().Single(s => (string)s!["name"]! == section)!["lines"]!.AsArray();
        var line = lines.Single(l => (string)l!["name"]! == name && (string?)l["subject"] == subject)!;
        return ((string)line["value"]!, (string)line["type"]!, (string)line["state"]!);
    }
}
