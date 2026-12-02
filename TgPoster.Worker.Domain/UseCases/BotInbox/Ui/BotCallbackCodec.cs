using System.Globalization;
using System.Text;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

internal readonly record struct BotCallbackData(string Route, string Action, string[] Args)
{
	public string? Arg(int index) =>
		index >= 0 && index < Args.Length ? Args[index] : null;

	public bool TryGetGuidArg(int index, out Guid id) =>
		BotCallbackCodec.TryDecodeGuid(Arg(index), out id);

	public bool TryGetIntArg(int index, out int value)
	{
		value = 0;
		var raw = Arg(index);
		return raw is not null
		       && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
	}
}

internal static class BotCallbackCodec
{
	public const int MaxBytes = 64;
	public const string Noop = "noop";
	public const string CancelInput = "inp:cancel";

	/// <summary>
	///     Кодирует Guid в компактную 22-символьную Base64Url-строку без двоеточий
	/// </summary>
	/// <param name="id"></param>
	/// <returns></returns>
	public static string EncodeGuid(Guid id) =>
		Convert.ToBase64String(id.ToByteArray())
			.TrimEnd('=')
			.Replace('+', '-')
			.Replace('/', '_');

	/// <summary>
	///     Декодирует Guid из 22-символьного Base64Url или стандартного 32-символьного формата N
	/// </summary>
	/// <param name="encoded"></param>
	/// <param name="id"></param>
	/// <returns></returns>
	public static bool TryDecodeGuid(string? encoded, out Guid id)
	{
		id = Guid.Empty;
		if (string.IsNullOrWhiteSpace(encoded))
		{
			return false;
		}

		if (encoded.Length == 32 && Guid.TryParseExact(encoded, "N", out id))
		{
			return true;
		}

		if (encoded.Length != 22)
		{
			return false;
		}

		var base64 = string.Concat(encoded.Replace('-', '+').Replace('_', '/'), "==");
		Span<byte> bytes = stackalloc byte[16];
		if (!Convert.TryFromBase64String(base64, bytes, out var written) || written != 16)
		{
			return false;
		}

		id = new Guid(bytes);
		return true;
	}

	/// <summary>
	///     Собирает строку callback_data и проверяет ограничение Telegram в 64 байта
	/// </summary>
	/// <param name="route"></param>
	/// <param name="action"></param>
	/// <param name="args"></param>
	/// <returns></returns>
	public static string Build(string route, string action, params string[] args)
	{
		var value = args.Length == 0
			? $"{route}:{action}"
			: $"{route}:{action}:{string.Join(':', args)}";

		if (Encoding.UTF8.GetByteCount(value) > MaxBytes)
		{
			throw new InvalidOperationException(
				$"Callback data '{value}' превышает допустимый лимит {MaxBytes} байт");
		}

		return value;
	}

	/// <summary>
	///     Разбирает строку callback_data на маршрут, действие и аргументы
	/// </summary>
	/// <param name="raw"></param>
	/// <param name="data"></param>
	/// <returns></returns>
	public static bool TryParse(string? raw, out BotCallbackData data)
	{
		data = default;
		if (string.IsNullOrWhiteSpace(raw))
		{
			return false;
		}

		if (string.Equals(raw, Noop, StringComparison.Ordinal))
		{
			data = new BotCallbackData(Noop, string.Empty, []);
			return true;
		}

		var parts = raw.Split(':');
		if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
		{
			return false;
		}

		data = new BotCallbackData(parts[0], parts[1], parts.Length > 2 ? parts[2..] : []);
		return true;
	}
}
