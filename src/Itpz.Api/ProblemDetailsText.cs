using Microsoft.AspNetCore.Http;

namespace Itpz.Api;

/// <summary>
/// Ответы об ошибках, которые формирует сам ASP.NET (повреждённый JSON, 404 маршрута, 500),
/// приводятся к тому же понятному русскому виду, что и ошибки обработчиков.
/// </summary>
internal static class ProblemDetailsText
{
    private const string DefaultValidationTitle = "One or more validation errors occurred.";

    public static void Localize(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;

        if (problem is HttpValidationProblemDetails validation)
        {
            if (problem.Title == DefaultValidationTitle)
            {
                problem.Title = "Проверьте введённые данные";
            }

            // Ошибки разбора JSON: «$.lastName: The JSON value could not be converted…» → «lastName: Неверный формат значения».
            foreach (var key in validation.Errors.Keys.Where(key => key.StartsWith('$')).ToList())
            {
                var field = key.TrimStart('$', '.');
                validation.Errors.Remove(key);
                validation.Errors[field] = ["Неверный формат значения"];
            }

            return;
        }

        problem.Title = problem.Status switch
        {
            StatusCodes.Status400BadRequest => "Некорректный запрос",
            StatusCodes.Status401Unauthorized when problem.Title is null or "Unauthorized" => "Требуется вход",
            StatusCodes.Status403Forbidden when problem.Title is null or "Forbidden" => "Недостаточно прав",
            StatusCodes.Status404NotFound when problem.Title is null or "Not Found" => "Не найдено",
            StatusCodes.Status405MethodNotAllowed => "Метод не поддерживается",
            StatusCodes.Status429TooManyRequests => "Слишком много попыток. Подождите минуту и повторите.",
            >= 500 => "Внутренняя ошибка сервера. Попробуйте позже или обратитесь к администратору.",
            _ => problem.Title,
        };

        // Подробности исключения наружу не отдаются - они в логе (errors-*.log) по traceId.
        if (problem.Status >= 500)
        {
            problem.Detail = null;
        }
    }
}
