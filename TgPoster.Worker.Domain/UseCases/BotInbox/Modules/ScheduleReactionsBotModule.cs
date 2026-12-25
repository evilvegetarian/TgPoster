using System.Globalization;
using System.Text;
using Shared.Enums;
using Shared.Utilities;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed class ScheduleReactionsBotModule(
	IBotInboxStorage storage,
	BotUiClient ui
) : IBotCallbackModule
{
	private const int PickerPageSize = 16;
	private const int PickerRowSize = 4;

	public string RoutePrefix => BotNavigation.ReactionsRoute;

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
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для настройки реакций", true, ct);
			return;
		}

		switch (ctx.Data.Action)
		{
			case "open":
				await ShowMenuAsync(ctx, scheduleId, toast: null, ct);
				return;
			case "mode":
				await HandleModeAsync(ctx, scheduleId, ctx.Data.Arg(1), ct);
				return;
			case "pick":
			{
				var page = ctx.Data.TryGetIntArg(1, out var p) ? p : 0;
				await ShowPickerAsync(ctx, scheduleId, page, toast: null, ct);
				return;
			}
			case "tog":
			{
				if (!ctx.Data.TryGetIntArg(1, out var emojiIdx))
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Некорректная реакция", true, ct);
					return;
				}

				var page = ctx.Data.TryGetIntArg(2, out var p) ? p : 0;
				await HandleToggleEmojiAsync(ctx, scheduleId, emojiIdx, page, ct);
				return;
			}
			case "clr":
				await HandleClearAsync(ctx, scheduleId, ct);
				return;
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	private async Task ShowMenuAsync(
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

		await RenderMenuAsync(ctx, details, toast, ct);
	}

	private async Task HandleModeAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? modeCode,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		ScheduleReactionMode? targetMode = modeCode switch
		{
			"off" => ScheduleReactionMode.Off,
			"sel" => ScheduleReactionMode.Selected,
			"rnd" => ScheduleReactionMode.Random,
			_ => null
		};

		if (targetMode is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Неизвестный режим", true, ct);
			return;
		}

		var emojis = details.ReactionEmojis?.ToArray() ?? [];
		if (targetMode == ScheduleReactionMode.Selected && emojis.Length == 0)
		{
			await ShowPickerAsync(ctx, scheduleId, page: 0, toast: "Выберите хотя бы одну реакцию", ct);
			return;
		}

		await storage.UpdateScheduleReactionsAsync(ctx.Bot.BotId, scheduleId, targetMode.Value, emojis, ct);
		var updated = details with { ReactionMode = targetMode.Value, ReactionEmojis = emojis };
		var toast = targetMode.Value switch
		{
			ScheduleReactionMode.Off => "Авто-реакции выключены",
			ScheduleReactionMode.Selected => "Режим: из выбранных",
			ScheduleReactionMode.Random => "Режим: случайная из всех",
			_ => null
		};

		await RenderMenuAsync(ctx, updated, toast, ct);
	}

	private async Task ShowPickerAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		int page,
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

		await RenderPickerAsync(ctx, details, page, toast, ct);
	}

	private async Task HandleToggleEmojiAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		int emojiIdx,
		int page,
		CancellationToken ct
	)
	{
		if (emojiIdx < 0 || emojiIdx >= TelegramReactionCatalog.All.Count)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Неизвестная реакция", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var emoji = TelegramReactionCatalog.All[emojiIdx];
		List<string> nextEmojis = details.ReactionEmojis is { Count: > 0 }
			? [.. details.ReactionEmojis]
			: [];

		bool added;
		if (nextEmojis.Contains(emoji, StringComparer.Ordinal))
		{
			nextEmojis.RemoveAll(x => string.Equals(x, emoji, StringComparison.Ordinal));
			added = false;
		}
		else
		{
			nextEmojis.Add(emoji);
			added = true;
		}

		var nextMode = details.ReactionMode;
		if (added && nextMode == ScheduleReactionMode.Off)
		{
			nextMode = ScheduleReactionMode.Selected;
		}
		else if (!added && nextEmojis.Count == 0 && nextMode == ScheduleReactionMode.Selected)
		{
			nextMode = ScheduleReactionMode.Off;
		}

		string[] savedEmojis = [.. nextEmojis];
		await storage.UpdateScheduleReactionsAsync(ctx.Bot.BotId, scheduleId, nextMode, savedEmojis, ct);

		var updated = details with { ReactionMode = nextMode, ReactionEmojis = savedEmojis };
		var display = TelegramReactionCatalog.FormatForDisplay(emoji);
		var toast = added ? $"Добавлена {display}" : $"Убрана {display}";
		await RenderPickerAsync(ctx, updated, page, toast, ct);
	}

	private async Task HandleClearAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var nextMode = details.ReactionMode == ScheduleReactionMode.Selected
			? ScheduleReactionMode.Off
			: details.ReactionMode;

		await storage.UpdateScheduleReactionsAsync(ctx.Bot.BotId, scheduleId, nextMode, [], ct);
		var updated = details with { ReactionMode = nextMode, ReactionEmojis = [] };
		await RenderMenuAsync(ctx, updated, "Список реакций очищен", ct);
	}

	private async Task RenderMenuAsync(
		BotCallbackContext ctx,
		BotScheduleDetails details,
		string? toast,
		CancellationToken ct
	)
	{
		var canManage = ctx.Actor.HasSchedulePermission(details.Id, p => p.CanManageChannelSettings);
		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			BuildMenuText(details),
			BuildMenuKeyboard(details, canManage),
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task RenderPickerAsync(
		BotCallbackContext ctx,
		BotScheduleDetails details,
		int page,
		string? toast,
		CancellationToken ct
	)
	{
		var totalPages = (TelegramReactionCatalog.All.Count + PickerPageSize - 1) / PickerPageSize;
		var currentPage = Math.Clamp(page, 0, totalPages - 1);

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			BuildPickerText(details, currentPage, totalPages),
			BuildPickerKeyboard(details, currentPage, totalPages),
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private static string BuildMenuText(BotScheduleDetails details)
	{
		var modeLabel = details.ReactionMode switch
		{
			ScheduleReactionMode.Off => "⬜️ выкл",
			ScheduleReactionMode.Selected => "🎯 из выбранных",
			ScheduleReactionMode.Random => "🎲 случайная из всех",
			_ => "⬜️ выкл"
		};

		var emojis = details.ReactionEmojis ?? [];
		var selectedText = emojis.Count == 0
			? "<i>(не выбраны)</i>"
			: string.Join(' ', emojis.Select(TelegramReactionCatalog.FormatForDisplay));

		var sb = new StringBuilder();
		sb.Append("👍 <b>Реакции на посты — ")
			.Append(BotUiClient.Html(details.Name))
			.AppendLine("</b>");
		sb.Append("Режим: ").AppendLine(modeLabel);
		sb.Append("Выбранные: ").AppendLine(selectedText);
		sb.AppendLine();
		sb.Append("<i>Telegram разрешает боту ставить до 1 реакции на пост. Если выбрано несколько — берётся случайная из списка.</i>");
		return sb.ToString();
	}

	private static InlineKeyboardMarkup BuildMenuKeyboard(BotScheduleDetails details, bool canManage = true)
	{
		var encodedId = BotCallbackCodec.EncodeGuid(details.Id);
		var emojis = details.ReactionEmojis ?? [];

		string ModeLabel(ScheduleReactionMode mode, string label) =>
			details.ReactionMode == mode ? $"✅ {label}" : label;

		List<InlineKeyboardButton[]> rows = [];
		if (canManage)
		{
			rows.Add([
				InlineKeyboardButton.WithCallbackData(
					ModeLabel(ScheduleReactionMode.Off, "Выкл"),
					BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "mode", encodedId, "off")),
				InlineKeyboardButton.WithCallbackData(
					ModeLabel(ScheduleReactionMode.Selected, "Выбранные"),
					BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "mode", encodedId, "sel")),
				InlineKeyboardButton.WithCallbackData(
					ModeLabel(ScheduleReactionMode.Random, "Случайная"),
					BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "mode", encodedId, "rnd"))
			]);
			rows.Add([
				InlineKeyboardButton.WithCallbackData(
					$"😊 Выбрать реакции ({emojis.Count})",
					BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "pick", encodedId, "0"))
			]);

			if (emojis.Count > 0)
			{
				rows.Add([
					InlineKeyboardButton.WithCallbackData(
						"🗑 Очистить выбранные",
						BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "clr", encodedId))
				]);
			}
		}

		rows.Add(BotNavigation.NavRow("⬅️ Канал", BotNavigation.ChannelOpen(details.Id)));
		return new InlineKeyboardMarkup(rows);
	}

	private static string BuildPickerText(BotScheduleDetails details, int page, int totalPages)
	{
		var section = page == 0 ? "Популярные" : "Все стандартные реакции";
		var emojis = details.ReactionEmojis ?? [];
		var selectedText = emojis.Count == 0
			? "<i>(пока ничего)</i>"
			: string.Join(' ', emojis.Select(TelegramReactionCatalog.FormatForDisplay));

		return $"😊 <b>Выбор реакций — {BotUiClient.Html(details.Name)}</b>\n"
		       + $"Раздел: {section} ({page + 1}/{totalPages})\n"
		       + $"Выбрано ({emojis.Count}): {selectedText}\n\n"
		       + "Нажимайте на эмодзи, чтобы добавить или убрать:";
	}

	private static InlineKeyboardMarkup BuildPickerKeyboard(BotScheduleDetails details, int page, int totalPages)
	{
		var encodedId = BotCallbackCodec.EncodeGuid(details.Id);
		var selected = new HashSet<string>(details.ReactionEmojis ?? [], StringComparer.Ordinal);
		var pageStr = page.ToString(CultureInfo.InvariantCulture);

		var start = page * PickerPageSize;
		var end = Math.Min(start + PickerPageSize, TelegramReactionCatalog.All.Count);

		List<InlineKeyboardButton[]> rows = [];
		List<InlineKeyboardButton> currentRow = [];
		for (var i = start; i < end; i++)
		{
			var canonical = TelegramReactionCatalog.All[i];
			var display = TelegramReactionCatalog.FormatForDisplay(canonical);
			var label = selected.Contains(canonical) ? $"✓ {display}" : display;
			currentRow.Add(InlineKeyboardButton.WithCallbackData(
				label,
				BotCallbackCodec.Build(
					BotNavigation.ReactionsRoute,
					"tog",
					encodedId,
					i.ToString(CultureInfo.InvariantCulture),
					pageStr)));

			if (currentRow.Count == PickerRowSize)
			{
				rows.Add([.. currentRow]);
				currentRow.Clear();
			}
		}

		if (currentRow.Count > 0)
		{
			rows.Add([.. currentRow]);
		}

		if (totalPages > 1)
		{
			List<InlineKeyboardButton> pager = [];
			if (page > 0)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData(
					"◀️",
					BotCallbackCodec.Build(
						BotNavigation.ReactionsRoute,
						"pick",
						encodedId,
						(page - 1).ToString(CultureInfo.InvariantCulture))));
			}

			pager.Add(InlineKeyboardButton.WithCallbackData($"{page + 1}/{totalPages}", BotCallbackCodec.Noop));

			if (page < totalPages - 1)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData(
					"▶️",
					BotCallbackCodec.Build(
						BotNavigation.ReactionsRoute,
						"pick",
						encodedId,
						(page + 1).ToString(CultureInfo.InvariantCulture))));
			}

			rows.Add([.. pager]);
		}

		rows.Add([
			InlineKeyboardButton.WithCallbackData("⬅️ Назад", BotNavigation.ReactionsOpen(details.Id)),
			InlineKeyboardButton.WithCallbackData("📢 Канал", BotNavigation.ChannelOpen(details.Id))
		]);

		return new InlineKeyboardMarkup(rows);
	}
}
