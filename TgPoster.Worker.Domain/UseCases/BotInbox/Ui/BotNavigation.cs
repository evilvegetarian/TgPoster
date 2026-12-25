using System.Globalization;
using Telegram.Bot.Types.ReplyMarkups;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

internal static class BotNavigation
{
	public const string HomeButtonText = "🏠 Меню";
	public const string ChannelsButtonText = "📢 Каналы";
	public const string RepostPoolButtonText = "📣 Посев";
	public const string InboxButtonText = "📥 Приём";

	public const string HomeRoute = "hm";
	public const string InboxRoute = "in";
	public const string PostRoute = "po";
	public const string ChannelRoute = "ch";
	public const string GridRoute = "gr";
	public const string QueueRoute = "qu";
	public const string SignatureRoute = "sg";
	public const string ReactionsRoute = "rx";
	public const string PostsRoute = "qp";
	public const string RepostPoolRoute = "rp";
	public const string MembersRoute = "mb";

	public static string HomeOpen => BotCallbackCodec.Build(HomeRoute, "open");
	public static string HomeRefresh => BotCallbackCodec.Build(HomeRoute, "refresh");
	public static string InboxOpen => BotCallbackCodec.Build(InboxRoute, "open");
	public static string InboxTarget(int page = 0) =>
		BotCallbackCodec.Build(InboxRoute, "target", page.ToString(CultureInfo.InvariantCulture));
	public static string InboxFilters => BotCallbackCodec.Build(InboxRoute, "filters");

	public static string ChannelsList(int page = 0) =>
		BotCallbackCodec.Build(ChannelRoute, "list", page.ToString(CultureInfo.InvariantCulture));
	public static string ChannelOpen(Guid scheduleId) =>
		BotCallbackCodec.Build(ChannelRoute, "open", BotCallbackCodec.EncodeGuid(scheduleId));
	public static string GridOpen(Guid scheduleId) =>
		BotCallbackCodec.Build(GridRoute, "open", BotCallbackCodec.EncodeGuid(scheduleId));
	public static string QueueOpen(Guid scheduleId) =>
		BotCallbackCodec.Build(QueueRoute, "open", BotCallbackCodec.EncodeGuid(scheduleId));
	public static string QueueRecalc(Guid scheduleId) =>
		BotCallbackCodec.Build(QueueRoute, "recalc", BotCallbackCodec.EncodeGuid(scheduleId));
	public static string SignatureOpen(Guid scheduleId) =>
		BotCallbackCodec.Build(SignatureRoute, "open", BotCallbackCodec.EncodeGuid(scheduleId));
	public static string ReactionsOpen(Guid scheduleId) =>
		BotCallbackCodec.Build(ReactionsRoute, "open", BotCallbackCodec.EncodeGuid(scheduleId));
	public static string PostsList(Guid scheduleId, string category = "p", int page = 0) =>
		BotCallbackCodec.Build(
			PostsRoute,
			"l",
			BotCallbackCodec.EncodeGuid(scheduleId),
			category,
			page.ToString(CultureInfo.InvariantCulture));
	public static string PostsFeed(Guid scheduleId, string category = "p", int index = 0) =>
		BotCallbackCodec.Build(
			PostsRoute,
			"f",
			BotCallbackCodec.EncodeGuid(scheduleId),
			category,
			index.ToString(CultureInfo.InvariantCulture));
	public static string PostView(Guid messageId, string category = "p", int page = 0) =>
		BotCallbackCodec.Build(
			PostsRoute,
			"v",
			BotCallbackCodec.EncodeGuid(messageId),
			category,
			page.ToString(CultureInfo.InvariantCulture));
	public static string PostCard(Guid messageId, string category = "p", int page = 0) =>
		BotCallbackCodec.Build(
			PostsRoute,
			"c",
			BotCallbackCodec.EncodeGuid(messageId),
			category,
			page.ToString(CultureInfo.InvariantCulture));
	public static string RepostPoolList(int page = 0) =>
		BotCallbackCodec.Build(RepostPoolRoute, "list", page.ToString(CultureInfo.InvariantCulture));
	public static string RepostPoolOpen(Guid settingsId) =>
		BotCallbackCodec.Build(RepostPoolRoute, "open", BotCallbackCodec.EncodeGuid(settingsId));
	public static string RepostPoolItems(Guid settingsId, int page = 0) =>
		BotCallbackCodec.Build(
			RepostPoolRoute,
			"items",
			BotCallbackCodec.EncodeGuid(settingsId),
			page.ToString(CultureInfo.InvariantCulture));
	public static string RepostPoolItemView(Guid promoItemId) =>
		BotCallbackCodec.Build(RepostPoolRoute, "view", BotCallbackCodec.EncodeGuid(promoItemId));
	public static string MembersList(int page = 0) =>
		BotCallbackCodec.Build(MembersRoute, "list", page.ToString(CultureInfo.InvariantCulture));
	public static string MemberOpen(Guid memberId) =>
		BotCallbackCodec.Build(MembersRoute, "open", BotCallbackCodec.EncodeGuid(memberId));
	public static string MemberSchedules(Guid memberId, int page = 0) =>
		BotCallbackCodec.Build(
			MembersRoute,
			"schs",
			BotCallbackCodec.EncodeGuid(memberId),
			page.ToString(CultureInfo.InvariantCulture));
	public static string MemberScheduleEdit(Guid memberScheduleId) =>
		BotCallbackCodec.Build(MembersRoute, "ms", BotCallbackCodec.EncodeGuid(memberScheduleId));

