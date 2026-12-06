using MediatR;

namespace TgPoster.API.Domain.UseCases.Discover.GetClassificationBalance;

/// <summary>
/// Получить последний снимок баланса и расхода ключа OpenRouter классификатора
/// </summary>
public sealed record GetClassificationBalanceQuery : IRequest<ClassifierBalanceResponse>;
