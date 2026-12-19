using MediatR;

namespace TgPoster.API.Domain.UseCases.Repost.GetRepostPromoFile;

public sealed record RepostPromoFileContent(Stream Stream, string ContentType, string FileName);

public sealed record GetRepostPromoFileQuery(Guid FileId, string? Token) : IRequest<RepostPromoFileContent>;
