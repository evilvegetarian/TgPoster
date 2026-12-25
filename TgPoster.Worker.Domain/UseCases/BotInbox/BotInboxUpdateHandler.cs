using Shared.Telegram;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Modules;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal sealed class BotInboxUpdateHandler(
	IBotInboxStorage storage,
	BotConversationStateStore stateStore,
	BotFeedMessageStore feedStore,
	PendingBotPostStore pendingStore,
	BotUiClient ui,
	HomeBotModule homeModule,
	ChannelBotModule channelModule,
	RepostPoolBotModule repostPoolModule,
	InboxBotModule inboxModule,
	BotMembersModule membersModule,
	TimeProvider timeProvider,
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
	/// Обрабатывает входящее обновление Telegram-бота (сообщение или нажатие inline-кнопки)
	/// </summary>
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

		if (update.Message is not { } message || message.Chat.Type != ChatType.Private)
		{
			return;
		}

		if (message.ForwardOrigin is null
		    && BotInviteLinkHelper.TryExtractInviteToken(message.Text, out var inviteToken))
		{
			await HandleInviteStartAsync(botClient, bot, message, inviteToken, ct);
			return;
		}

		var auth = await ResolveActorAsync(bot, message.Chat.Id, message.From, ct);
		if (auth.Status == BotChatAuthStatus.Unauthorized)
		{
			ClearChatRuntimeState(bot.BotId, message.Chat.Id);
			return;
		}

		if (auth.Status == BotChatAuthStatus.SuspendedMember)
		{
			ClearChatRuntimeState(bot.BotId, message.Chat.Id);
			await ui.SendHtmlAsync(
				botClient,
				message.Chat.Id,
				"⛔️ Ваш доступ к боту приостановлен владельцем.",
				ct: ct);
			return;
		}

		var actor = auth.Actor!;

		if (message.ForwardOrigin is null && TryParseMenuAction(message.Text, out var action))
		{
			await HandleMenuActionAsync(botClient, bot, actor, message.Chat.Id, action, ct);
			return;
		}

		if (stateStore.TryGet(bot.BotId, message.Chat.Id, out var inputState) && inputState is not null)
		{
			if (mediaInputMap.TryGetValue(inputState.InputKey, out var mediaHandler))
			{
				await mediaHandler.HandleMediaInputAsync(
					new BotMediaInputContext(botClient, bot, actor, [message], inputState),
					ct);
				return;
			}

			var allowForwardForInput = string.Equals(
				inputState.InputKey,
				BotMembersModule.TelegramIdInputKey,
				StringComparison.Ordinal);

			if (!allowForwardForInput
			    && (message.ForwardOrigin is not null || string.IsNullOrWhiteSpace(message.Text)))
			{
				await SendAwaitingInputHintAsync(botClient, bot, message.Chat.Id, inputState, ct);
				return;
			}

			if (inputMap.TryGetValue(inputState.InputKey, out var inputHandler))
			{
				await inputHandler.HandleInputAsync(
					new BotInputContext(botClient, bot, actor, message, inputState),
					ct);
			}
			else
			{
				stateStore.Clear(bot.BotId, message.Chat.Id);
			}

			return;
		}

		await inboxModule.HandlePostGroupAsync(botClient, bot, actor, [message], ct);
	}

	/// <summary>
	/// Обрабатывает собранный медиа-альбом от владельца или участника бота
	/// </summary>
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
		if (firstMessage.Chat.Type != ChatType.Private)
		{
			return;
		}

		var auth = await ResolveActorAsync(bot, firstMessage.Chat.Id, firstMessage.From, ct);
		if (auth.Status == BotChatAuthStatus.Unauthorized)
		{
			ClearChatRuntimeState(bot.BotId, firstMessage.Chat.Id);
			return;
		}

		if (auth.Status == BotChatAuthStatus.SuspendedMember)
		{
			ClearChatRuntimeState(bot.BotId, firstMessage.Chat.Id);
			await ui.SendHtmlAsync(
				botClient,
				firstMessage.Chat.Id,
				"⛔️ Ваш доступ к боту приостановлен владельцем.",
				ct: ct);
			return;
		}

		var actor = auth.Actor!;

		if (stateStore.TryGet(bot.BotId, firstMessage.Chat.Id, out var inputState) && inputState is not null)
		{
			if (mediaInputMap.TryGetValue(inputState.InputKey, out var mediaHandler))
			{
				await mediaHandler.HandleMediaInputAsync(
					new BotMediaInputContext(botClient, bot, actor, messages, inputState),
					ct);
				return;
			}

			await SendAwaitingInputHintAsync(botClient, bot, firstMessage.Chat.Id, inputState, ct);
			return;
		}

		await inboxModule.HandlePostGroupAsync(botClient, bot, actor, messages, ct);
	}

	private async Task HandleInviteStartAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		Message message,
		string inviteToken,
		CancellationToken ct
	)
	{
		var chatId = message.Chat.Id;
		if (chatId == bot.OwnerChatId)
		{
			var owner = BotActor.Owner(chatId);
			await ui.SendHtmlAsync(
				botClient,
				chatId,
				"👑 Вы являетесь владельцем этого бота — у вас уже есть полный доступ.",
				BotNavigation.BuildMainReplyKeyboard(owner),
				ct: ct);
			await homeModule.SendHomeAsync(botClient, bot, owner, chatId, ct);
			return;
		}

		var tgFirstName = BuildTelegramDisplayName(message.From);
		var result = await storage.RedeemInviteAsync(
			bot.BotId,
			inviteToken,
			chatId,
			message.From?.Username,
			tgFirstName,
			timeProvider.GetUtcNow(),
			ct);

		switch (result.Status)
		{
			case BotInviteRedeemStatus.Success when result.Actor is not null:
			{
				await ui.SendHtmlAsync(
					botClient,
					chatId,
					$"✅ Добро пожаловать! Вы подключены к боту <b>{BotUiClient.Html(bot.Name)}</b>.",
					BotNavigation.BuildMainReplyKeyboard(result.Actor),
					ct: ct);
				await homeModule.SendHomeAsync(botClient, bot, result.Actor, chatId, ct);

				await TryNotifyOwnerAboutActivationAsync(
					botClient,
					bot,
					result.MemberDisplayName ?? tgFirstName ?? chatId.ToString(),
					message.From?.Username,
					chatId,
					ct);
				return;
			}
			case BotInviteRedeemStatus.ChatAlreadyBound:
			{
				var existing = await ResolveActorAsync(bot, chatId, message.From, ct);
				if (existing.Status == BotChatAuthStatus.ActiveMember && existing.Actor is not null)
				{
					await ui.SendHtmlAsync(
						botClient,
						chatId,
						"ℹ️ Ваш Telegram-аккаунт уже подключён к этому боту.",
						BotNavigation.BuildMainReplyKeyboard(existing.Actor),
						ct: ct);
					await homeModule.SendHomeAsync(botClient, bot, existing.Actor, chatId, ct);
				}
				else
				{
					await ui.SendHtmlAsync(
						botClient,
						chatId,
						"⛔️ Ваш доступ к этому боту приостановлен владельцем.",
						ct: ct);
				}

				return;
			}
			case BotInviteRedeemStatus.Suspended:
				await ui.SendHtmlAsync(
					botClient,
					chatId,
					"⛔️ Это приглашение приостановлено владельцем бота.",
					ct: ct);
				return;
			case BotInviteRedeemStatus.Expired:
				await ui.SendHtmlAsync(
					botClient,
					chatId,
					"⚠️ Срок действия ссылки-приглашения истёк. Попросите владельца выпустить новую ссылку.",
					ct: ct);
				return;
			default:
				await ui.SendHtmlAsync(
					botClient,
					chatId,
					"⚠️ Ссылка-приглашение недействительна или уже использована.",
					ct: ct);
				return;
		}
	}

	private async Task TryNotifyOwnerAboutActivationAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		string displayName,
		string? username,
		long chatId,
		CancellationToken ct
	)
	{
		try
		{
			var tgInfo = !string.IsNullOrWhiteSpace(username)
				? $"@{BotUiClient.Html(username)} (<code>{chatId}</code>)"
				: $"<code>{chatId}</code>";
			await ui.SendHtmlAsync(
				botClient,
				bot.OwnerChatId,
				$"👤 Участник <b>{BotUiClient.Html(displayName)}</b> подключился к боту по приглашению ({tgInfo}).",
				ct: ct);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			// Ошибка уведомления владельца не должна нарушать активацию участника
		}
	}

	private async Task<BotChatAuthResult> ResolveActorAsync(
		BotPollingTarget bot,
		long chatId,
		User? from,
		CancellationToken ct
	)
	{
		if (chatId == bot.OwnerChatId)
		{
			return new BotChatAuthResult(BotChatAuthStatus.Owner, BotActor.Owner(chatId));
		}

		return await storage.ResolveChatActorAsync(
			bot.BotId,
			chatId,
			from?.Username,
			BuildTelegramDisplayName(from),
			ct);
	}

	private void ClearChatRuntimeState(Guid botId, long chatId)
	{
		stateStore.Clear(botId, chatId);
		feedStore.Clear(botId, chatId);
		pendingStore.ClearForChat(botId, chatId);
	}

	private async Task HandleMenuActionAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		BotActor actor,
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
					BotNavigation.BuildMainReplyKeyboard(actor),
					ct: ct);
				await homeModule.SendHomeAsync(botClient, bot, actor, chatId, ct);
				return;
			case MenuAction.Home:
				await homeModule.SendHomeAsync(botClient, bot, actor, chatId, ct);
				return;
			case MenuAction.Channels:
				await channelModule.SendChannelsEntryAsync(botClient, bot, actor, chatId, ct);
				return;
			case MenuAction.RepostPool:
				await repostPoolModule.SendCampaignsAsync(botClient, bot, actor, chatId, ct);
				return;
			case MenuAction.Inbox:
				await inboxModule.SendInboxAsync(botClient, bot, actor, chatId, ct);
				return;
			case MenuAction.ScheduleTarget:
				await inboxModule.SendTargetSelectAsync(botClient, bot, actor, chatId, ct);
				return;
			case MenuAction.Filters:
				await inboxModule.SendFiltersAsync(botClient, bot, actor, chatId, ct);
				return;
			case MenuAction.Members:
				await membersModule.SendMembersAsync(botClient, bot, actor, chatId, ct);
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
		if (callback.Message is not { Chat: { Type: ChatType.Private } chat })
		{
			return;
		}

		var auth = await ResolveActorAsync(bot, chat.Id, callback.From, ct);
		if (auth.Status == BotChatAuthStatus.Unauthorized)
		{
			ClearChatRuntimeState(bot.BotId, chat.Id);
			return;
		}

		if (auth.Status == BotChatAuthStatus.SuspendedMember)
		{
			ClearChatRuntimeState(bot.BotId, chat.Id);
			await ui.AnswerCallbackAsync(
				botClient,
				callback.Id,
				"⛔️ Ваш доступ к боту приостановлен",
				true,
				ct);
			return;
		}

		var actor = auth.Actor!;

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

		var ctx = new BotCallbackContext(botClient, bot, actor, callback, chat.Id, callback.Message.MessageId, data);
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

	private static string? BuildTelegramDisplayName(User? user)
	{
		if (user is null)
		{
			return null;
		}

		var full = string.Join(' ', new[] { user.FirstName, user.LastName }
			.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
		return string.IsNullOrWhiteSpace(full) ? null : full;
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
			case "/users":
			case "/members":
				action = MenuAction.Members;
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
		Members,
		Cancel
	}
}
