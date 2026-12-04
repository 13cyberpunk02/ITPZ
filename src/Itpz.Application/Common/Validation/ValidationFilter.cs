using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Results;

namespace Itpz.Application.Common.Validation;

/// <summary>Проверяет аргумент endpoint'а валидатором FluentValidation до вызова обработчика.</summary>
internal sealed class ValidationFilter<T>(IValidator<T> validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (context.Arguments.OfType<T>().FirstOrDefault() is not { } argument)
        {
            return await next(context);
        }

        var result = await validator.ValidateAsync(argument, context.HttpContext.RequestAborted);

        if (result.IsValid)
        {
            return await next(context);
        }

        var errors = result.Errors
            .GroupBy(failure => ResultHttp.FieldName(failure.PropertyName))
            .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorMessage).Distinct().ToArray());

        return ResultHttp.Validation(new ValidationFailed("Проверьте введённые данные", errors));
    }
}

public static class ValidationFilterExtensions
{
    /// <summary>Проверить тело запроса типа <typeparamref name="T"/> перед обработчиком (400 с ошибками полей).</summary>
    public static RouteHandlerBuilder Validate<T>(this RouteHandlerBuilder builder) =>
        builder.AddEndpointFilter<ValidationFilter<T>>();
}
