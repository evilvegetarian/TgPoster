using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using Shouldly;
using TgPoster.API.Domain.Services;
using TgPoster.Storage.Data;
using TgPoster.Storage.Storages;
using TgPoster.Storage.Tests.Builders;

namespace TgPoster.Storage.Tests.Tests;

public class CreateMessageStorageShould(StorageTestFixture fixture) : IClassFixture<StorageTestFixture>
{
	private readonly PosterContext context = fixture.GetDbContext();
	private readonly CreateMessageStorage sut = new(fixture.GetDbContext(), new GuidFactory());

	[Fact]
	public async Task PreserveTranslationSettings_WhenScheduleChangesAfterCreation()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();
		var ct = CancellationToken.None;
		var time = DateTimeOffset.UtcNow.AddHours(1);
		var first = await sut.CreateMessagesAsync(schedule.Id, "One", time, [], true, null, ct);
		schedule.TranslationLanguage = "ru";
		schedule.TranslationSeparator = "";
		await context.SaveChangesAsync(ct);
		var second = await sut.CreateMessagesAsync(schedule.Id, "Two", time.AddHours(1), [], true, null, ct);

		schedule.TranslationLanguage = "de";
		schedule.TranslationSeparator = "• • •";
		await context.SaveChangesAsync(ct);

