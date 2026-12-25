using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed class ScheduleSignatureBotModule(
	IBotInboxStorage storage,
	BotConversationStateStore stateStore,
	BotUiClient ui
) : IBotCallbackModule, IBotInputHandler
{
	private const int MaxSignatureLength = 1024;

	public string RoutePrefix => BotNavigation.SignatureRoute;
	public string InputKey => "sg:text";

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		if (!ctx.Data.TryGetGuidArg(0, out var scheduleId))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		if (!ctx.Actor.CanViewSchedule(scheduleId))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет доступа к этому каналу", true, ct);
			return;
		}

		if (ctx.Data.Action != "open"
		    && !ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageChannelSettings))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для настройки подписи", true, ct);
			return;
		}

		switch (ctx.Data.Action)
		{
			case "open":
				await ShowSignatureMenuAsync(ctx, scheduleId, toast: null, ct);
				return;
			case "tgl":
				await HandleToggleSignatureAsync(ctx, scheduleId, ct);
				return;
			case "edit":
				await StartSignatureEditAsync(ctx, scheduleId, ct);
				return;
			case "clr_ask":
				await ShowClearConfirmAsync(ctx, scheduleId, ct);
				return;
			case "clr_ok":
				await HandleClearSignatureAsync(ctx, scheduleId, ct);
				return;
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	public async Task HandleInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.ScheduleId is not { } scheduleId)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageChannelSettings))
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			if (ctx.State.PromptMessageId is { } deniedPromptId)
			{
				await ui.ClearMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, deniedPromptId, ct);
			}

			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⛔️ Недостаточно прав для настройки подписи.", ct: ct);
			return;
		}

		var formatted = TelegramMessageTextFormatter.Format(ctx.Message.Text, ctx.Message.Entities, BotInboxSettingsDto.Default);
		if (string.IsNullOrWhiteSpace(formatted))
		{
			await RePromptValidationErrorAsync(ctx, "⚠️ Подпись не может быть пустой. Отправьте текст или нажмите «Отмена».", ct);
			return;
		}

		if (formatted.Length > MaxSignatureLength)
		{
			await RePromptValidationErrorAsync(
				ctx,
				$"⚠️ Слишком длинная подпись ({formatted.Length} символов с разметкой, максимум {MaxSignatureLength}). Сократите текст:",
				ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		if (ctx.State.PromptMessageId is { } promptId)
		{
			await ui.ClearMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, promptId, ct);
		}

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⚠️ Расписание не найдено.", ct: ct);
			return;
		}

		await storage.UpdateScheduleSignatureAsync(ctx.Bot.BotId, scheduleId, formatted, true, ct);

		var keyboard = new InlineKeyboardMarkup([
			[
				InlineKeyboardButton.WithCallbackData("✍️ К подписи", BotNavigation.SignatureOpen(scheduleId)),
				InlineKeyboardButton.WithCallbackData("📢 К каналу", BotNavigation.ChannelOpen(scheduleId))
			]
		]);

		await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.Message.Chat.Id,
			$"✅ Подпись для <b>{BotUiClient.Html(details.Name)}</b> сохранена и включена.",
			keyboard,
			ct: ct);
	}

	private async Task ShowSignatureMenuAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? toast,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var canManage = ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageChannelSettings);
		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			BuildSignatureMenuText(details),
			BuildSignatureMenuKeyboard(details, canManage),
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task HandleToggleSignatureAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var nextEnabled = !details.SignatureEnabled;
		if (nextEnabled && string.IsNullOrWhiteSpace(details.SignatureFooter))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Сначала задайте текст подписи", true, ct);
			return;
		}

		await storage.UpdateScheduleSignatureAsync(ctx.Bot.BotId, scheduleId, details.SignatureFooter, nextEnabled, ct);
		var updated = details with { SignatureEnabled = nextEnabled };

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			BuildSignatureMenuText(updated),
			BuildSignatureMenuKeyboard(updated),
			ct);
		await ui.AnswerCallbackAsync(
			ctx.BotClient,
			ctx.Callback.Id,
			nextEnabled ? "Подпись включена" : "Подпись выключена",
			ct: ct);
	}

	private async Task StartSignatureEditAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			$"✍️ Отправьте новый текст подписи для <b>{BotUiClient.Html(details.Name)}</b> (до {MaxSignatureLength} символов, поддерживается форматирование Telegram):",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			InputKey,
			scheduleId,
			prompt.MessageId,
			BotNavigation.SignatureOpen(scheduleId));

		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task ShowClearConfirmAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		var keyboard = BotNavigation.BuildConfirmKeyboard(
			BotCallbackCodec.Build(BotNavigation.SignatureRoute, "clr_ok", encodedId),
			BotNavigation.SignatureOpen(scheduleId),
			"🗑 Да, очистить",
			"⬅️ Отмена");

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			$"⚠️ <b>Подтверждение</b>\n\nТочно очистить подпись канала для <b>{BotUiClient.Html(details.Name)}</b>?",
			keyboard,
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleClearSignatureAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await storage.UpdateScheduleSignatureAsync(ctx.Bot.BotId, scheduleId, null, false, ct);
		var updated = details with { SignatureFooter = null, SignatureEnabled = false };

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			BuildSignatureMenuText(updated),
			BuildSignatureMenuKeyboard(updated),
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Подпись очищена", ct: ct);
	}

	private async Task RePromptValidationErrorAsync(BotInputContext ctx, string htmlError, CancellationToken ct)
	{
		if (ctx.State.PromptMessageId is { } promptId)
		{
			await ui.ClearMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, promptId, ct);
		}

		var newPrompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.Message.Chat.Id,
			htmlError,
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.Message.Chat.Id,
			ctx.State.InputKey,
			ctx.State.ScheduleId,
			newPrompt.MessageId,
			ctx.State.ReturnCallbackData,
			ctx.State.Payload);
	}

	private static string BuildSignatureMenuText(BotScheduleDetails details)
	{
		var stateLabel = details.SignatureEnabled ? "✅ включена" : "⬜️ выключена";
		var bodyHtml = string.IsNullOrWhiteSpace(details.SignatureFooter)
			? "<i>(не задана)</i>"
			: $"<blockquote><code>{BotUiClient.Html(details.SignatureFooter)}</code></blockquote>";

		return $"✍️ <b>Подпись канала — {BotUiClient.Html(details.Name)}</b>\n"
		       + $"Статус: {stateLabel}\n\n"
		       + $"Текст (HTML):\n{bodyHtml}";
	}

	private static InlineKeyboardMarkup BuildSignatureMenuKeyboard(BotScheduleDetails details, bool canManage = true)
	{
		var encodedId = BotCallbackCodec.EncodeGuid(details.Id);
		var toggleText = details.SignatureEnabled ? "⬜️ Выключить подпись" : "✅ Включить подпись";

		List<InlineKeyboardButton[]> rows = [];
		if (canManage)
		{
			rows.Add([InlineKeyboardButton.WithCallbackData(toggleText, BotCallbackCodec.Build(BotNavigation.SignatureRoute, "tgl", encodedId))]);
			rows.Add([InlineKeyboardButton.WithCallbackData("✏️ Изменить текст", BotCallbackCodec.Build(BotNavigation.SignatureRoute, "edit", encodedId))]);

			if (!string.IsNullOrWhiteSpace(details.SignatureFooter))
			{
				rows.Add([
					InlineKeyboardButton.WithCallbackData(
						"🗑 Очистить подпись",
						BotCallbackCodec.Build(BotNavigation.SignatureRoute, "clr_ask", encodedId))
				]);
			}
		}

		rows.Add(BotNavigation.NavRow("⬅️ Канал", BotNavigation.ChannelOpen(details.Id)));
		return new InlineKeyboardMarkup(rows);
	}
}
