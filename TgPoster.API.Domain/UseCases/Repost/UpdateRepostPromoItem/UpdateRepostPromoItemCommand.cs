using MediatR;

namespace TgPoster.API.Domain.UseCases.Repost.UpdateRepostPromoItem;

public sealed record UpdateRepostPromoItemCommand(
	Guid Id,
	bool IsActive,
	List<string> CaptionVariants,
	bool ResetRepeatHistory = false) : IRequest;
