using Hangfire;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;
using SenderWorker = TgPoster.Worker.Domain.UseCases.SenderMessageWorker.SenderMessageWorker;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed class PostActionsBotModule(
	IBotInboxStorage storage,
	PendingBotPostStore pendingStore,
	InboxBotModule inboxModule,
	IBackgroundJobClient backgroundJobClient,
	BotUiClient ui,
	TimeProvider timeProvider
) : IBotCallbackModule
{
	public string RoutePrefix => BotNavigation.PostRoute;

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		switch (ctx.Data.Action)
		{
			case "sel":
			{
				await HandleSelectScheduleAsync(ctx, ct);
				return;
			}
			case "can":
			{
				var pendingId = ctx.Data.Arg(0);
				if (!string.IsNullOrEmpty(pendingId))
				{
					pendingStore.TryTake(ctx.Bot.BotId, ctx.ChatId, pendingId, out _);
				}

				await ui.EditHtmlAsync(
					ctx.BotClient,
					ctx.ChatId,
					ctx.MessageId,
					"❌ Добавление поста отменено.",
					ct: ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Отменено", ct: ct);
				return;
			}
			case "del" when ctx.Data.TryGetGuidArg(0, out var messageId):
			{
				if (!ctx.Actor.IsOwner)
				{
					var details = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
					if (details is null)
					{
						await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост уже отправлен или удалён", true, ct);
						return;
					}

					if (!ctx.Actor.HasSchedulePermission(details.ScheduleId, p => p.CanDeletePosts))
					{
						await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для удаления поста", true, ct);
						return;
					}
				}

				var deleted = await storage.DeletePendingMessageAsync(ctx.Bot.BotId, messageId, ct);
				if (deleted)
				{
					await ui.EditHtmlAsync(
						ctx.BotClient,
						ctx.ChatId,
						ctx.MessageId,
						"🗑 Пост удалён из очереди.",
						ct: ct);
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост удалён", ct: ct);
				}
				else
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост уже отправлен или удалён", true, ct);
				}

				return;
			}
			case "now" when ctx.Data.TryGetGuidArg(0, out var immediateMessageId):
			{
				if (!ctx.Actor.IsOwner)
				{
					var details = await storage.GetPostDetailsAsync(ctx.Bot.BotId, immediateMessageId, ct);
					if (details is null)
					{
						await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост уже отправлен или удалён", true, ct);
						return;
					}

					if (!ctx.Actor.HasSchedulePermission(details.ScheduleId, p => p.CanPublishNow))
					{
						await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для немедленной публикации", true, ct);
						return;
					}
				}

				var prepared = await storage.PrepareMessageForImmediateSendAsync(
					ctx.Bot.BotId,
					immediateMessageId,
					timeProvider.GetUtcNow().AddSeconds(-1),
					ct);
				if (prepared)
				{
					backgroundJobClient.Enqueue<SenderWorker>(w => w.SendMessageAsync(immediateMessageId));
					await ui.EditHtmlAsync(
						ctx.BotClient,
						ctx.ChatId,
						ctx.MessageId,
						"⚡ Пост отправляется в канал…",
						ct: ct);
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост отправляется", ct: ct);
				}
				else
				{
					await ui.AnswerCallbackAsync(
						ctx.BotClient,
						ctx.Callback.Id,
						"Пост уже отправлен, удалён или расписание на паузе",
						true,
						ct);
				}

				return;
			}
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Некорректная кнопка", true, ct);
				return;
		}
	}

	private async Task HandleSelectScheduleAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		var pendingId = ctx.Data.Arg(0);
		if (string.IsNullOrEmpty(pendingId) || !ctx.Data.TryGetGuidArg(1, out var scheduleId))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		var perms = ctx.Actor.GetSchedulePermissions(scheduleId);
		if (perms is null || !perms.CanAddPosts)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для добавления в этот канал", true, ct);
			return;
		}

		if (!pendingStore.TryTake(ctx.Bot.BotId, ctx.ChatId, pendingId, out var post) || post is null)
		{
			await ui.EditHtmlAsync(
				ctx.BotClient,
				ctx.ChatId,
				ctx.MessageId,
				"⚠️ Пост устарел или уже обработан. Перешлите его ещё раз.",
				ct: ct);
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост устарел", true, ct);
			return;
		}

		var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);
		var result = await inboxModule.SavePostToScheduleAsync(
			ctx.Bot.BotId,
			scheduleId,
			post.RawText,
			post.Entities,
			post.Media,
			settings,
			ct,
			isVerified: !perms.RequireModeration);

		var (text, markup) = InboxBotModule.FormatSaveResultMessage(result, settings, perms);
		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);

		var alert = result.Status == SavePostStatus.Success
			? result.IsAwaitingModeration ? "Отправлено на модерацию" : "Пост добавлен"
			: "Не удалось добавить пост";
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, alert, result.Status != SavePostStatus.Success, ct);
	}
}
