using System.Net;
using System.Text.Json;
using Moq;
using Moq.Protected;
using Shared.OpenRouter;
using Shared.OpenRouter.Models.Request;
using Shared.OpenRouter.Models.Response;
using Shouldly;
using TgPoster.Exceptions.BadRequest;

namespace Shared.Tests;

/// <summary>
///     Тесты для класса OpenRouterClient
/// </summary>
public sealed class OpenRouterClientShould
{
	private readonly Mock<IHttpClientFactory> httpClientFactoryMock;
	private readonly Mock<HttpMessageHandler> httpMessageHandlerMock;

	public OpenRouterClientShould()
	{
		httpMessageHandlerMock = new Mock<HttpMessageHandler>();
		httpClientFactoryMock = new Mock<IHttpClientFactory>();

		var httpClient = new HttpClient(httpMessageHandlerMock.Object);
		httpClientFactoryMock.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);
	}

	[Fact]
	public async Task SendTextMessageSuccessfully()
	{
		var jsonResponse = """
		                   {
		                   	"id": "test-id",
		                   	"model": "test-model",
		                   	"choices": [
		                   		{
		                   			"message": {
		                   				"role": "assistant",
		                   				"content": "Test response"
		                   			},
		                   			"finish_reason": "stop"
		                   		}
		                   	],
		                   	"usage": {
		                   		"prompt_tokens": 10,
		                   		"completion_tokens": 20,
		                   		"total_tokens": 30
		                   	}
		                   }
		                   """;

		httpMessageHandlerMock
			.Protected()
			.Setup<Task<HttpResponseMessage>>(
				"SendAsync",
				ItExpr.IsAny<HttpRequestMessage>(),
				ItExpr.IsAny<CancellationToken>()
			)
			.ReturnsAsync(new HttpResponseMessage
			{
				StatusCode = HttpStatusCode.OK,
				Content = new StringContent(jsonResponse)
			});

		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		var result = await client.SendMessageAsync("test-api-key", "gpt-4", "Hello world", CancellationToken.None);

		result.ShouldNotBeNull();
		result.Id.ShouldBe("test-id");
		result.Choices.Count.ShouldBe(1);
		result.Choices[0].Message.Content.ToString().ShouldBe("Test response");
	}

	[Fact]
	public async Task SendImageMessageSuccessfully()
	{
		var jsonResponse = """
		                   {
		                   	"id": "test-id-image",
		                   	"model": "test-model",
		                   	"choices": [
		                   		{
		                   			"message": {
		                   				"role": "assistant",
		                   				"content": "Image processed"
		                   			},
		                   			"finish_reason": "stop"
		                   		}
		                   	],
		                   	"usage": {
		                   		"prompt_tokens": 100,
		                   		"completion_tokens": 50,
		                   		"total_tokens": 150
		                   	}
		                   }
		                   """;

		httpMessageHandlerMock
			.Protected()
			.Setup<Task<HttpResponseMessage>>(
				"SendAsync",
				ItExpr.IsAny<HttpRequestMessage>(),
				ItExpr.IsAny<CancellationToken>()
			)
			.ReturnsAsync(new HttpResponseMessage
			{
				StatusCode = HttpStatusCode.OK,
				Content = new StringContent(jsonResponse)
			});

		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		var result = await client.SendImageMessageAsync("test-api-key", "gpt-4-vision", "Analyze this image",
			"https://example.com/image.jpg", CancellationToken.None);

		result.ShouldNotBeNull();
		result.Choices[0].Message.Content.ToString().ShouldBe("Image processed");
	}

	[Fact]
	public async Task SendRawMessageSuccessfully()
	{
		var jsonResponse = """
		                   {
		                   	"id": "test-id-raw",
		                   	"model": "test-model",
		                   	"choices": [
		                   		{
		                   			"message": {
		                   				"role": "assistant",
		                   				"content": "Response to multiple messages"
		                   			},
		                   			"finish_reason": "stop"
		                   		}
		                   	],
		                   	"usage": {
		                   		"prompt_tokens": 50,
		                   		"completion_tokens": 30,
		                   		"total_tokens": 80
		                   	}
		                   }
		                   """;

		httpMessageHandlerMock
			.Protected()
			.Setup<Task<HttpResponseMessage>>(
				"SendAsync",
				ItExpr.IsAny<HttpRequestMessage>(),
				ItExpr.IsAny<CancellationToken>()
			)
			.ReturnsAsync(new HttpResponseMessage
			{
				StatusCode = HttpStatusCode.OK,
				Content = new StringContent(jsonResponse)
			});

		var client = new OpenRouterClient(httpClientFactoryMock.Object);
		var messages = new List<ChatMessage>
		{
			new() { Role = "system", Content = "You are a helpful assistant" },
			new() { Role = "user", Content = "Hello" }
		};

		var result = await client.SendMessageRawAsync("test-api-key", "gpt-4", messages, CancellationToken.None);

		result.ShouldNotBeNull();
		result.Choices[0].Message.Content.ToString().ShouldBe("Response to multiple messages");
	}

	[Fact]
	public async Task ThrowOpenRouterNotAuthorizedExceptionOnUnauthorized()
	{
		SetupHttpResponse(HttpStatusCode.Unauthorized, "Unauthorized");

		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		await Should.ThrowAsync<OpenRouterNotAuthorizedException>(async () =>
			await client.SendMessageAsync("invalid-api-key", "gpt-4", "Hello", CancellationToken.None));
	}

	[Fact]
	public async Task ThrowOpenRouterExceptionOnApiError()
	{
		var errorResponse = new ErrorResponse
		{
			Error = new ErrorDetails
			{
				Message = "Model not found",
				Code = 404
			},
			UserId = "test-user"
		};

		SetupHttpResponse(HttpStatusCode.NotFound, errorResponse);

		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		var exception = await Should.ThrowAsync<OpenRouterException>(async () =>
			await client.SendMessageAsync("test-api-key", "invalid-model", "Hello", CancellationToken.None));

		exception.Message.ShouldContain("Model not found");
	}

	[Fact]
	public async Task ThrowOpenRouterExceptionOnInvalidJsonError()
	{
		SetupHttpResponse(HttpStatusCode.InternalServerError, "Invalid JSON response");

		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		var exception = await Should.ThrowAsync<OpenRouterException>(async () =>
			await client.SendMessageAsync("test-api-key", "gpt-4", "Hello", CancellationToken.None));

		exception.Message.ShouldContain("Ошибка Open Router");
		exception.Message.ShouldContain("Invalid JSON response");
	}

	[Fact]
	public void ConvertBytesToBase64DataUrl()
	{
		var client = new OpenRouterClient(httpClientFactoryMock.Object);
		var testBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };

		var result = client.ToLocalImageDataUrl(testBytes);

		result.ShouldStartWith("data:image/jpeg;base64,");
		result.ShouldContain(Convert.ToBase64String(testBytes));
	}

	[Fact]
	public void ConvertEmptyBytesToBase64DataUrl()
	{
		var client = new OpenRouterClient(httpClientFactoryMock.Object);
		var emptyBytes = Array.Empty<byte>();

		var result = client.ToLocalImageDataUrl(emptyBytes);

		result.ShouldBe("data:image/jpeg;base64,");
	}

	[Fact]
	public async Task IncludeAuthorizationHeader()
	{
		const string apiKey = "test-api-key-123";
		var responseContent = new ChatCompletionResponse
		{
			Id = "test",
			Model = "test",
			Choices =
			[
				new Choice { Message = new ChatMessage { Role = "assistant", Content = "OK" }, FinishReason = "stop" }
			],
			Usage = new UsageStats()
		};

		HttpRequestMessage? capturedRequest = null;
		httpMessageHandlerMock
			.Protected()
			.Setup<Task<HttpResponseMessage>>(
				"SendAsync",
				ItExpr.IsAny<HttpRequestMessage>(),
				ItExpr.IsAny<CancellationToken>()
			)
			.Callback<HttpRequestMessage, CancellationToken>((req, _) => capturedRequest = req)
			.ReturnsAsync(new HttpResponseMessage
			{
				StatusCode = HttpStatusCode.OK,
				Content = new StringContent(JsonSerializer.Serialize(responseContent))
			});

		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		await client.SendMessageAsync(apiKey, "gpt-4", "Test", CancellationToken.None);

		capturedRequest.ShouldNotBeNull();
		capturedRequest.Headers.Authorization.ShouldNotBeNull();
		capturedRequest.Headers.Authorization.Scheme.ShouldBe("Bearer");
		capturedRequest.Headers.Authorization.Parameter.ShouldBe(apiKey);
	}

	[Fact]
	public async Task ThrowOpenRouterExceptionWhenResponseIsNull()
	{
		httpMessageHandlerMock
			.Protected()
			.Setup<Task<HttpResponseMessage>>(
				"SendAsync",
				ItExpr.IsAny<HttpRequestMessage>(),
				ItExpr.IsAny<CancellationToken>()
			)
			.ReturnsAsync(new HttpResponseMessage
			{
				StatusCode = HttpStatusCode.OK,
				Content = new StringContent("null")
			});

		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		var exception = await Should.ThrowAsync<OpenRouterException>(async () =>
			await client.SendMessageAsync("test-api-key", "gpt-4", "Hello", CancellationToken.None));

		exception.Message.ShouldBe("Ошибка Open Router. Не удалось десериализовать ответ от API");
	}

	[Fact]
	public async Task PropagatesCancellationToken()
	{
		var cts = new CancellationTokenSource();
		cts.Cancel();

		httpMessageHandlerMock
			.Protected()
			.Setup<Task<HttpResponseMessage>>(
				"SendAsync",
				ItExpr.IsAny<HttpRequestMessage>(),
				ItExpr.IsAny<CancellationToken>()
			)
			.ThrowsAsync(new TaskCanceledException());

		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		await Should.ThrowAsync<TaskCanceledException>(async () =>
			await client.SendMessageAsync("test-api-key", "gpt-4", "Hello", cts.Token));
	}

	[Fact]
	public async Task GetKeyInfoAsync_ReturnsParsedData_WhenLimitIsSet()
	{
		var jsonResponse = """
		                   {
		                   	"data": {
		                   		"label": "sk-or-v1-abc...123",
		                   		"disabled": false,
		                   		"limit": 10.5,
		                   		"limit_remaining": 3.25,
		                   		"limit_reset": "monthly",
		                   		"usage": 7.25,
		                   		"usage_daily": 0.45,
		                   		"usage_weekly": 2.1,
		                   		"usage_monthly": 7.25,
		                   		"is_free_tier": false
		                   	}
		                   }
		                   """;

		HttpRequestMessage? capturedRequest = null;
		httpMessageHandlerMock
			.Protected()
			.Setup<Task<HttpResponseMessage>>(
				"SendAsync",
				ItExpr.IsAny<HttpRequestMessage>(),
				ItExpr.IsAny<CancellationToken>()
			)
			.Callback<HttpRequestMessage, CancellationToken>((req, _) => capturedRequest = req)
			.ReturnsAsync(new HttpResponseMessage
			{
				StatusCode = HttpStatusCode.OK,
				Content = new StringContent(jsonResponse)
			});

		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		var result = await client.GetKeyInfoAsync("test-key-info", CancellationToken.None);

		capturedRequest.ShouldNotBeNull();
		capturedRequest.Method.ShouldBe(HttpMethod.Get);
		capturedRequest.RequestUri.ShouldBe(new Uri("https://openrouter.ai/api/v1/key"));
		capturedRequest.Headers.Authorization.ShouldNotBeNull();
		capturedRequest.Headers.Authorization.Scheme.ShouldBe("Bearer");
		capturedRequest.Headers.Authorization.Parameter.ShouldBe("test-key-info");

		result.Label.ShouldBe("sk-or-v1-abc...123");
		result.Disabled.ShouldBeFalse();
		result.Limit.ShouldBe(10.5m);
		result.LimitRemaining.ShouldBe(3.25m);
		result.LimitReset.ShouldBe("monthly");
		result.Usage.ShouldBe(7.25m);
		result.UsageDaily.ShouldBe(0.45m);
		result.UsageWeekly.ShouldBe(2.1m);
		result.UsageMonthly.ShouldBe(7.25m);
		result.IsFreeTier.ShouldBeFalse();
	}

	[Fact]
	public async Task GetKeyInfoAsync_ReturnsNullLimits_WhenUnlimitedKey()
	{
		var jsonResponse = """
		                   {
		                   	"data": {
		                   		"label": "unlimited-key",
		                   		"disabled": true,
		                   		"limit": null,
		                   		"limit_remaining": null,
		                   		"limit_reset": null,
		                   		"usage": 1.2,
		                   		"usage_daily": 0.1,
		                   		"usage_weekly": 0.5,
		                   		"usage_monthly": 1.2,
		                   		"is_free_tier": true
		                   	}
		                   }
		                   """;

		SetupHttpResponse(HttpStatusCode.OK, jsonResponse);
		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		var result = await client.GetKeyInfoAsync("test-key", CancellationToken.None);

		result.Disabled.ShouldBeTrue();
		result.Limit.ShouldBeNull();
		result.LimitRemaining.ShouldBeNull();
		result.IsFreeTier.ShouldBeTrue();
		result.Usage.ShouldBe(1.2m);
	}

	[Fact]
	public async Task GetKeyInfoAsync_ThrowsNotAuthorized_On401()
	{
		SetupHttpResponse(HttpStatusCode.Unauthorized, "Unauthorized");
		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		await Should.ThrowAsync<OpenRouterNotAuthorizedException>(async () =>
			await client.GetKeyInfoAsync("bad-key", CancellationToken.None));
	}

	[Fact]
	public async Task GetKeyInfoAsync_ThrowsOpenRouterException_OnErrorJson()
	{
		var errorResponse = new ErrorResponse
		{
			Error = new ErrorDetails
			{
				Message = "Rate limit exceeded",
				Code = 429
			},
			UserId = "user"
		};

		SetupHttpResponse(HttpStatusCode.TooManyRequests, errorResponse);
		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		var ex = await Should.ThrowAsync<OpenRouterException>(async () =>
			await client.GetKeyInfoAsync("test-key", CancellationToken.None));

		ex.Message.ShouldContain("Rate limit exceeded");
	}

	[Fact]
	public async Task GetKeyInfoAsync_ThrowsOpenRouterException_WhenDataIsNull()
	{
		SetupHttpResponse(HttpStatusCode.OK, """{ "data": null }""");
		var client = new OpenRouterClient(httpClientFactoryMock.Object);

		var ex = await Should.ThrowAsync<OpenRouterException>(async () =>
			await client.GetKeyInfoAsync("test-key", CancellationToken.None));

		ex.Message.ShouldBe("Ошибка Open Router. Не удалось десериализовать ответ от API");
	}

	private void SetupHttpResponse(HttpStatusCode statusCode, object content)
	{
		var jsonContent = content is string str ? str : JsonSerializer.Serialize(content);

		httpMessageHandlerMock
			.Protected()
			.Setup<Task<HttpResponseMessage>>(
				"SendAsync",
				ItExpr.IsAny<HttpRequestMessage>(),
				ItExpr.IsAny<CancellationToken>()
			)
			.ReturnsAsync(new HttpResponseMessage
			{
				StatusCode = statusCode,
				Content = new StringContent(jsonContent)
			});
	}
}