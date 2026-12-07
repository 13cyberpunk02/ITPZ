using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Itpz.Application.Common.Abstractions;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Messaging;
using Itpz.Application.Common.Results;
using Itpz.Application.Common.Validation;
using Itpz.Application.Features.Users;
using Itpz.Domain.Entities;

namespace Itpz.Application.Features.Auth;

public sealed record UpdateSettingsRequest(NoteView NoteView, bool AutoSave);

internal sealed class UpdateSettingsValidator : AbstractValidator<UpdateSettingsRequest>
{
    public UpdateSettingsValidator()
    {
        RuleFor(request => request.NoteView).IsInEnum().WithName("Вид записки");
    }
}

/// <summary>Свои настройки работы. В журнал не пишутся: это личное удобство, а не изменение данных.</summary>
public sealed class UpdateSettingsHandler(IAppDbContext db, ICurrentUser currentUser) : ICommandHandler<UpdateSettingsRequest, UserResponse, Unauthorized>
{
    public async Task<Result<UserResponse, Unauthorized>> Handle(UpdateSettingsRequest command, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == currentUser.Id && candidate.IsActive, cancellationToken);

        if (user is null)
        {
            return new Unauthorized("Учётная запись недоступна. Войдите снова.");
        }

        user.NoteView = command.NoteView;
        user.AutoSave = command.AutoSave;
        await db.SaveChangesAsync(cancellationToken);

        return UserResponse.From(user);
    }
}

internal sealed class UpdateSettingsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder api) => api
        .MapPut("/profile/settings", (UpdateSettingsRequest request, UpdateSettingsHandler handler, CancellationToken cancellationToken) =>
            handler.Handle(request, cancellationToken).ToHttp())
        .Validate<UpdateSettingsRequest>()
        .RequireAuthorization()
        .WithTags("Сессия")
        .WithSummary("Свои настройки: вид записки и автосохранение");
}
