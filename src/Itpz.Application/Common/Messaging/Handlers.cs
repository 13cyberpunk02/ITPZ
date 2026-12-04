using Itpz.Application.Common.Results;

namespace Itpz.Application.Common.Messaging;

/// <summary>Обработчик команды - операции, которая меняет данные.</summary>
public interface ICommandHandler<in TCommand, TResponse, TError>
    where TResponse : notnull
    where TError : Error
{
    Task<Result<TResponse, TError>> Handle(TCommand command, CancellationToken cancellationToken);
}

/// <summary>Обработчик запроса - операции, которая только читает данные.</summary>
public interface IQueryHandler<in TQuery, TResponse, TError>
    where TResponse : notnull
    where TError : Error
{
    Task<Result<TResponse, TError>> Handle(TQuery query, CancellationToken cancellationToken);
}
