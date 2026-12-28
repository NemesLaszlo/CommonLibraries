using CommonLibraries.Administration.Settings;
using CommonLibraries.AspNetCore.Services.LogHelperService;
using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Administration.Services.AppConfig.LogLevels;

/// <summary>The levels of the log. Read as the logger does it, where one that is missing follows another one.</summary>
internal sealed class LogLevelGroup() : SettingGroup(LogLevelSettings.Section, typeof(LogLevelSettings),
[
    .. new[] { nameof(LogLevelSettings.Default), nameof(LogLevelSettings.Microsoft), nameof(LogLevelSettings.System) }
        .Select(name => new SettingField(LogLevelSettings.Section, typeof(LogLevelSettings).GetProperty(name)!))
])
{
    public override object Read(IConfiguration configuration) => new LogLevelSettings
    {
        Default = SerilogMinimumLevelReader.Read(configuration, LogChannel.Default),
        Microsoft = SerilogMinimumLevelReader.Read(configuration, LogChannel.Microsoft),
        System = SerilogMinimumLevelReader.Read(configuration, LogChannel.System)
    };
}
