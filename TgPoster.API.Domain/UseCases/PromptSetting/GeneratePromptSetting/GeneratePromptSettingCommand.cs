using MediatR;
using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.PromptSetting.GeneratePromptSetting;

public sealed record GeneratePromptSettingCommand(
	Guid ScheduleId,
	Guid? OpenRouterSettingId,
	PromptGenerationSource Source,
	string? Topic,
	string? Channel,
	Guid? TelegramSessionId,
	int SampleCount
) : IRequest<GeneratePromptSettingResponse>;
