using System.Globalization;
using System.Text;
using Shared.Enums;
using Shared.Telegram;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed class BotMembersModule(
	IBotInboxStorage storage,
	BotConversationStateStore stateStore,
	BotFeedMessageStore feedStore,
	PendingBotPostStore pendingStore,
	BotUiClient ui,
	TimeProvider timeProvider
) : IBotCallbackModule
{
	public const string InviteNameInputKey = "mb:inv";
	public const string TelegramIdInputKey = "mb:tid";
	public const string RenameInputKey = "mb:ren";

	private const int PageSize = 8;
	private const int MaxDisplayNameLength = 100;

	public string RoutePrefix => BotNavigation.MembersRoute;

	/// <summary>
	/// Отправляет владельцу экран со списком участников бота
	/// </summary>
	public async Task SendMembersAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		BotActor actor,
		long chatId,
		CancellationToken ct
	)
	{
		if (!actor.IsOwner)
		{
			await ui.SendHtmlAsync(
				botClient,
				chatId,
				"⛔️ Управление участниками доступно только владельцу бота.",
				ct: ct);
			return;
		}

		var (text, markup) = await BuildMembersListScreenAsync(bot, 0, ct);
		await ui.SendHtmlAsync(botClient, chatId, text, markup, ct: ct);
	}

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		if (!ctx.Actor.IsOwner)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"⛔️ Управление участниками доступно только владельцу", true, ct);
			return;
		}

		switch (ctx.Data.Action)
		{
			case "list":
			{
				var page = ctx.Data.TryGetIntArg(0, out var p) ? Math.Max(0, p) : 0;
				var (text, markup) = await BuildMembersListScreenAsync(ctx.Bot, page, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "inv":
				await StartInviteCreateAsync(ctx, ct);
				return;
			case "tid":
				await StartTelegramIdCreateAsync(ctx, ct);
				return;
			case "open" when ctx.Data.TryGetGuidArg(0, out var memberId):
				await RenderMemberCardAsync(ctx, memberId, toast: null, ct);
				return;
			case "tgl" when ctx.Data.TryGetGuidArg(0, out var memberId):
				await HandleToggleActiveAsync(ctx, memberId, ct);
				return;
			case "ren" when ctx.Data.TryGetGuidArg(0, out var memberId):
				await StartRenameAsync(ctx, memberId, ct);
				return;
			case "rlnk" when ctx.Data.TryGetGuidArg(0, out var memberId):
				await HandleRegenerateInviteAsync(ctx, memberId, resetBinding: false, ct);
				return;
			case "rlka" when ctx.Data.TryGetGuidArg(0, out var memberId):
				await ShowRebindConfirmAsync(ctx, memberId, ct);
				return;
			case "rlko" when ctx.Data.TryGetGuidArg(0, out var memberId):
				await HandleRegenerateInviteAsync(ctx, memberId, resetBinding: true, ct);
				return;
			case "pool" when ctx.Data.TryGetGuidArg(0, out var memberId):
				await ShowPoolAccessMenuAsync(ctx, memberId, ct);
				return;
			case "ps" when ctx.Data.TryGetGuidArg(0, out var memberId)
			               && ctx.Data.TryGetIntArg(1, out var poolInt)
			               && Enum.IsDefined(typeof(BotRepostPoolAccess), poolInt):
				await HandleSetPoolAccessAsync(ctx, memberId, (BotRepostPoolAccess)poolInt, ct);
				return;
			case "del" when ctx.Data.TryGetGuidArg(0, out var memberId):
				await ShowDeleteConfirmAsync(ctx, memberId, ct);
				return;
			case "delok" when ctx.Data.TryGetGuidArg(0, out var memberId):
				await HandleDeleteMemberAsync(ctx, memberId, ct);
				return;
			case "schs" when ctx.Data.TryGetGuidArg(0, out var memberId):
			{
				var page = ctx.Data.TryGetIntArg(1, out var p) ? Math.Max(0, p) : 0;
				await RenderMemberSchedulesAsync(ctx, memberId, page, toast: null, ct);
				return;
			}
			case "ma" when ctx.Data.TryGetGuidArg(0, out var memberId)
			               && ctx.Data.TryGetGuidArg(1, out var scheduleId):
				await HandleGrantScheduleAsync(ctx, memberId, scheduleId, ct);
				return;
			case "ms" when ctx.Data.TryGetGuidArg(0, out var memberScheduleId):
				await RenderSchedulePermissionsAsync(ctx, memberScheduleId, toast: null, ct);
				return;
			case "mp" when ctx.Data.TryGetGuidArg(0, out var memberScheduleId)
			               && ctx.Data.TryGetIntArg(1, out var presetInt)
			               && Enum.IsDefined(typeof(BotScheduleRolePreset), presetInt)
			               && (BotScheduleRolePreset)presetInt != BotScheduleRolePreset.Custom:
				await HandleApplyPresetAsync(ctx, memberScheduleId, (BotScheduleRolePreset)presetInt, ct);
				return;
			case "mf" when ctx.Data.TryGetGuidArg(0, out var memberScheduleId)
			               && ctx.Data.TryGetIntArg(1, out var flagIndex):
				await HandleToggleFlagAsync(ctx, memberScheduleId, flagIndex, ct);
				return;
			case "mr" when ctx.Data.TryGetGuidArg(0, out var memberScheduleId):
				await HandleRevokeScheduleAsync(ctx, memberScheduleId, ct);
				return;
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	/// <summary>
	/// Обрабатывает ввод имени для создания участника по одноразовой ссылке
	/// </summary>
	public async Task HandleInviteNameInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (!ctx.Actor.IsOwner)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		var name = ctx.Message.Text?.Trim();
		if (string.IsNullOrWhiteSpace(name) || name.Length > MaxDisplayNameLength)
		{
			await RePromptAsync(
				ctx,
				$"⚠️ Укажите имя участника от 1 до {MaxDisplayNameLength} символов или нажмите «Отмена»:",
				ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		await ClearPromptAsync(ctx, ct);

		var now = timeProvider.GetUtcNow();
		var token = BotInviteLinkHelper.GenerateToken();
		var expiresAt = now.Add(BotInviteLinkHelper.DefaultInviteTtl);
		var outcome = await storage.CreateBotMemberAsync(
			ctx.Bot.BotId,
			name,
			chatId: null,
			token,
			expiresAt,
			ct);

		if (!outcome.IsSuccess || outcome.MemberId is null)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⚠️ Не удалось создать приглашение.", ct: ct);
			return;
		}

		var (text, markup) = await BuildMemberCardScreenAsync(ctx.Bot, outcome.MemberId.Value, ct);
		if (text is not null)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, text, markup, ct: ct);
		}
	}

	/// <summary>
	/// Обрабатывает ввод Telegram ID (или пересланного сообщения пользователя) для добавления участника
	/// </summary>
	public async Task HandleTelegramIdInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (!ctx.Actor.IsOwner)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		long telegramId;
		string displayName;

		if (ctx.Message.ForwardOrigin is MessageOriginUser originUser)
		{
			telegramId = originUser.SenderUser.Id;
			displayName = BuildUserLabel(originUser.SenderUser);
		}
		else if (ctx.Message.ForwardOrigin is not null)
		{
			await RePromptAsync(
				ctx,
				"⚠️ У этого пользователя скрыт профиль при пересылке. Введите его числовой Telegram ID вручную (например: <code>123456789 Аня</code>):",
				ct);
			return;
		}
		else if (!TryParseTelegramIdAndName(ctx.Message.Text, out telegramId, out displayName))
		{
			await RePromptAsync(
				ctx,
				"⚠️ Введите положительный числовой Telegram ID и при желании имя через пробел (например: <code>123456789 Аня</code>) либо перешлите сообщение от пользователя:",
				ct);
			return;
		}

		if (telegramId == ctx.Bot.OwnerChatId)
		{
			await RePromptAsync(
				ctx,
				"⚠️ Нельзя добавить владельца бота как участника. Введите другой Telegram ID или нажмите «Отмена»:",
				ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		await ClearPromptAsync(ctx, ct);

		var outcome = await storage.CreateBotMemberAsync(
			ctx.Bot.BotId,
			displayName,
			telegramId,
			inviteToken: null,
			inviteExpiresAt: null,
			ct);

		if (outcome.DuplicateChatId)
		{
			await ui.SendHtmlAsync(
				ctx.BotClient,
				ctx.Message.Chat.Id,
				$"⚠️ Пользователь с Telegram ID <code>{telegramId}</code> уже добавлен к этому боту.",
				new InlineKeyboardMarkup([BotNavigation.NavRow("⬅️ Участники", BotNavigation.MembersList())]),
				ct: ct);
			return;
		}

		if (!outcome.IsSuccess || outcome.MemberId is null)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⚠️ Не удалось добавить участника.", ct: ct);
			return;
		}

		var (text, markup) = await BuildMemberCardScreenAsync(ctx.Bot, outcome.MemberId.Value, ct);
		if (text is not null)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, text, markup, ct: ct);
		}
	}

	/// <summary>
	/// Обрабатывает ввод нового имени/заметки для участника
	/// </summary>
	public async Task HandleRenameInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (!ctx.Actor.IsOwner || ctx.State.Payload is not Guid memberId)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		var name = ctx.Message.Text?.Trim();
		if (string.IsNullOrWhiteSpace(name) || name.Length > MaxDisplayNameLength)
		{
			await RePromptAsync(
				ctx,
				$"⚠️ Укажите имя от 1 до {MaxDisplayNameLength} символов или нажмите «Отмена»:",
				ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		await ClearPromptAsync(ctx, ct);

		var updated = await storage.UpdateBotMemberDisplayNameAsync(ctx.Bot.BotId, memberId, name, ct);
		if (!updated)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⚠️ Участник не найден.", ct: ct);
			return;
		}

		var (text, markup) = await BuildMemberCardScreenAsync(ctx.Bot, memberId, ct);
		if (text is not null)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, text, markup, ct: ct);
		}
	}

	private async Task StartInviteCreateAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			"🔗 <b>Приглашение по одноразовой ссылке</b>\n\nВведите имя или заметку для нового участника (например: <code>Аня — редактор</code>):",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			InviteNameInputKey,
			promptMessageId: prompt.MessageId,
			returnCallbackData: BotNavigation.MembersList());
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task StartTelegramIdCreateAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			"🆔 <b>Добавление по Telegram ID</b>\n\nОтправьте числовой Telegram ID (можно с именем через пробел, например: <code>123456789 Аня</code>) или просто перешлите сюда любое сообщение от нужного пользователя:",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			TelegramIdInputKey,
			promptMessageId: prompt.MessageId,
			returnCallbackData: BotNavigation.MembersList());
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task StartRenameAsync(BotCallbackContext ctx, Guid memberId, CancellationToken ct)
	{
		var member = await storage.GetBotMemberAsync(ctx.Bot.BotId, memberId, ct);
		if (member is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			$"✏️ Введите новое имя/заметку для участника <b>{BotUiClient.Html(member.DisplayName)}</b>:",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			RenameInputKey,
			promptMessageId: prompt.MessageId,
			returnCallbackData: BotNavigation.MemberOpen(memberId),
			payload: memberId);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleToggleActiveAsync(BotCallbackContext ctx, Guid memberId, CancellationToken ct)
	{
		var member = await storage.GetBotMemberAsync(ctx.Bot.BotId, memberId, ct);
		if (member is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		var nextActive = !member.IsActive;
		var (found, chatId) = await storage.SetBotMemberActiveAsync(ctx.Bot.BotId, memberId, nextActive, ct);
		if (!found)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		if (!nextActive && chatId.HasValue)
		{
			ClearMemberRuntimeState(ctx.Bot.BotId, chatId.Value);
		}

		var toast = nextActive ? "Доступ участника включён" : "Доступ участника приостановлен";
		await RenderMemberCardAsync(ctx, memberId, toast, ct);
	}

	private async Task ShowRebindConfirmAsync(BotCallbackContext ctx, Guid memberId, CancellationToken ct)
	{
		var member = await storage.GetBotMemberAsync(ctx.Bot.BotId, memberId, ct);
		if (member is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		var encoded = BotCallbackCodec.EncodeGuid(memberId);
		var keyboard = BotNavigation.BuildConfirmKeyboard(
			BotCallbackCodec.Build(BotNavigation.MembersRoute, "rlko", encoded),
			BotNavigation.MemberOpen(memberId),
			"🔗 Да, сбросить и выпустить ссылку",
			"⬅️ Отмена");

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			$"⚠️ <b>Перепривязка участника</b>\n\nТекущий Telegram-аккаунт участника <b>{BotUiClient.Html(member.DisplayName)}</b> потеряет доступ, а взамен будет создана новая одноразовая ссылка. Продолжить?",
			keyboard,
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleRegenerateInviteAsync(
		BotCallbackContext ctx,
		Guid memberId,
		bool resetBinding,
		CancellationToken ct
	)
	{
		var now = timeProvider.GetUtcNow();
		var newToken = BotInviteLinkHelper.GenerateToken();
		var expiresAt = now.Add(BotInviteLinkHelper.DefaultInviteTtl);
		var (found, previousChatId) = await storage.RegenerateBotMemberInviteAsync(
			ctx.Bot.BotId,
			memberId,
			newToken,
			expiresAt,
			resetBinding,
			ct);

		if (!found)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		if (previousChatId.HasValue)
		{
			ClearMemberRuntimeState(ctx.Bot.BotId, previousChatId.Value);
		}

		await RenderMemberCardAsync(ctx, memberId, "Новая одноразовая ссылка создана", ct);
	}

	private async Task ShowPoolAccessMenuAsync(BotCallbackContext ctx, Guid memberId, CancellationToken ct)
	{
		var member = await storage.GetBotMemberAsync(ctx.Bot.BotId, memberId, ct);
		if (member is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		var encoded = BotCallbackCodec.EncodeGuid(memberId);
		string Mark(BotRepostPoolAccess level, string label) =>
			member.RepostPoolAccess == level ? $"✅ {label}" : label;

		var keyboard = new InlineKeyboardMarkup([
			[
				InlineKeyboardButton.WithCallbackData(
					Mark(BotRepostPoolAccess.None, "🚫 Нет доступа"),
					BotCallbackCodec.Build(BotNavigation.MembersRoute, "ps", encoded, ((int)BotRepostPoolAccess.None).ToString(CultureInfo.InvariantCulture)))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					Mark(BotRepostPoolAccess.View, "👁 Только просмотр"),
					BotCallbackCodec.Build(BotNavigation.MembersRoute, "ps", encoded, ((int)BotRepostPoolAccess.View).ToString(CultureInfo.InvariantCulture)))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					Mark(BotRepostPoolAccess.Contribute, "➕ Добавление медиа и подписей"),
					BotCallbackCodec.Build(BotNavigation.MembersRoute, "ps", encoded, ((int)BotRepostPoolAccess.Contribute).ToString(CultureInfo.InvariantCulture)))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					Mark(BotRepostPoolAccess.Manage, "👑 Полное управление посевом"),
					BotCallbackCodec.Build(BotNavigation.MembersRoute, "ps", encoded, ((int)BotRepostPoolAccess.Manage).ToString(CultureInfo.InvariantCulture)))
			],
			BotNavigation.NavRow("⬅️ Участник", BotNavigation.MemberOpen(memberId))
		]);

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			$"📣 <b>Доступ к разделу «Посев» — {BotUiClient.Html(member.DisplayName)}</b>\n\nВыберите уровень доступа к кампаниям и пулам медиа:",
			keyboard,
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleSetPoolAccessAsync(
		BotCallbackContext ctx,
		Guid memberId,
		BotRepostPoolAccess access,
		CancellationToken ct
	)
	{
		var ok = await storage.SetBotMemberRepostPoolAccessAsync(ctx.Bot.BotId, memberId, access, ct);
		if (!ok)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		await RenderMemberCardAsync(ctx, memberId, $"Посев: {FormatPoolAccess(access)}", ct);
	}

	private async Task ShowDeleteConfirmAsync(BotCallbackContext ctx, Guid memberId, CancellationToken ct)
	{
		var member = await storage.GetBotMemberAsync(ctx.Bot.BotId, memberId, ct);
		if (member is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		var encoded = BotCallbackCodec.EncodeGuid(memberId);
		var keyboard = BotNavigation.BuildConfirmKeyboard(
			BotCallbackCodec.Build(BotNavigation.MembersRoute, "delok", encoded),
			BotNavigation.MemberOpen(memberId),
			"🗑 Да, удалить участника",
			"⬅️ Отмена");

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			$"⚠️ <b>Удаление участника</b>\n\nУдалить <b>{BotUiClient.Html(member.DisplayName)}</b> и полностью отозвать доступ к боту?",
			keyboard,
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleDeleteMemberAsync(BotCallbackContext ctx, Guid memberId, CancellationToken ct)
	{
		var (found, chatId) = await storage.DeleteBotMemberAsync(ctx.Bot.BotId, memberId, ct);
		if (!found)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		if (chatId.HasValue)
		{
			ClearMemberRuntimeState(ctx.Bot.BotId, chatId.Value);
		}

		var (text, markup) = await BuildMembersListScreenAsync(ctx.Bot, 0, ct);
		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник удалён", ct: ct);
	}

	private async Task HandleGrantScheduleAsync(
		BotCallbackContext ctx,
		Guid memberId,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var memberScheduleId = await storage.GrantBotMemberScheduleAsync(
			ctx.Bot.BotId,
			memberId,
			scheduleId,
			BotSchedulePermissions.Viewer,
			ct);

		if (memberScheduleId is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник или расписание не найдены", true, ct);
			return;
		}

		await RenderSchedulePermissionsAsync(ctx, memberScheduleId.Value, "Канал открыт (Только просмотр)", ct);
	}

	private async Task HandleApplyPresetAsync(
		BotCallbackContext ctx,
		Guid memberScheduleId,
		BotScheduleRolePreset preset,
		CancellationToken ct
	)
	{
		var permissions = BotSchedulePermissions.FromPreset(preset);
		var updated = await storage.UpdateBotMemberSchedulePermissionsAsync(
			ctx.Bot.BotId,
			memberScheduleId,
			permissions,
			ct);

		if (!updated)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Настройка прав не найдена", true, ct);
			return;
		}

		await RenderSchedulePermissionsAsync(ctx, memberScheduleId, $"Пресет: {FormatPresetShort(preset)}", ct);
	}

	private async Task HandleToggleFlagAsync(
		BotCallbackContext ctx,
		Guid memberScheduleId,
		int flagIndex,
		CancellationToken ct
	)
	{
		var current = await storage.GetBotMemberScheduleAsync(ctx.Bot.BotId, memberScheduleId, ct);
		if (current is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Настройка прав не найдена", true, ct);
			return;
		}

		var p = current.Permissions;
		BotSchedulePermissions? next = flagIndex switch
		{
			0 => (p with { CanAddPosts = !p.CanAddPosts }).Normalize(),
			1 => p.RequireModeration
				? p with { RequireModeration = false }
				: p with { CanAddPosts = true, RequireModeration = true },
			2 => p with { CanEditPostContent = !p.CanEditPostContent },
			3 => p with { CanEditPostTime = !p.CanEditPostTime },
			4 => p with { CanDeletePosts = !p.CanDeletePosts },
			5 => p with { CanApprovePosts = !p.CanApprovePosts },
			6 => p with { CanPublishNow = !p.CanPublishNow },
			7 => p with { CanManageScheduleGrid = !p.CanManageScheduleGrid },
			8 => p with { CanManageChannelSettings = !p.CanManageChannelSettings },
			_ => null
		};

		if (next is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		await storage.UpdateBotMemberSchedulePermissionsAsync(ctx.Bot.BotId, memberScheduleId, next, ct);
		await RenderSchedulePermissionsAsync(ctx, memberScheduleId, "Права обновлены", ct);
	}

	private async Task HandleRevokeScheduleAsync(
		BotCallbackContext ctx,
		Guid memberScheduleId,
		CancellationToken ct
	)
	{
		var memberId = await storage.RevokeBotMemberScheduleAsync(ctx.Bot.BotId, memberScheduleId, ct);
		if (memberId is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Настройка прав не найдена", true, ct);
			return;
		}

		await RenderMemberSchedulesAsync(ctx, memberId.Value, 0, "Доступ к каналу закрыт", ct);
	}

	private async Task RenderMemberCardAsync(
		BotCallbackContext ctx,
		Guid memberId,
		string? toast,
		CancellationToken ct
	)
	{
		var (text, markup) = await BuildMemberCardScreenAsync(ctx.Bot, memberId, ct);
		if (text is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task RenderMemberSchedulesAsync(
		BotCallbackContext ctx,
		Guid memberId,
		int page,
		string? toast,
		CancellationToken ct
	)
	{
		var member = await storage.GetBotMemberAsync(ctx.Bot.BotId, memberId, ct);
		if (member is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Участник не найден", true, ct);
			return;
		}

		var allSchedules = await storage.GetAllBotSchedulesAsync(ctx.Bot.BotId, ct);
		if (allSchedules.Count == 0)
		{
			await ui.EditHtmlAsync(
				ctx.BotClient,
				ctx.ChatId,
				ctx.MessageId,
				$"📢 <b>Каналы — {BotUiClient.Html(member.DisplayName)}</b>\n\n⚠️ У бота пока нет расписаний.",
				new InlineKeyboardMarkup([BotNavigation.NavRow("⬅️ Участник", BotNavigation.MemberOpen(memberId))]),
				ct);
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
			return;
		}

		var assignedBySchedule = member.Schedules.ToDictionary(s => s.ScheduleId);
		var encodedMemberId = BotCallbackCodec.EncodeGuid(memberId);

		var rows = BotNavigation.BuildPagedRows(
			allSchedules,
			page,
			PageSize,
			sch =>
			{
				if (assignedBySchedule.TryGetValue(sch.Id, out var assigned))
				{
					var preset = FormatPresetShort(assigned.Permissions.DetectPreset());
					return [
						InlineKeyboardButton.WithCallbackData(
							$"✅ {sch.Name} · {preset}",
							BotNavigation.MemberScheduleEdit(assigned.MemberScheduleId))
					];
				}

				return [
					InlineKeyboardButton.WithCallbackData(
						$"➕ {sch.Name}",
						BotCallbackCodec.Build(
							BotNavigation.MembersRoute,
							"ma",
							encodedMemberId,
							BotCallbackCodec.EncodeGuid(sch.Id)))
				];
			},
			nextPage => BotNavigation.MemberSchedules(memberId, nextPage));

		rows.Add(BotNavigation.NavRow("⬅️ Участник", BotNavigation.MemberOpen(memberId)));

		var text = $"📢 <b>Каналы и права — {BotUiClient.Html(member.DisplayName)}</b>\n"
		           + $"Доступно каналов: <b>{member.Schedules.Count}</b> из <b>{allSchedules.Count}</b>\n\n"
		           + "Нажмите на канал, чтобы открыть доступ или настроить его права:";

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, new InlineKeyboardMarkup(rows), ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task RenderSchedulePermissionsAsync(
		BotCallbackContext ctx,
		Guid memberScheduleId,
		string? toast,
		CancellationToken ct
	)
	{
		var item = await storage.GetBotMemberScheduleAsync(ctx.Bot.BotId, memberScheduleId, ct);
		if (item is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Настройка прав не найдена", true, ct);
			return;
		}

		var p = item.Permissions.Normalize();
		var preset = p.DetectPreset();
		var encodedId = BotCallbackCodec.EncodeGuid(memberScheduleId);

		var sb = new StringBuilder();
		sb.Append("🔐 <b>").Append(BotUiClient.Html(item.ScheduleName)).AppendLine("</b>");
		sb.Append("Участник: <b>").Append(BotUiClient.Html(item.MemberDisplayName)).AppendLine("</b>");
		sb.Append("Профиль прав: <b>").Append(BotUiClient.Html(FormatPresetFull(preset))).AppendLine("</b>");
		sb.AppendLine();
		sb.Append("<i>Выберите готовый пресет или переключайте отдельные права ниже:</i>");

		string PresetLabel(BotScheduleRolePreset target, string text) =>
			preset == target ? $"• {text}" : text;

		string FlagLabel(bool enabled, string text) => enabled ? $"✅ {text}" : $"⬜️ {text}";

		string PresetCb(BotScheduleRolePreset target) =>
			BotCallbackCodec.Build(
				BotNavigation.MembersRoute,
				"mp",
				encodedId,
				((int)target).ToString(CultureInfo.InvariantCulture));

		string FlagCb(int index) =>
			BotCallbackCodec.Build(
				BotNavigation.MembersRoute,
				"mf",
				encodedId,
				index.ToString(CultureInfo.InvariantCulture));

		var keyboard = new InlineKeyboardMarkup([
			[
				InlineKeyboardButton.WithCallbackData(PresetLabel(BotScheduleRolePreset.Viewer, "👁 Просмотр"), PresetCb(BotScheduleRolePreset.Viewer)),
				InlineKeyboardButton.WithCallbackData(PresetLabel(BotScheduleRolePreset.Contributor, "📝 На мод."), PresetCb(BotScheduleRolePreset.Contributor)),
				InlineKeyboardButton.WithCallbackData(PresetLabel(BotScheduleRolePreset.Author, "✍️ Автор"), PresetCb(BotScheduleRolePreset.Author))
			],
			[
				InlineKeyboardButton.WithCallbackData(PresetLabel(BotScheduleRolePreset.Editor, "🛠 Редактор"), PresetCb(BotScheduleRolePreset.Editor)),
				InlineKeyboardButton.WithCallbackData(PresetLabel(BotScheduleRolePreset.Manager, "👑 Полный"), PresetCb(BotScheduleRolePreset.Manager))
			],
			[
				InlineKeyboardButton.WithCallbackData(FlagLabel(p.CanAddPosts, "Добавлять посты"), FlagCb(0)),
				InlineKeyboardButton.WithCallbackData(FlagLabel(p.RequireModeration, "На модерацию"), FlagCb(1))
			],
			[
				InlineKeyboardButton.WithCallbackData(FlagLabel(p.CanEditPostContent, "Текст и медиа"), FlagCb(2)),
				InlineKeyboardButton.WithCallbackData(FlagLabel(p.CanEditPostTime, "Время постов"), FlagCb(3))
			],
			[
				InlineKeyboardButton.WithCallbackData(FlagLabel(p.CanDeletePosts, "Удалять посты"), FlagCb(4)),
				InlineKeyboardButton.WithCallbackData(FlagLabel(p.CanApprovePosts, "Одобрять мод."), FlagCb(5))
			],
			[
				InlineKeyboardButton.WithCallbackData(FlagLabel(p.CanPublishNow, "Постить сейчас"), FlagCb(6)),
				InlineKeyboardButton.WithCallbackData(FlagLabel(p.CanManageScheduleGrid, "Сетка времени"), FlagCb(7))
			],
			[
				InlineKeyboardButton.WithCallbackData(FlagLabel(p.CanManageChannelSettings, "Настройки канала (пауза/подпись/реакции)"), FlagCb(8))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					"🚫 Закрыть доступ к каналу",
					BotCallbackCodec.Build(BotNavigation.MembersRoute, "mr", encodedId))
			],
			BotNavigation.NavRow("⬅️ Каналы", BotNavigation.MemberSchedules(item.MemberId))
		]);

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, sb.ToString(), keyboard, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildMembersListScreenAsync(
		BotPollingTarget bot,
		int page,
		CancellationToken ct
	)
	{
		var members = await storage.GetBotMembersAsync(bot.BotId, ct);
		var now = timeProvider.GetUtcNow();

		var sb = new StringBuilder();
		sb.AppendLine("👥 <b>Участники и доступ к боту</b>");
		sb.AppendLine();

		if (members.Count == 0)
		{
			sb.AppendLine("Пока нет приглашённых участников. Вы можете выпустить одноразовую ссылку или добавить пользователя по Telegram ID.");
		}
		else
		{
			sb.Append("Всего участников: <b>").Append(members.Count).AppendLine("</b>");
			sb.AppendLine("Нажмите на участника, чтобы настроить его каналы, права или статус:");
		}

		var rows = BotNavigation.BuildPagedRows(
			members,
			page,
			PageSize,
			m =>
			{
				var icon = ResolveStatusIcon(m, now);
				var label = $"{icon} {m.DisplayName} ({m.Schedules.Count} кан.)";
				return [InlineKeyboardButton.WithCallbackData(label, BotNavigation.MemberOpen(m.Id))];
			},
			BotNavigation.MembersList);

		rows.Add([
			InlineKeyboardButton.WithCallbackData(
				"🔗 По ссылке",
				BotCallbackCodec.Build(BotNavigation.MembersRoute, "inv")),
			InlineKeyboardButton.WithCallbackData(
				"🆔 По Telegram ID",
				BotCallbackCodec.Build(BotNavigation.MembersRoute, "tid"))
		]);
		rows.Add(BotNavigation.HomeRow());

		return (sb.ToString().TrimEnd(), new InlineKeyboardMarkup(rows));
	}

	private async Task<(string? Text, InlineKeyboardMarkup? Markup)> BuildMemberCardScreenAsync(
		BotPollingTarget bot,
		Guid memberId,
		CancellationToken ct
	)
	{
		var member = await storage.GetBotMemberAsync(bot.BotId, memberId, ct);
		if (member is null)
		{
			return (null, null);
		}

		var allSchedules = await storage.GetAllBotSchedulesAsync(bot.BotId, ct);
		var now = timeProvider.GetUtcNow();
		var statusText = ResolveStatusLabel(member, now);
		var botUsername = !string.IsNullOrWhiteSpace(bot.Username) ? bot.Username : bot.Name;
		var inviteUrl = !member.ChatId.HasValue
		                && !string.IsNullOrWhiteSpace(member.InviteToken)
		                && (!member.InviteExpiresAt.HasValue || member.InviteExpiresAt.Value > now)
			? BotInviteLinkHelper.BuildInviteUrl(botUsername, member.InviteToken)
			: null;

		var sb = new StringBuilder();
		sb.Append("👤 <b>").Append(BotUiClient.Html(member.DisplayName)).AppendLine("</b>");
		sb.Append("Статус: ").AppendLine(statusText);

		if (member.ChatId.HasValue)
		{
			sb.Append("Telegram: ");
			if (!string.IsNullOrWhiteSpace(member.TelegramUsername))
			{
				sb.Append('@').Append(BotUiClient.Html(member.TelegramUsername)).Append(" · ");
			}
			else if (!string.IsNullOrWhiteSpace(member.TelegramFirstName))
			{
				sb.Append(BotUiClient.Html(member.TelegramFirstName)).Append(" · ");
			}

			sb.Append("<code>").Append(member.ChatId.Value).AppendLine("</code>");
		}
		else if (inviteUrl is not null)
		{
			sb.AppendLine();
			sb.AppendLine("🔗 Одноразовая ссылка (нажмите, чтобы скопировать):");
			sb.Append("<code>").Append(BotUiClient.Html(inviteUrl)).AppendLine("</code>");
		}

		sb.AppendLine();
		sb.Append("📣 Посев: <b>").Append(FormatPoolAccess(member.RepostPoolAccess)).AppendLine("</b>");
		sb.Append("📢 Доступные каналы (").Append(member.Schedules.Count).Append('/').Append(allSchedules.Count).AppendLine("):");

		if (member.Schedules.Count == 0)
		{
			sb.AppendLine("<i>Каналы ещё не выданы — нажмите «📢 Каналы и права».</i>");
		}
		else
		{
			foreach (var sch in member.Schedules)
			{
				sb.Append("• <b>")
					.Append(BotUiClient.Html(sch.ScheduleName))
					.Append("</b> — ")
					.AppendLine(FormatPresetShort(sch.Permissions.DetectPreset()));
			}
		}

		var encoded = BotCallbackCodec.EncodeGuid(member.Id);
		List<InlineKeyboardButton[]> rows =
		[
			[
				InlineKeyboardButton.WithCallbackData(
					$"📢 Каналы и права ({member.Schedules.Count}/{allSchedules.Count})",
					BotNavigation.MemberSchedules(member.Id))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					$"📣 Посев: {FormatPoolAccessShort(member.RepostPoolAccess)}",
					BotCallbackCodec.Build(BotNavigation.MembersRoute, "pool", encoded)),
				InlineKeyboardButton.WithCallbackData(
					"✏️ Имя",
					BotCallbackCodec.Build(BotNavigation.MembersRoute, "ren", encoded))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					member.IsActive ? "⏸ Приостановить" : "▶️ Включить доступ",
					BotCallbackCodec.Build(BotNavigation.MembersRoute, "tgl", encoded)),
				InlineKeyboardButton.WithCallbackData(
					member.ChatId.HasValue ? "🔗 Перепривязать" : "🔄 Новая ссылка",
					BotCallbackCodec.Build(
						BotNavigation.MembersRoute,
						member.ChatId.HasValue ? "rlka" : "rlnk",
						encoded))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					"🗑 Удалить участника",
					BotCallbackCodec.Build(BotNavigation.MembersRoute, "del", encoded))
			],
			BotNavigation.NavRow("⬅️ Участники", BotNavigation.MembersList())
		];

		return (sb.ToString().TrimEnd(), new InlineKeyboardMarkup(rows));
	}

	private void ClearMemberRuntimeState(Guid botId, long memberChatId)
	{
		stateStore.Clear(botId, memberChatId);
		feedStore.Clear(botId, memberChatId);
		pendingStore.ClearForChat(botId, memberChatId);
	}

	private async Task RePromptAsync(BotInputContext ctx, string htmlError, CancellationToken ct)
	{
		await ClearPromptAsync(ctx, ct);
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

	private async Task ClearPromptAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.PromptMessageId is { } promptId)
		{
			await ui.ClearMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, promptId, ct);
		}
	}

	private static bool TryParseTelegramIdAndName(string? raw, out long telegramId, out string displayName)
	{
		telegramId = 0;
		displayName = string.Empty;
		if (string.IsNullOrWhiteSpace(raw))
		{
			return false;
		}

		var parts = raw.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
		if (!long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out telegramId)
		    || telegramId <= 0)
		{
			return false;
		}

		displayName = parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1])
			? parts[1].Trim()
			: $"Пользователь {telegramId}";

		if (displayName.Length > MaxDisplayNameLength)
		{
			displayName = displayName[..MaxDisplayNameLength];
		}

		return true;
	}

	private static string BuildUserLabel(User user)
	{
		var fullName = string.Join(' ', new[] { user.FirstName, user.LastName }
			.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
		var label = !string.IsNullOrWhiteSpace(fullName)
			? fullName
			: !string.IsNullOrWhiteSpace(user.Username)
				? $"@{user.Username}"
				: $"Пользователь {user.Id}";
		return label.Length > MaxDisplayNameLength ? label[..MaxDisplayNameLength] : label;
	}

	private static string ResolveStatusIcon(BotMemberDetails m, DateTimeOffset now)
	{
		if (!m.IsActive) return "⏸";
		if (m.ChatId.HasValue) return "🟢";
		if (!string.IsNullOrWhiteSpace(m.InviteToken) && (!m.InviteExpiresAt.HasValue || m.InviteExpiresAt.Value > now))
			return "🔗";
		return "⚠️";
	}

	private static string ResolveStatusLabel(BotMemberDetails m, DateTimeOffset now)
	{
		if (!m.IsActive) return "⏸ Доступ приостановлен";
		if (m.ChatId.HasValue) return "🟢 Активен";
		if (!string.IsNullOrWhiteSpace(m.InviteToken) && (!m.InviteExpiresAt.HasValue || m.InviteExpiresAt.Value > now))
			return "🔗 Ожидает подключения по ссылке";
		return "⚠️ Ссылка истекла";
	}

	private static string FormatPoolAccess(BotRepostPoolAccess access) => access switch
	{
		BotRepostPoolAccess.None => "нет доступа",
		BotRepostPoolAccess.View => "только просмотр",
		BotRepostPoolAccess.Contribute => "добавление медиа",
		BotRepostPoolAccess.Manage => "полное управление",
		_ => "нет доступа"
	};

	private static string FormatPoolAccessShort(BotRepostPoolAccess access) => access switch
	{
		BotRepostPoolAccess.None => "нет",
		BotRepostPoolAccess.View => "просмотр",
		BotRepostPoolAccess.Contribute => "добавление",
		BotRepostPoolAccess.Manage => "полный",
		_ => "нет"
	};

	private static string FormatPresetShort(BotScheduleRolePreset preset) => preset switch
	{
		BotScheduleRolePreset.Viewer => "просмотр",
		BotScheduleRolePreset.Contributor => "на модерацию",
		BotScheduleRolePreset.Author => "автор",
		BotScheduleRolePreset.Editor => "редактор",
		BotScheduleRolePreset.Manager => "полный",
		_ => "свои права"
	};

	private static string FormatPresetFull(BotScheduleRolePreset preset) => preset switch
	{
		BotScheduleRolePreset.Viewer => "👁 Только просмотр",
		BotScheduleRolePreset.Contributor => "📝 Автор (на модерацию)",
		BotScheduleRolePreset.Author => "✍️ Автор (в очередь)",
		BotScheduleRolePreset.Editor => "🛠 Редактор постов",
		BotScheduleRolePreset.Manager => "👑 Полный доступ к каналу",
		_ => "⚙️ Свои права"
	};
}

internal sealed class MemberInviteNameInputHandler(BotMembersModule module) : IBotInputHandler
{
	public string InputKey => BotMembersModule.InviteNameInputKey;

	public Task HandleInputAsync(BotInputContext ctx, CancellationToken ct) =>
		module.HandleInviteNameInputAsync(ctx, ct);
}

internal sealed class MemberTelegramIdInputHandler(BotMembersModule module) : IBotInputHandler
{
	public string InputKey => BotMembersModule.TelegramIdInputKey;

	public Task HandleInputAsync(BotInputContext ctx, CancellationToken ct) =>
		module.HandleTelegramIdInputAsync(ctx, ct);
}

internal sealed class MemberRenameInputHandler(BotMembersModule module) : IBotInputHandler
{
	public string InputKey => BotMembersModule.RenameInputKey;

	public Task HandleInputAsync(BotInputContext ctx, CancellationToken ct) =>
		module.HandleRenameInputAsync(ctx, ct);
}