		(await sut.NeedsTranslationAsync(first, schedule.UserId, ct)).ShouldBeFalse();
		(await sut.NeedsTranslationAsync(second, schedule.UserId, ct)).ShouldBeTrue();
		(await sut.NeedsTranslationAsync(second, Guid.NewGuid(), ct)).ShouldBeFalse();
		var stored = await context.Messages.AsNoTracking().SingleAsync(m => m.Id == second, ct);
		stored.TranslationLanguage.ShouldBe("ru");
		stored.TranslationSeparator.ShouldBe("");
		stored.TranslationStatus.ShouldBe(MessageTranslationStatus.Pending);
	}

	[Theory]
	[InlineData("Hello", MessageTranslationStatus.Pending, "Привет")]
	[InlineData("Goodbye", MessageTranslationStatus.Pending, null)]
	[InlineData("Hello", MessageTranslationStatus.Ready, "Вручную")]
	public async Task SaveOnlyCurrentTranslation_WhenBackgroundTaskCompletes(
		string currentText, MessageTranslationStatus status, string? expected)
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();
		schedule.TranslationLanguage = "ru";
		await context.SaveChangesAsync();
		var ct = CancellationToken.None;
		var id = await sut.CreateMessagesAsync(schedule.Id, "Hello", DateTimeOffset.UtcNow.AddHours(1), [], true, null, ct);
		await using var workerContext = fixture.GetDbContext();
		var worker = new GenerateMessageAiContentConsumerStorage(workerContext);
		var source = await worker.GetPendingTranslationAsync(id, ct);
		source.ShouldNotBeNull();
		var message = await context.Messages.SingleAsync(m => m.Id == id, ct);
		message.TextMessage = currentText;
		message.TranslationStatus = status;
		message.TranslatedText = status == MessageTranslationStatus.Ready ? "Вручную" : null;
		await context.SaveChangesAsync(ct);

		await worker.SaveTranslationIfUnchangedAsync(source, "Привет", MessageTranslationStatus.Ready, ct);

		await context.Entry(message).ReloadAsync(ct);
		message.TextMessage.ShouldBe(currentText);
		message.TranslatedText.ShouldBe(expected);
	}

	[Fact]
	public async Task ExistScheduleAsync_WithExistingSchedule_ShouldReturnTrue()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();

		var result = await sut.ExistScheduleAsync(schedule.UserId, schedule.Id, CancellationToken.None);

		result.ShouldBeTrue();
	}

	[Fact]
	public async Task ExistScheduleAsync_WithNonExistingSchedule_ShouldReturnFalse()
	{
		var user = await new UserBuilder(context).CreateAsync();
		var nonExistingScheduleId = Guid.NewGuid();

		var result = await sut.ExistScheduleAsync(user.Id, nonExistingScheduleId, CancellationToken.None);

		result.ShouldBeFalse();
	}

	[Fact]
	public async Task ExistScheduleAsync_WithWrongUserId_ShouldReturnFalse()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();
		var wrongUserId = Guid.NewGuid();

		var result = await sut.ExistScheduleAsync(wrongUserId, schedule.Id, CancellationToken.None);

		result.ShouldBeFalse();
	}

	[Fact]
	public async Task GetTelegramBotAsync_WithExistingSchedule_ShouldReturnTelegramBot()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();

		var result = await sut.GetTelegramBotAsync(schedule.Id, schedule.UserId, CancellationToken.None);

		result.ShouldNotBeNull();
		result.ApiTelegram.ShouldNotBeNullOrEmpty();
		result.ChatId.ShouldNotBe(0);
	}

	[Fact]
	public async Task GetTelegramBotAsync_WithNonExistingSchedule_ShouldReturnNull()
	{
		var user = await new UserBuilder(context).CreateAsync();
		var nonExistingScheduleId = Guid.NewGuid();

		var result = await sut.GetTelegramBotAsync(nonExistingScheduleId, user.Id, CancellationToken.None);

		result.ShouldBeNull();
	}

	[Fact]
	public async Task GetTelegramBotAsync_WithWrongUserId_ShouldReturnNull()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();
		var wrongUserId = Guid.NewGuid();

		var result = await sut.GetTelegramBotAsync(schedule.Id, wrongUserId, CancellationToken.None);

		result.ShouldBeNull();
	}

	[Fact]
	public async Task CreateMessagesAsync_WithValidData_ShouldCreateMessage()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();
		var text = "Test message";
		var time = DateTimeOffset.UtcNow.AddHours(1);
		var files = new List<MediaFileResult>
		{
			new() { FileId = "file1", MimeType = "image/jpeg" },
			new() { FileId = "file2", MimeType = "video/mp4" }
		};

		var messageId = await sut.CreateMessagesAsync(schedule.Id, text, time, files, true, null, CancellationToken.None);

		messageId.ShouldNotBe(Guid.Empty);

		var createdMessage = await context.Messages
			.Include(x => x.MessageFiles)
			.FirstOrDefaultAsync(x => x.Id == messageId);

		createdMessage.ShouldNotBeNull();
		createdMessage.ScheduleId.ShouldBe(schedule.Id);
		createdMessage.TextMessage.ShouldBe(text);
		createdMessage.MessageFiles.Count.ShouldBe(2);
		createdMessage.MessageFiles.ShouldContain(x => x.TgFileId == "file1" && x.ContentType == "image/jpeg");
		createdMessage.MessageFiles.ShouldContain(x => x.TgFileId == "file2" && x.ContentType == "video/mp4");
	}

	[Fact]
	public async Task CreateMessagesAsync_WithoutFiles_ShouldCreateMessageWithoutFiles()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();
		var text = "Test message without files";
		var time = DateTimeOffset.UtcNow.AddHours(1);
		var files = new List<MediaFileResult>();

		var messageId = await sut.CreateMessagesAsync(schedule.Id, text, time, files, true, null, CancellationToken.None);

		messageId.ShouldNotBe(Guid.Empty);

		var createdMessage = await context.Messages
			.Include(x => x.MessageFiles)
			.FirstOrDefaultAsync(x => x.Id == messageId);

		createdMessage.ShouldNotBeNull();
		createdMessage.ScheduleId.ShouldBe(schedule.Id);
		createdMessage.TextMessage.ShouldBe(text);
		//createdMessage.TimePosting.ShouldBe(time);
		createdMessage.MessageFiles.ShouldBeEmpty();
	}

	[Fact]
	public async Task CreateMessagesAsync_WithoutText_ShouldCreateMessageWithoutText()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();
		var time = DateTimeOffset.UtcNow.AddHours(1);
		var files = new List<MediaFileResult>
		{
			new() { FileId = "file1", MimeType = "image/jpeg" }
		};

		var messageId = await sut.CreateMessagesAsync(schedule.Id, null, time, files, true, null, CancellationToken.None);

		messageId.ShouldNotBe(Guid.Empty);

		var createdMessage = await context.Messages
			.Include(x => x.MessageFiles)
			.FirstOrDefaultAsync(x => x.Id == messageId);

		createdMessage.ShouldNotBeNull();
		createdMessage.ScheduleId.ShouldBe(schedule.Id);
		createdMessage.TextMessage.ShouldBeNull();
		createdMessage.MessageFiles.Count.ShouldBe(1);
	}

	[Fact]
	public async Task CreateMessagesAsync_ShouldSaveVerifiedMessage()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync();

		var messageId = await sut.CreateMessagesAsync(
			schedule.Id,
			"Manual message",
			DateTimeOffset.UtcNow.AddHours(1),
			[],
			true,
			null,
			CancellationToken.None);

		var createdMessage = await context.Messages
			.AsNoTracking()
			.SingleAsync(x => x.Id == messageId);
		createdMessage.IsVerified.ShouldBeTrue();
	}
}