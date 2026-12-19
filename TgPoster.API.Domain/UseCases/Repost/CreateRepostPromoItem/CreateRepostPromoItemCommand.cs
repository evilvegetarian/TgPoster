using MediatR;
using Microsoft.AspNetCore.Http;
using TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;

namespace TgPoster.API.Domain.UseCases.Repost.CreateRepostPromoItem;

public sealed record CreateRepostPromoItemCommand(
	Guid RepostSettingsId,
	List<string> CaptionVariants,
	List<IFormFile> Files) : IRequest<RepostPromoItemDto>;
