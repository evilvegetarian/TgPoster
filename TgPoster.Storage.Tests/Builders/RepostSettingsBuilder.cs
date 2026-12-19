using Bogus;
using Shared.Enums;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Tests.Builders;

internal sealed class RepostSettingsBuilder
{
	private static readonly Faker faker = FakerProvider.Instance;

	private readonly PosterContext context;
	private readonly RepostSettings settings;

	public RepostSettingsBuilder(PosterContext context)
	{
		this.context = context;
		var schedule = new ScheduleBuilder(context).Create();
		settings = new RepostSettings
		{
			Id = Guid.NewGuid(),
			UserId = schedule.UserId,
			ScheduleId = schedule.Id,
			TelegramSessionId = new TelegramSessionBuilder(context).Create().Id,
			IsActive = true
		};
	}

	public RepostSettings Build() => settings;

	public RepostSettings Create()
	{
		context.Add(settings);
		context.SaveChanges();
		return settings;
	}

	public async Task<RepostSettings> CreateAsync(CancellationToken ct = default)
	{
		await context.AddAsync(settings, ct);
		await context.SaveChangesAsync(ct);
		return settings;
	}

	public RepostSettingsBuilder WithScheduleId(Guid scheduleId)
	{
		settings.ScheduleId = scheduleId;
		var ownerId = context.Schedules
			.Where(x => x.Id == scheduleId)
			.Select(x => x.UserId)
			.FirstOrDefault();
		if (ownerId != Guid.Empty)
		{
			settings.UserId = ownerId;
		}

		return this;
	}

	public RepostSettingsBuilder WithSchedule(Schedule schedule)
	{
		settings.ScheduleId = schedule.Id;
		settings.Schedule = schedule;
		settings.UserId = schedule.UserId;
		return this;
	}

	public RepostSettingsBuilder WithoutSchedule(Guid userId, string name = "Посев")
	{
		settings.ScheduleId = null;
		settings.Schedule = null;
		settings.UserId = userId;
		settings.Name = name;
		settings.SourceMode = RepostSourceMode.MediaPoolOnly;
		return this;
	}

	public RepostSettingsBuilder WithUserId(Guid userId)
	{
		settings.UserId = userId;
		return this;
	}

	public RepostSettingsBuilder WithSourceMode(RepostSourceMode sourceMode)
	{
		settings.SourceMode = sourceMode;
		return this;
	}

	public RepostSettingsBuilder WithTelegramSessionId(Guid telegramSessionId)
	{
		settings.TelegramSessionId = telegramSessionId;
		return this;
	}

	public RepostSettingsBuilder WithTelegramSession(TelegramSession session)
	{
		settings.TelegramSessionId = session.Id;
		settings.TelegramSession = session;
		return this;
	}

	public RepostSettingsBuilder WithIsActive(bool isActive)
	{
		settings.IsActive = isActive;
		return this;
	}

	public RepostSettingsBuilder WithDefaultSettings(
		int delayMinSeconds,
		int delayMaxSeconds,
		int repostEveryNth,
		int skipProbability,
		int? maxRepostsPerDay,
		bool dropAuthor = false,
		bool dropMediaCaptions = false
	)
	{
		settings.DefaultDelayMinSeconds = delayMinSeconds;
		settings.DefaultDelayMaxSeconds = delayMaxSeconds;
		settings.DefaultRepostEveryNth = repostEveryNth;
		settings.DefaultSkipProbability = skipProbability;
		settings.DefaultMaxRepostsPerDay = maxRepostsPerDay;
		settings.DefaultDropAuthor = dropAuthor;
		settings.DefaultDropMediaCaptions = dropMediaCaptions;
		return this;
	}
}