	/// <summary>
	/// Создаёт компактную нижнюю Reply-клавиатуру с учётом прав текущего пользователя бота
	/// </summary>
	public static ReplyKeyboardMarkup BuildMainReplyKeyboard(BotActor actor)
	{
		List<KeyboardButton> buttons = [new(HomeButtonText)];
		if (actor.HasAnyScheduleView)
		{
			buttons.Add(new(ChannelsButtonText));
		}

		if (actor.CanViewRepostPool)
		{
			buttons.Add(new(RepostPoolButtonText));
		}

		if (actor.HasAnyAddPostPermission)
		{
			buttons.Add(new(InboxButtonText));
		}

		return new([buttons.ToArray()])
		{
			ResizeKeyboard = true,
			IsPersistent = true
		};
	}

	/// <summary>
	///     Формирует стандартный ряд навигации с кнопками возврата и главного меню
	/// </summary>
	/// <param name="backText"></param>
	/// <param name="backCallbackData"></param>
	/// <returns></returns>
	public static InlineKeyboardButton[] NavRow(string backText, string backCallbackData) =>
	[
		InlineKeyboardButton.WithCallbackData(backText, backCallbackData),
		InlineKeyboardButton.WithCallbackData("🏠 Меню", HomeOpen)
	];

	/// <summary>
	///     Формирует ряд с кнопкой возврата в главное меню
	/// </summary>
	/// <returns></returns>
	public static InlineKeyboardButton[] HomeRow() =>
	[
		InlineKeyboardButton.WithCallbackData("🏠 Главное меню", HomeOpen)
	];

	/// <summary>
	///     Формирует клавиатуру отмены текстового ввода
	/// </summary>
	/// <returns></returns>
	public static InlineKeyboardMarkup BuildCancelInputKeyboard() =>
		new(InlineKeyboardButton.WithCallbackData("❌ Отмена", BotCallbackCodec.CancelInput));

	/// <summary>
	///     Формирует клавиатуру двухшагового подтверждения действия
	/// </summary>
	/// <param name="confirmData"></param>
	/// <param name="cancelData"></param>
	/// <param name="confirmText"></param>
	/// <param name="cancelText"></param>
	/// <returns></returns>
	public static InlineKeyboardMarkup BuildConfirmKeyboard(
		string confirmData,
		string cancelData,
		string confirmText = "✅ Да, подтвердить",
		string cancelText = "⬅️ Отмена"
	) =>
		new([
			[
				InlineKeyboardButton.WithCallbackData(confirmText, confirmData),
				InlineKeyboardButton.WithCallbackData(cancelText, cancelData)
			]
		]);

	/// <summary>
	///     Строит строки клавиатуры для списка элементов с автоматической пагинацией
	/// </summary>
	/// <param name="items"></param>
	/// <param name="page"></param>
	/// <param name="pageSize"></param>
	/// <param name="rowFactory"></param>
	/// <param name="pageCallbackFactory"></param>
	/// <returns></returns>
	public static List<InlineKeyboardButton[]> BuildPagedRows<T>(
		IReadOnlyList<T> items,
		int page,
		int pageSize,
		Func<T, InlineKeyboardButton[]> rowFactory,
		Func<int, string> pageCallbackFactory
	)
	{
		if (items.Count == 0)
		{
			return [];
		}

		var totalPages = (items.Count + pageSize - 1) / pageSize;
		var currentPage = Math.Clamp(page, 0, totalPages - 1);

		List<InlineKeyboardButton[]> rows = [];
		foreach (var item in items.Skip(currentPage * pageSize).Take(pageSize))
		{
			rows.Add(rowFactory(item));
		}

		if (totalPages > 1)
		{
			List<InlineKeyboardButton> pager = [];
			if (currentPage > 0)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData("◀️", pageCallbackFactory(currentPage - 1)));
			}

			pager.Add(InlineKeyboardButton.WithCallbackData($"{currentPage + 1}/{totalPages}", BotCallbackCodec.Noop));

			if (currentPage < totalPages - 1)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData("▶️", pageCallbackFactory(currentPage + 1)));
			}

			rows.Add([.. pager]);
		}

		return rows;
	}
}
