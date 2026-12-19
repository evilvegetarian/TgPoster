using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Modules;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal sealed class BotInboxUpdateHandler(
	BotConversationStateStore stateStore,
	BotFeedMessageStore feedStore,
	BotUiClient ui,
	HomeBotModule homeModule,
	ChannelBotModule channelModule,
	RepostPoolBotModule repostPoolModule,
	InboxBotModule inboxModule,
	IEnumerable<IBotCallbackModule> callbackModules,
	IEnumerable<IBotInputHandler> inputHandlers,
	IEnumerable<IBotMediaInputHandler> mediaInputHandlers
)
{
	private readonly Dictionary<string, IBotCallbackModule> callbackMap =
		callbackModules.ToDictionary(m => m.RoutePrefix, StringComparer.Ordinal);

	private readonly Dictionary<string, IBotInputHandler> inputMap =
		inputHandlers.ToDictionary(h => h.InputKey, StringComparer.Ordinal);

	private readonly Dictionary<string, IBotMediaInputHandler> mediaInputMap =
		mediaInputHandlers.ToDictionary(h => h.InputKey, StringComparer.Ordinal);

	/// <summary>
	///     Обрабатывает входящее обновление Telegram-бота (сообщение или нажатие inline-кнопки)
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="update"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandleUpdateAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		Update update,
		CancellationToken ct
	)
	{
		if (update.CallbackQuery is { } callback)
		{
			await HandleCallbackAsync(botClient, bot, callback, ct);
			return;
		}

		if (update.Message is not { } message)
		{
			return;
		}

		if (message.Chat.Type != ChatType.Private || message.Chat.Id != bot.OwnerChatId)
		{
			return;
		}

		if (message.ForwardOrigin is null && TryParseMenuAction(message.Text, out var action))
		{
			await HandleMenuActionAsync(botClient, bot, message.Chat.Id, action, ct);
			return;
		}

		if (stateStore.TryGet(bot.BotId, message.Chat.Id, out var inputState) && inputState is not null)
		{
			if (mediaInputMap.TryGetValue(inputState.InputKey, out var mediaHandler))
			{
				await mediaHandler.HandleMediaInputAsync(
					new BotMediaInputContext(botClient, bot, [message], inputState),
					ct);
				return;
			}

			if (message.ForwardOrigin is not null || string.IsNullOrWhiteSpace(message.Text))
			{
				await SendAwaitingInputHintAsync(botClient, bot, message.Chat.Id, inputState, ct);
				return;
			}

			if (inputMap.TryGetValue(inputState.InputKey, out var inputHandler))
			{
				await inputHandler.HandleInputAsync(new BotInputContext(botClient, bot, message, inputState), ct);
			}
			else
			{
				stateStore.Clear(bot.BotId, message.Chat.Id);
			}

			return;
		}

		await inboxModule.HandlePostGroupAsync(botClient, bot, [message], ct);
	}

	/// <summary>
	///     Обрабатывает собранный медиа-альбом от владельца бота
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="messages"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandlePostGroupAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		IReadOnlyList<Message> messages,
		CancellationToken ct
	)
	{
		if (messages.Count == 0)
		{
			return;
		}

		var firstMessage = messages.OrderBy(m => m.MessageId).First();
		if (firstMessage.Chat.Type != ChatType.Private || firstMessage.Chat.Id != bot.OwnerChatId)
		{
			return;
		}

		if (stateStore.TryGet(bot.BotId, firstMessage.Chat.Id, out var inputState) && inputState is not null)
		{
			if (mediaInputMap.TryGetValue(inputState.InputKey, out var mediaHandler))
			{
				await mediaHandler.HandleMediaInputAsync(
					new BotMediaInputContext(botClient, bot, messages, inputState),
					ct);
				return;
			}

			await SendAwaitingInputHintAsync(botClient, bot, firstMessage.Chat.Id, inputState, ct);
			return;
		}

		await inboxModule.HandlePostGroupAsync(botClient, bot, messages, ct);
	}

	private async Task HandleMenuActionAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		MenuAction action,
		CancellationToken ct
	)
	{
		feedStore.Clear(bot.BotId, chatId);
		var hadActiveInput = stateStore.Clear(bot.BotId, chatId, out var cleared);
		if (cleared?.PromptMessageId is { } promptId)
		{
			await ui.ClearMarkupAsync(botClient, chatId, promptId, ct);
		}

		switch (action)
		{
			case MenuAction.Start:
				await ui.SendHtmlAsync(
					botClient,
					chatId,
					"Панель управления готова 👇",
					BotNavigation.BuildMainReplyKeyboard(),
					ct: ct);
				await homeModule.SendHomeAsync(botClient, bot, chatId, ct);
				return;
			case MenuAction.Home:
				await homeModule.SendHomeAsync(botClient, bot, chatId, ct);
				return;
			case MenuAction.Channels:
				await channelModule.SendChannelsEntryAsync(botClient, bot, chatId, ct);
				return;
			case MenuAction.RepostPool:
				await repostPoolModule.SendCampaignsAsync(botClient, bot, chatId, ct);
				return;
			case MenuAction.Inbox:
				await inboxModule.SendInboxAsync(botClient, bot, chatId, ct);
				return;
			case MenuAction.ScheduleTarget:
				await inboxModule.SendTargetSelectAsync(botClient, bot, chatId, ct);
				return;
			case MenuAction.Filters:
				await inboxModule.SendFiltersAsync(botClient, bot, chatId, ct);
				return;
			case MenuAction.Cancel:
				await ui.SendHtmlAsync(
					botClient,
					chatId,
					hadActiveInput ? "❌ Ввод отменён." : "Нет активного ввода.",
					BuildCancelResultKeyboard(cleared?.ReturnCallbackData),
					ct: ct);
				return;
		}
	}

	private async Task HandleCallbackAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		CallbackQuery callback,
		CancellationToken ct
	)
	{
		if (callback.Message is not { Chat: { Type: ChatType.Private } chat } || chat.Id != bot.OwnerChatId)
		{
			return;
		}

		if (!BotCallbackCodec.TryParse(callback.Data, out var data))
		{
			await ui.AnswerCallbackAsync(botClient, callback.Id, ct: ct);
			return;
		}

		if (data.Route == BotCallbackCodec.Noop)
		{
			await ui.AnswerCallbackAsync(botClient, callback.Id, ct: ct);
			return;
		}

		if (callback.Data == BotCallbackCodec.CancelInput)
		{
			stateStore.Clear(bot.BotId, chat.Id, out var cleared);
			await ui.EditHtmlAsync(
				botClient,
				chat.Id,
				callback.Message.MessageId,
				"❌ Ввод отменён.",
				BuildCancelResultKeyboard(cleared?.ReturnCallbackData),
				ct);
			await ui.AnswerCallbackAsync(botClient, callback.Id, "Отменено", ct: ct);
			return;
		}

		if (stateStore.Clear(bot.BotId, chat.Id, out var staleInput)
		    && staleInput?.PromptMessageId is { } stalePromptId)
		{
			await ui.ClearMarkupAsync(botClient, chat.Id, stalePromptId, ct);
		}

		if (!callbackMap.TryGetValue(data.Route, out var module))
		{
			await ui.AnswerCallbackAsync(botClient, callback.Id, "Кнопка устарела", true, ct);
			return;
		}

		if (data.Route != BotNavigation.PostsRoute
		    && feedStore.TryTake(bot.BotId, chat.Id, out var staleFeed)
		    && staleFeed is not null)
		{
			var idsToDelete = staleFeed.GetAllMessageIds().Where(id => id != callback.Message.MessageId);
			await ui.TryDeleteMessagesAsync(botClient, chat.Id, idsToDelete, ct);
		}

		var ctx = new BotCallbackContext(botClient, bot, callback, chat.Id, callback.Message.MessageId, data);
		await module.HandleCallbackAsync(ctx, ct);
	}

	private async Task SendAwaitingInputHintAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		BotConversationState currentState,
		CancellationToken ct
	)
	{
		if (currentState.PromptMessageId is { } oldPromptId)
		{
			await ui.ClearMarkupAsync(botClient, chatId, oldPromptId, ct);
		}

		var newPrompt = await ui.SendHtmlAsync(
			botClient,
			chatId,
			"Сейчас ожидается текстовый ввод. Отправьте текст или нажмите «Отмена».",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		stateStore.Set(
			bot.BotId,
			chatId,
			currentState.InputKey,
			currentState.ScheduleId,
			newPrompt.MessageId,
			currentState.ReturnCallbackData,
			currentState.Payload);
	}

	private static InlineKeyboardMarkup? BuildCancelResultKeyboard(string? returnCallbackData)
	{
		if (string.IsNullOrWhiteSpace(returnCallbackData))
		{
			return new InlineKeyboardMarkup([BotNavigation.HomeRow()]);
		}

		return new InlineKeyboardMarkup([
			BotNavigation.NavRow("↩️ Вернуться", returnCallbackData)
		]);
	}

	private static bool TryParseMenuAction(string? text, out MenuAction action)
	{
		action = default;
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}

		var trimmed = text.Trim();
		if (trimmed == BotNavigation.HomeButtonText)
		{
			action = MenuAction.Home;
			return true;
		}

		if (trimmed == BotNavigation.ChannelsButtonText)
		{
			action = MenuAction.Channels;
			return true;
		}

		if (trimmed == BotNavigation.RepostPoolButtonText)
		{
			action = MenuAction.RepostPool;
			return true;
		}

		if (trimmed == BotNavigation.InboxButtonText)
		{
			action = MenuAction.Inbox;
			return true;
		}

		if (!trimmed.StartsWith('/'))
		{
			return false;
		}

		var firstToken = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries)[0];
		var atIndex = firstToken.IndexOf('@');
		var command = (atIndex >= 0 ? firstToken[..atIndex] : firstToken).ToLowerInvariant();

		switch (command)
		{
			case "/start":
				action = MenuAction.Start;
				return true;
			case "/menu":
				action = MenuAction.Home;
				return true;
			case "/channels":
			case "/manage":
				action = MenuAction.Channels;
				return true;
			case "/pool":
			case "/repost":
				action = MenuAction.RepostPool;
				return true;
			case "/inbox":
				action = MenuAction.Inbox;
				return true;
			case "/schedule":
				action = MenuAction.ScheduleTarget;
				return true;
			case "/settings":
				action = MenuAction.Filters;
				return true;
			case "/cancel":
				action = MenuAction.Cancel;
				return true;
			default:
				return false;
		}
	}

	private enum MenuAction
	{
		Start,
		Home,
		Channels,
		RepostPool,
		Inbox,
		ScheduleTarget,
		Filters,
		Cancel
	}
}
