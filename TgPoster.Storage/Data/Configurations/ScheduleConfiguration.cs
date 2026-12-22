using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shared.Enums;
using Shared.Utilities;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal class ScheduleConfiguration : BaseEntityConfiguration<Schedule>
{
	public override void Configure(EntityTypeBuilder<Schedule> builder)
	{
		base.Configure(builder);

		builder.Property(x => x.UserId)
			.IsRequired();

		builder.Property(x => x.Name)
			.HasMaxLength(100)
			.IsRequired();

		builder.Property(x => x.ChannelId)
			.HasMaxLength(15)
			.IsRequired();

		builder.Property(x => x.ChannelName)
			.HasMaxLength(50)
			.IsRequired();

		builder.HasOne(x => x.User)
			.WithMany(x => x.Schedules)
			.HasForeignKey(x => x.UserId);

		builder.Property(x => x.TelegramBotId)
			.IsRequired();

		builder.Property(x => x.IsActive)
			.HasDefaultValue(true);

		builder.Property(x => x.SignatureFooter)
			.HasMaxLength(1024);

		builder.Property(x => x.SignatureEnabled)
			.HasDefaultValue(false);

		builder.Property(x => x.TranslationLanguage).HasMaxLength(2);
		builder.Property(x => x.TranslationSeparator)
			.HasMaxLength(100)
			.HasDefaultValue(PostSignatureComposer.DefaultTranslationSeparator);

		builder.Property(x => x.TimeJitterMinutes)
			.HasDefaultValue(0);

		builder.Property(x => x.TimeZoneId)
			.HasMaxLength(TimeZoneCatalog.MaxTimeZoneIdLength)
			.HasDefaultValue(TimeZoneCatalog.DefaultTimeZoneId)
			.IsRequired();

		builder.Property(x => x.ReactionMode)
			.HasConversion<string>()
			.HasMaxLength(50)
			.HasDefaultValue(ScheduleReactionMode.Off)
			.IsRequired();

		builder.Property(x => x.ReactionEmojis)
			.HasDefaultValueSql("'{}'::text[]")
			.IsRequired();

		builder.HasOne(x => x.TelegramBot)
			.WithMany(x => x.Schedules)
			.HasForeignKey(x => x.TelegramBotId);

		builder.HasOne(x => x.PromptSetting)
			.WithOne(x => x.Schedule);

		builder.HasOne(x => x.OpenRouterSetting)
			.WithOne(x => x.Schedule);

		builder.HasOne(x => x.YouTubeAccount)
			.WithMany(x => x.Schedules)
			.HasForeignKey(x => x.YouTubeAccountId)
			.OnDelete(DeleteBehavior.SetNull);

		builder.HasMany(x => x.RepostSettings)
			.WithOne(x => x.Schedule)
			.HasForeignKey(x => x.ScheduleId)
			.OnDelete(DeleteBehavior.SetNull);
	}
}