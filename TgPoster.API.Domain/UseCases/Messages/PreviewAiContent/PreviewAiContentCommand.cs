using MediatR;
using Microsoft.AspNetCore.Http;
using TgPoster.API.Domain.UseCases.Messages.GenerateAiContent;

namespace TgPoster.API.Domain.UseCases.Messages.PreviewAiContent;

public sealed record PreviewAiContentCommand(
	Guid ScheduleId,
	string? TextMessage,
	string? Topic,
	Guid? MessageId,
	IReadOnlyList<Guid> ExistingFileIds,
	IReadOnlyList<IFormFile> Files
) : IRequest<GenerateAiContentResponse>;
