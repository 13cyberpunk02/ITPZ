using Itpz.Application.Common.Results;

namespace Itpz.Application.Features.Schemas;

internal static class SchemaErrors
{
    public static readonly NotFound VersionNotFound = new("Версия схемы не найдена");

    public static NotFound ElementNotFound(string path) => new($"В схеме нет элемента «{path}»");

    public static Conflict VersionExists(string version) => new($"Версия схемы {version} уже загружена");

    public static Conflict VersionInUse(string version, int projects) =>
        new($"Версию {version} нельзя удалить: по ней создано проектов - {projects}. Её можно выключить, чтобы не создавать новые проекты.");
}
