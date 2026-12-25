using System.Security.Cryptography;

namespace Shared.Telegram;

/// <summary>
/// Генерация и разбор одноразовых инвайт-ссылок для подключения участников к Telegram-боту
/// </summary>
public static class BotInviteLinkHelper
{
	public const string StartPrefix = "inv_";
	public static readonly TimeSpan DefaultInviteTtl = TimeSpan.FromDays(7);

	/// <summary>
	/// Генерирует криптостойкий 24-символьный Base64Url-токен приглашения
	/// </summary>
	public static string GenerateToken()
	{
		Span<byte> bytes = stackalloc byte[18];
		RandomNumberGenerator.Fill(bytes);
		return Convert.ToBase64String(bytes)
			.TrimEnd('=')
			.Replace('+', '-')
			.Replace('/', '_');
	}

	/// <summary>
	/// Собирает deep-link Telegram-бота для активации приглашения
	/// </summary>
	public static string? BuildInviteUrl(string? botUsername, string? inviteToken)
	{
		if (string.IsNullOrWhiteSpace(botUsername) || string.IsNullOrWhiteSpace(inviteToken))
		{
			return null;
		}

		var cleanUsername = botUsername.Trim().TrimStart('@');
		if (string.IsNullOrWhiteSpace(cleanUsername))
		{
			return null;
		}

		return $"https://t.me/{cleanUsername}?start={StartPrefix}{inviteToken}";
	}

	/// <summary>
	/// Извлекает токен приглашения из команды /start inv_&lt;token&gt; или /start@bot inv_&lt;token&gt;
	/// </summary>
	public static bool TryExtractInviteToken(string? messageText, out string token)
	{
		token = string.Empty;
		if (string.IsNullOrWhiteSpace(messageText))
		{
			return false;
		}

		var trimmed = messageText.Trim();
		if (!trimmed.StartsWith('/'))
		{
			return false;
		}

		var parts = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length < 2)
		{
			return false;
		}

		var firstToken = parts[0];
		var atIndex = firstToken.IndexOf('@');
		var command = (atIndex >= 0 ? firstToken[..atIndex] : firstToken).ToLowerInvariant();
		if (command != "/start")
		{
			return false;
		}

		var payload = parts[1].Trim();
		if (!payload.StartsWith(StartPrefix, StringComparison.Ordinal))
		{
			return false;
		}

		var extracted = payload[StartPrefix.Length..].Trim();
		if (string.IsNullOrWhiteSpace(extracted) || extracted.Any(char.IsWhiteSpace))
		{
			return false;
		}

		token = extracted;
		return true;
	}
}
