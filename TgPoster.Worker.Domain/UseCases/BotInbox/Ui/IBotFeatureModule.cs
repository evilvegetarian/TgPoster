using Telegram.Bot;
using Telegram.Bot.Types;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

internal sealed record BotCallbackContext(
	ITelegramBotClient BotClient,
	BotPollingTarget Bot,
	BotActor Actor,
	CallbackQuery Callback,
	long ChatId,
	int MessageId,
	BotCallbackData Data
);

internal sealed record BotInputContext(
	ITelegramBotClient BotClient,
	BotPollingTarget Bot,
	BotActor Actor,
	Message Message,
	BotConversationState State
);

internal sealed record BotMediaInputContext(
	ITelegramBotClient BotClient,
	BotPollingTarget Bot,
	BotActor Actor,
	IReadOnlyList<Message> Messages,
	BotConversationState State
);

internal interface IBotCallbackModule
{
	string RoutePrefix { get; }

	Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct);
}

internal interface IBotInputHandler
{
	string InputKey { get; }

	Task HandleInputAsync(BotInputContext ctx, CancellationToken ct);
}

internal interface IBotMediaInputHandler
{
	string InputKey { get; }

	Task HandleMediaInputAsync(BotMediaInputContext ctx, CancellationToken ct);
}
