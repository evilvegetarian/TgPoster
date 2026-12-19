using MediatR;

namespace TgPoster.API.Domain.UseCases.Repost.DeleteRepostPromoItem;

public sealed record DeleteRepostPromoItemCommand(Guid Id) : IRequest;
