using System.Net;
using System.Text.Json;
using Shared.OpenRouter.Extensions;
using Shared.OpenRouter.Models.Request;
using Shared.OpenRouter.Models.Response;
using TgPoster.Exceptions.BadRequest;

namespace Shared.OpenRouter;

/// <summary>
///     Клиент для работы с OpenRouter API.
/// </summary>
public sealed class OpenRouterClient(IHttpClientFactory httpClientFactory) : IOpenRouterClient
{
	/// <summary>
	///     Имя HttpClient для запросов к OpenRouter (настроен с прокси из БД)
	/// </summary>
	public const string HttpClientName = "openrouter";

	private const string ApiUrl = "https://openrouter.ai/api/v1/chat/completions";
	private const string KeyApiUrl = "https://openrouter.ai/api/v1/key";

	/// <inheritdoc />
	public Task<ChatCompletionResponse> SendMessageAsync(
		string apiKey,
		string model,
		string message,
		CancellationToken cancellationToken
	)
	{
		var messages = new List<ChatMessage>
		{
			new() { Role = "user", Content = message }
		};

		return SendMessageRawAsync(apiKey, model, messages, cancellationToken);
	}

	/// <inheritdoc />
	public Task<ChatCompletionResponse> SendImageMessageAsync(
		string apiKey,
		string model,
		string textPrompt,
		string imageUrl,
		CancellationToken cancellationToken
	)
	{
		var contentParts = new List<MessageContentPart>
		{
			new() { Type = "text", Text = textPrompt },
			new() { Type = "image_url", ImageUrl = new ImageUrlInfo { Url = imageUrl } }
		};

		var message = new ChatMessage { Role = "user", Content = contentParts };
		var messages = new List<ChatMessage> { message };

		return SendMessageRawAsync(apiKey, model, messages, cancellationToken);
	}

	/// <inheritdoc />
	public async Task<ChatCompletionResponse> SendMessageRawAsync(
		string apiKey,
		string model,
		List<ChatMessage> messages,
		CancellationToken cancellationToken
	)
	{
		using var client = httpClientFactory.CreateClient(HttpClientName);
		client.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");

		var requestData = new ChatRequest { Model = model, Messages = messages };

		var response = await client.PostAsync(
			ApiUrl,
			requestData.ToJsonStringContent(),
			cancellationToken);

		var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

		if (!response.IsSuccessStatusCode)
		{
			HandleErrorResponse(response.StatusCode, responseBody);
		}

		var result = JsonSerializer.Deserialize<ChatCompletionResponse>(responseBody);
		if (result is null)
		{
			throw new OpenRouterException("Не удалось десериализовать ответ от API");
		}

		return result;
	}

	/// <inheritdoc />
	public string ToLocalImageDataUrl(byte[] picture) => ToLocalImageDataUrl(picture, "image/jpeg");

	/// <inheritdoc />
	public string ToLocalImageDataUrl(byte[] picture, string mimeType)
	{
		var normalizedMime = !string.IsNullOrWhiteSpace(mimeType)
		                     && mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
			? mimeType.Trim()
			: "image/jpeg";
		var base64Image = Convert.ToBase64String(picture);
		return $"data:{normalizedMime};base64,{base64Image}";
	}

	/// <inheritdoc />
	public async Task<OpenRouterKeyInfo> GetKeyInfoAsync(string apiKey, CancellationToken cancellationToken)
	{
		using var client = httpClientFactory.CreateClient(HttpClientName);
		client.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");

		var response = await client.GetAsync(KeyApiUrl, cancellationToken);
		var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

		if (!response.IsSuccessStatusCode)
		{
			HandleErrorResponse(response.StatusCode, responseBody);
		}

		var result = JsonSerializer.Deserialize<OpenRouterKeyInfoResponse>(responseBody);
		if (result?.Data is null)
		{
			throw new OpenRouterException("Не удалось десериализовать ответ от API");
		}

		return result.Data;
	}

	private static void HandleErrorResponse(HttpStatusCode statusCode, string responseBody)
	{
		if (statusCode == HttpStatusCode.Unauthorized)
		{
			throw new OpenRouterNotAuthorizedException();
		}

		try
		{
			var errorResponse = JsonSerializer.Deserialize<ErrorResponse>(responseBody);
			var errorMessage = errorResponse?.Error.Message ?? responseBody;
			throw new OpenRouterException(errorMessage);
		}
		catch (JsonException)
		{
			throw new OpenRouterException($"API Error {statusCode}: {responseBody}");
		}
	}
}