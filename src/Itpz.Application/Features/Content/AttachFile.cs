using System.Xml.Linq;
using FluentValidation;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Schemas;
using Itpz.Application.Common.Validation;
using Itpz.Application.Features.Files;
using Itpz.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Itpz.Application.Features.Content;

/// <param name="Fingerprint">Отпечаток файлового раздела из ответа на чтение.</param>
public sealed record AttachFileRequest(string Fingerprint, Guid FileId);

internal sealed class AttachFileValidator : AbstractValidator<AttachFileRequest>
{
    public AttachFileValidator()
    {
        RuleFor(request => request.Fingerprint).NotEmpty().WithName("Отпечаток раздела");
        RuleFor(request => request.FileId).NotEmpty().WithName("Файл");
    }
}

public sealed record AttachFileCommand(Guid WorkspaceId, string? Path, AttachFileRequest Request);

/// <summary>
/// Привязка загруженного файла к файловому разделу записки: имя, формат, папка, CRC32 и подписи
/// заполняются по самому файлу. Остальное содержимое раздела (например, описание модели) сохраняется.
/// </summary>
public sealed class AttachFileHandler(IAppDbContext db, NoteWriter writer) : ICommandHandler<AttachFileCommand, ContentNodeResponse, Error>
{
    private static readonly string[] FileFields = ["FileName", "FileFormat", "FileRelativePath", "FileChecksum", "SignFile"];

    public async Task<Result<ContentNodeResponse, Error>> Handle(AttachFileCommand command, CancellationToken cancellationToken)
    {
        var file = await db.ProjectFiles
            .Include(candidate => candidate.Signatures)
            .FirstOrDefaultAsync(candidate => candidate.Id == command.Request.FileId && candidate.ProjectId == command.WorkspaceId, cancellationToken);

        if (file is null)
        {
            return FileErrors.NotFound;
        }

        if (file.Status == FileStatus.Uploading || file.Checksum is null)
        {
            return FileErrors.StillUploading;
        }

        return await writer.WriteAsync(command.WorkspaceId, (_, document, format) => Attach(document, format, command, file), $"Указан файл {FileNames.Combine(file.RelativePath, file.Name)}", cancellationToken);
    }

    private static Result<XElement, Error> Attach(XDocument document, SchemaModel format, AttachFileCommand command, ProjectFile file)
    {
        if (NoteXml.Find(document, command.Path) is not { } section)
        {
            return ContentErrors.SectionNotFound(command.Path ?? "/");
        }

        if (NoteXml.Fingerprint(section) != command.Request.Fingerprint)
        {
            return ContentErrors.ChangedMeanwhile;
        }

        if (format.Find(NoteXml.PathOf(section))?.Type.Value is not ComplexDef definition || !FileSections.IsFileSection(definition))
        {
            return ValidationFailed.For("path", "К этому разделу нельзя привязать файл");
        }

        if (Format(definition.FindChild("FileFormat"), file.Extension).Failed(out var fileFormat, out Result<XElement, Error> formatError))
        {
            return formatError;
        }

        section.Elements().Where(child => FileFields.Contains(child.Name.LocalName)).Remove();

        var fields = new List<XElement>
        {
            new("FileName", file.Name),
            new("FileFormat", fileFormat),
            new("FileChecksum", file.Checksum),
        };

        if (file.RelativePath.Length > 0 && definition.FindChild("FileRelativePath") is not null)
        {
            fields.Add(new XElement("FileRelativePath", file.RelativePath));
        }

        if (definition.FindChild("SignFile")?.Type.Value is ComplexDef signType)
        {
            var folderField = signType.FindChild("RelativePath") is not null ? "RelativePath" : null;

            fields.AddRange(file.Signatures.OrderBy(signature => signature.Name).Select(signature => new XElement("SignFile",
                new XElement("FileName", signature.Name),
                new XElement("FileFormat", FileNames.Extension(signature.Name) is { Length: > 0 } extension ? extension : "sig"),
                folderField is not null && file.RelativePath.Length > 0 ? new XElement(folderField, file.RelativePath) : null,
                new XElement("FileChecksum", signature.Checksum))));
        }

        var order = definition.Children.Select((child, index) => (child.Name, index)).ToDictionary(pair => pair.Name, pair => pair.index);
        var children = section.Elements().Concat(fields).OrderBy(child => order.GetValueOrDefault(child.Name.LocalName, int.MaxValue)).ToList();
        section.ReplaceNodes(children);

        return section;
    }

    /// <summary>Формат файла: расширение; если схема задаёт список (модели - IFC, XML, LandXML), значение из списка.</summary>
    private static Result<string, Error> Format(ElementDef? field, string extension)
    {
        if (field?.Type.Value is not SimpleTypeDef { Enumeration.Count: > 0 } type)
        {
            return extension.Length > 0 ? extension : "bin";
        }

        var match = type.Enumeration.FirstOrDefault(option => string.Equals(option.Value, extension, StringComparison.OrdinalIgnoreCase));

        return match is not null
            ? match.Value
            : ValidationFailed.For("fileId", $"Файл с расширением «{extension}» сюда не подходит. Допустимые форматы: {string.Join(", ", type.Enumeration.Select(option => option.Value))}");
    }
}

internal sealed class AttachFileEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/workspaces/{id:guid}/content/file", (Guid id, string? path, AttachFileRequest request, AttachFileHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(new AttachFileCommand(id, path, request), cancellationToken).ToHttp())
        .Validate<AttachFileRequest>()
        .RequireAuthorization()
        .WithTags("Записка")
        .WithSummary("Привязать файл к разделу записки")
        .WithDescription("path - файловый раздел (например, …/Document[1]/File[1]). Имя, формат, папка, CRC32 и подписи берутся из загруженного файла.");
}

/// <summary>Файловые разделы схемы: есть имя файла и контрольная сумма (tFile, tModelFile).</summary>
public static class FileSections
{
    public static bool IsFileSection(ComplexDef type) => type.FindChild("FileName") is not null && type.FindChild("FileChecksum") is not null;

    /// <summary>Ссылки на файлы в документе; подписи (SignFile) - отдельно, внутри файла.</summary>
    public static IEnumerable<XElement> References(XDocument document) => document.Descendants()
        .Where(element => element.Name.LocalName != "SignFile" && element.Element("FileName") is not null && element.Element("FileChecksum") is not null);
}
