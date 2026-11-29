using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TgPoster.Worker.Domain.UseCases.BotInbox;

namespace TgPoster.Worker.Domain.Tests.BotInbox;

public sealed class BotMediaGroupBufferShould : IDisposable
{
	private readonly BotMediaGroupBuffer sut = new(
		NullLogger<BotMediaGroupBuffer>.Instance,
		TimeSpan.FromMilliseconds(80));

	public void Dispose() => sut.Dispose();

	[Fact]
	public async Task GroupMessagesByMediaGroupIdAndOrderByMessageId()
	{
		var botId = Guid.NewGuid();
		List<IReadOnlyList<Message>> batches = [];
		var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Func<IReadOnlyList<Message>, CancellationToken, Task> onReady = (messages, _) =>
		{
			batches.Add(messages);
			completed.TrySetResult();
			return Task.CompletedTask;
		};

		sut.Add(botId, CreateGroupMessage(20, 100, "grp-1"), onReady);
		sut.Add(botId, CreateGroupMessage(10, 100, "grp-1"), onReady);

		await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));

		var batch = batches.ShouldHaveSingleItem();
		batch.Select(m => m.Id).ShouldBe([10, 20]);
	}

	[Fact]
	public async Task FlushDifferentMediaGroupsIndependently()
	{
		var botId = Guid.NewGuid();
		List<string> flushedGroupIds = [];
		var sync = new object();
		var twoDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Func<IReadOnlyList<Message>, CancellationToken, Task> onReady = (messages, _) =>
		{
			lock (sync)
			{
				flushedGroupIds.Add(messages[0].MediaGroupId!);
				if (flushedGroupIds.Count == 2)
				{
					twoDone.TrySetResult();
				}
			}

			return Task.CompletedTask;
		};

		sut.Add(botId, CreateGroupMessage(1, 100, "grp-a"), onReady);
		sut.Add(botId, CreateGroupMessage(2, 100, "grp-b"), onReady);

		await twoDone.Task.WaitAsync(TimeSpan.FromSeconds(5));

		flushedGroupIds.ShouldBe(["grp-a", "grp-b"], ignoreOrder: true);
	}

	private static Message CreateGroupMessage(int messageId, long chatId, string mediaGroupId) => new()
	{
		Id = messageId,
		Chat = new Chat { Id = chatId, Type = ChatType.Private },
		MediaGroupId = mediaGroupId
	};
}
