using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Conflict = Itpz.Application.Common.Results.Conflict;
using NotFound = Itpz.Application.Common.Results.NotFound;
using Itpz.Application.Common.Http;
using Itpz.Application.Common.Results;

namespace Itpz.Tests.Results;

public sealed class ResultHttpTests
{
    /// <summary>Каждый тип ошибки должен иметь свой HTTP-код: забытый тип дал бы 500.</summary>
    [Fact]
    public void Every_error_type_has_http_status()
    {
        var errorTypes = typeof(Error).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(Error)) && !type.IsAbstract).ToList();

        Assert.NotEmpty(errorTypes);

        foreach (var type in errorTypes)
        {
            var error = (Error)Activator.CreateInstance(type, "тест")!;
            var (status, title) = ResultHttp.Describe(error);

            Assert.True(status is >= 400 and < 500, $"{type.Name} → {status}");
            Assert.False(string.IsNullOrWhiteSpace(title));
        }
    }

    [Fact]
    public void Value_maps_to_200_and_success_to_204()
    {
        Result<string, NotFound> found = "проект";
        Result<Success, NotFound> done = Result.Success;

        Assert.Equal("проект", Assert.IsType<Ok<string>>(found.ToHttp().Value).Value);
        Assert.IsType<NoContent>(done.ToHttp().Value);
    }

    [Fact]
    public void Errors_map_to_problem_details()
    {
        Result<string, Error> missing = new NotFound("Проект не найден");
        Result<string, Error> conflict = new Conflict("Логин занят");

        var notFound = Assert.IsType<ProblemHttpResult>(missing.ToHttp().Value);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        Assert.Equal("Проект не найден", notFound.ProblemDetails.Detail);
        Assert.Equal(StatusCodes.Status409Conflict, Assert.IsType<ProblemHttpResult>(conflict.ToHttp().Value).StatusCode);
    }

    [Fact]
    public void Validation_failure_maps_to_400_with_fields()
    {
        Result<string, NotFound> invalid = ValidationFailed.For("currentPassword", "Текущий пароль указан неверно");

        var problem = Assert.IsType<ValidationProblem>(invalid.ToHttp().Value);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal(["Текущий пароль указан неверно"], problem.ProblemDetails.Errors["currentPassword"]);
    }

    [Fact]
    public void Map_keeps_errors()
    {
        Result<int, NotFound> missing = new NotFound("нет");

        Assert.True(missing.Map(value => value.ToString()) is NotFound);
        Result<int, NotFound> found = 42;

        Assert.True(found.Map(value => value.ToString()) is "42");
    }
}
