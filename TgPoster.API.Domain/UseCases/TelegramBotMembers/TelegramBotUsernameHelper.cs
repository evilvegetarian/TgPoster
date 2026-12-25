using Shared.Telegram;
using Telegram.Bot;
using TgPoster.API.Domain.Services;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers;

internal static class TelegramBotUsernameHelper
{
	/// <summary>
	/// Возвращает @username бота, при его отсутствии запрашивая Telegram GetMe и сохраняя в БД
	/// </summary>
	public static async Task<string?> EnsureUsernameAsync(
		ITelegramBotMemberStorage storage,
		TelegramTokenService tokenService,
		TelegramBotManager botManager,
		TelegramBotOwnerInfo bot,
		CancellationToken ct
	)
	{
		if (!string.IsNullOrWhiteSpace(bot.Username))
		{
			return bot.Username;
		}

		var (token, _) = await tokenService.GetTokenByTelegramIdAsync(bot.BotId, ct);
		var me = await botManager.GetClient(token).GetMe(ct);
		if (string.IsNullOrWhiteSpace(me.Username))
		{
			return null;
		}

		await storage.UpdateBotUsernameAsync(bot.BotId, me.Username, ct);
		return me.Username;
	}
}
