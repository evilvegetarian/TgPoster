using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.Repost.AddRepostDestination;

/// <summary>
/// Информация о настройках репоста для добавления целевого канала: сессия и общие настройки, копируемые на новый канал
/// </summary>
/// <param name="TelegramSessionId"></param>
/// <param name="DefaultDelayMinSeconds"></param>
/// <param name="DefaultDelayMaxSeconds"></param>
/// <param name="DefaultRepostEveryNth"></param>
/// <param name="DefaultSkipProbability"></param>
/// <param name="DefaultMaxRepostsPerDay"></param>
/// <param name="DefaultDropAuthor"></param>
/// <param name="DefaultDropMediaCaptions"></param>
/// <param name="DefaultRemoveSignature"></param>
/// <param name="DefaultRemoveLinks"></param>
/// <param name="DefaultSourceModeOverride"></param>
public sealed record RepostSettingsInfo(
	Guid TelegramSessionId,
	int DefaultDelayMinSeconds,
	int DefaultDelayMaxSeconds,
	int DefaultRepostEveryNth,
	int DefaultSkipProbability,
	int? DefaultMaxRepostsPerDay,
	bool DefaultDropAuthor,
	bool DefaultDropMediaCaptions,
	bool DefaultRemoveSignature = false,
	bool DefaultRemoveLinks = false,
	RepostSourceMode? DefaultSourceModeOverride = null);
