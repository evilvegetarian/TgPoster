using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shared.Enums;
using Shared.Utilities;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal sealed class RepostSettingsConfiguration : BaseEntityConfiguration<RepostSettings>
{
	public override void Configure(EntityTypeBuilder<RepostSettings> builder)
	{
		base.Configure(builder);

		builder.Property(x => x.UserId)
			.IsRequired();

		builder.Property(x => x.ScheduleId)
			.IsRequired(false);

		builder.Property(x => x.Name)
			.HasMaxLength(200);

		builder.Property(x => x.SourceMode)
			.HasConversion<string>()
			.HasMaxLength(50)
			.HasDefaultValue(RepostSourceMode.ScheduleOnly)
			.IsRequired();

		builder.Property(x => x.TelegramSessionId)
			.IsRequired();

		builder.Property(x => x.IsActive)
			.HasDefaultValue(true);

		builder.Property(x => x.PoolIntervalMinMinutes)
			.HasDefaultValue(15);

		builder.Property(x => x.PoolIntervalMaxMinutes)
			.HasDefaultValue(45);

		builder.Property(x => x.PoolRepeatMode)
			.HasConversion<string>()
			.HasMaxLength(50)
			.HasDefaultValue(RepostPoolRepeatMode.CycleLeastRecent)
			.IsRequired();

		builder.Property(x => x.PoolRepeatCooldownDays)
			.HasDefaultValue(7);

		builder.Property(x => x.ActiveHoursStart)
			.HasDefaultValue(new TimeOnly(9, 0));

		builder.Property(x => x.ActiveHoursEnd)
			.HasDefaultValue(new TimeOnly(22, 0));

		builder.Property(x => x.TimeZoneId)
			.HasMaxLength(TimeZoneCatalog.MaxTimeZoneIdLength)
			.HasDefaultValue(TimeZoneCatalog.DefaultTimeZoneId)
			.IsRequired();

		builder.Property(x => x.DefaultDelayMinSeconds)
			.HasDefaultValue(0);

		builder.Property(x => x.DefaultDelayMaxSeconds)
			.HasDefaultValue(0);

		builder.Property(x => x.DefaultRepostEveryNth)
			.HasDefaultValue(1);

		builder.Property(x => x.DefaultSkipProbability)
			.HasDefaultValue(0);

		builder.Property(x => x.DefaultDropAuthor)
			.HasDefaultValue(false);

		builder.Property(x => x.DefaultDropMediaCaptions)
			.HasDefaultValue(false);

		builder.Property(x => x.DefaultRemoveSignature)
			.HasDefaultValue(false);

		builder.Property(x => x.DefaultRemoveLinks)
			.HasDefaultValue(false);

		builder.Property(x => x.DefaultSourceModeOverride)
			.HasConversion<string>()
			.HasMaxLength(50);

		builder.HasIndex(x => x.UserId);

		builder.HasOne(x => x.User)
			.WithMany()
			.HasForeignKey(x => x.UserId)
			.OnDelete(DeleteBehavior.Cascade);

		builder.HasOne(x => x.Schedule)
			.WithMany(x => x.RepostSettings)
			.HasForeignKey(x => x.ScheduleId)
			.OnDelete(DeleteBehavior.SetNull);

		builder.HasOne(x => x.TelegramSession)
			.WithMany()
			.HasForeignKey(x => x.TelegramSessionId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasMany(x => x.Destinations)
			.WithOne(x => x.RepostSettings)
			.HasForeignKey(x => x.RepostSettingsId)
			.OnDelete(DeleteBehavior.Cascade);

		builder.HasMany(x => x.PromoItems)
			.WithOne(x => x.RepostSettings)
			.HasForeignKey(x => x.RepostSettingsId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}