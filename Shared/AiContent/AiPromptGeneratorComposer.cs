using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shared.OpenRouter.Models.Request;

namespace Shared.AiContent;

/// <summary>
/// Результат генерации набора промптов расписания
/// </summary>
/// <param name="Topic"></param>
/// <param name="TextPrompt"></param>
/// <param name="PhotoPrompt"></param>
/// <param name="VideoPrompt"></param>
public sealed record GeneratedPromptsDto(
	string Topic,
	string TextPrompt,
	string PhotoPrompt,
	string VideoPrompt
);

/// <summary>
/// Образец поста канала для анализа стиля и тематики
/// </summary>
/// <param name="Text"></param>
/// <param name="HasPhoto"></param>
/// <param name="HasVideo"></param>
public sealed record PromptSamplePost(string Text, bool HasPhoto, bool HasVideo);

/// <summary>
/// Собирает запрос на генерацию промптов канала и разбирает JSON-ответ модели
/// </summary>
public static partial class AiPromptGeneratorComposer
{
	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNameCaseInsensitive = true
	};

	/// <summary>
	/// Собрать сообщения OpenRouter для генерации промптов по теме и/или примерам постов
	/// </summary>
	/// <param name="topic"></param>
	/// <param name="channelTitle"></param>
	/// <param name="channelDescription"></param>
	/// <param name="samples"></param>
	/// <returns></returns>
	public static List<ChatMessage> BuildMessages(
		string? topic,
		string? channelTitle,
		string? channelDescription,
		IReadOnlyList<PromptSamplePost> samples
	)
	{
		const string systemPrompt = """
		                            Ты — опытный промпт-инженер и редактор Telegram-каналов.
		                            Твоя задача — составить согласованный набор рабочих инструкций (промптов), по которым LLM будет писать новые посты, подписи к фото и подписи к видео в стиле канала.
		                            Требования:
		                            - Верни СТРОГО один JSON-объект без markdown-блоков ``` и без пояснений вне JSON.
		                            - Обязательные поля (все строки, не пустые): "topic", "textPrompt", "photoPrompt", "videoPrompt".
		                            - "topic" — краткое описание тематики, аудитории, тона и стиля канала (1–3 предложения).
		                            - "textPrompt" — инструкция для создания и рерайта текстовых постов (структура, подача, тон, объём, эмодзи, допустимые Telegram HTML-теги).
		                            - "photoPrompt" — инструкция для ёмких подписей (caption до 900 символов) под фотографии в том же стиле.
		                            - "videoPrompt" — инструкция для ёмких подписей (caption до 900 символов) под видеоролики по их стоп-кадрам в том же стиле.
		                            - Используй язык заданной темы или большинства примеров (по умолчанию русский).
		                            - Не копируй рекламные вставки, ссылки на чужие каналы и призывы подписаться из примеров.
		                            """;

		var sb = new StringBuilder();
		if (!string.IsNullOrWhiteSpace(topic))
		{
			sb.AppendLine("Заданная тема и пожелания к стилю:");
			sb.AppendLine(topic.Trim());
			sb.AppendLine();
		}

		if (!string.IsNullOrWhiteSpace(channelTitle))
		{
			sb.AppendLine($"Название канала: {channelTitle.Trim()}");
		}

		if (!string.IsNullOrWhiteSpace(channelDescription))
		{
			sb.AppendLine($"Описание канала: {channelDescription.Trim()}");
		}

		if (samples.Count > 0)
		{
			sb.AppendLine();
			sb.AppendLine($"Примеры постов канала ({samples.Count} шт.):");
			for (var i = 0; i < samples.Count; i++)
			{
				var sample = samples[i];
				var kind = sample.HasVideo ? "Видео" : sample.HasPhoto ? "Фото" : "Текст";
				sb.AppendLine($"--- [{i + 1}] [{kind}] ---");
				sb.AppendLine(sample.Text.Trim());
			}
		}

		return
		[
			new ChatMessage { Role = "system", Content = systemPrompt },
			new ChatMessage { Role = "user", Content = sb.ToString().Trim() }
		];
	}

	/// <summary>
	/// Разобрать JSON-ответ модели в набор промптов расписания
	/// </summary>
	/// <param name="rawContent"></param>
	/// <returns></returns>
	public static GeneratedPromptsDto? TryParseResponse(string? rawContent)
	{
		if (string.IsNullOrWhiteSpace(rawContent))
		{
			return null;
		}

		var json = ExtractJsonObject(rawContent.Trim());
		if (json is null)
		{
			return null;
		}

		try
		{
			var parsed = JsonSerializer.Deserialize<GeneratedPromptsJson>(json, JsonOptions);
			if (parsed is null)
			{
				return null;
			}

			var topic = parsed.Topic?.Trim() ?? string.Empty;
			var textPrompt = parsed.TextPrompt?.Trim() ?? string.Empty;
			var photoPrompt = parsed.PhotoPrompt?.Trim() ?? string.Empty;
			var videoPrompt = parsed.VideoPrompt?.Trim() ?? string.Empty;

			if (string.IsNullOrWhiteSpace(textPrompt)
			    || string.IsNullOrWhiteSpace(photoPrompt)
			    || string.IsNullOrWhiteSpace(videoPrompt))
			{
				return null;
			}

			return new GeneratedPromptsDto(topic, textPrompt, photoPrompt, videoPrompt);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static string? ExtractJsonObject(string value)
	{
		var trimmed = CodeFenceRegex().Match(value) is { Success: true } match
			? match.Groups["body"].Value.Trim()
			: value;

		var startIndex = trimmed.IndexOf('{');
		var endIndex = trimmed.LastIndexOf('}');
		if (startIndex < 0 || endIndex <= startIndex)
		{
			return null;
		}

		return trimmed[startIndex..(endIndex + 1)];
	}

	private sealed class GeneratedPromptsJson
	{
		public string? Topic { get; set; }
		public string? TextPrompt { get; set; }
		public string? PhotoPrompt { get; set; }
		public string? VideoPrompt { get; set; }
	}

	[GeneratedRegex(@"^```[a-zA-Z0-9_-]*\s*\r?\n(?<body>[\s\S]*?)\r?\n?```$")]
	private static partial Regex CodeFenceRegex();
}
