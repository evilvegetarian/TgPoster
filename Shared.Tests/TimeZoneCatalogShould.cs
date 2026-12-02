using Shared.Utilities;
using Shouldly;

namespace Shared.Tests;

public sealed class TimeZoneCatalogShould
{
	[Fact]
	public void ResolveAllPresetTimeZones()
	{
		foreach (var preset in TimeZoneCatalog.Presets)
		{
			var resolved = TimeZoneCatalog.TryResolveTimeZone(preset.IanaId, out _, out var canonical);

			resolved.ShouldBeTrue($"Не удалось разрешить часовой пояс {preset.IanaId} ({preset.City})");
			canonical.ShouldBe(preset.IanaId);
		}
	}

	[Fact]
	public void FormatLabelWithDstAwareness()
	{
		var winter = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
		var summer = new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero);

		TimeZoneCatalog.FormatLabel("Europe/Berlin", winter).ShouldBe("Берлин (UTC+1)");
		TimeZoneCatalog.FormatLabel("Europe/Berlin", summer).ShouldBe("Берлин (UTC+2)");
		TimeZoneCatalog.FormatLabel("America/New_York", winter).ShouldBe("Нью-Йорк (UTC-5)");
		TimeZoneCatalog.FormatLabel("America/New_York", summer).ShouldBe("Нью-Йорк (UTC-4)");
		TimeZoneCatalog.FormatLabel("UTC", winter).ShouldBe("UTC");
	}

	[Fact]
	public void FormatDateTimeWithDstAwareness()
	{
		var winterUtc = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
		var summerUtc = new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero);

		TimeZoneCatalog.FormatDateTime(winterUtc, "Europe/Berlin").ShouldBe("15.01.2026 13:00 (UTC+1)");
		TimeZoneCatalog.FormatDateTime(summerUtc, "Europe/Berlin").ShouldBe("15.07.2026 14:00 (UTC+2)");
	}

	[Theory]
	[InlineData("UTC", true, "UTC")]
	[InlineData("Europe/Berlin", true, "Europe/Berlin")]
	[InlineData("america/new_york", true, "America/New_York")]
	[InlineData("Москва", true, "Europe/Moscow")]
	[InlineData("мск", true, "Europe/Moscow")]
	[InlineData("Екатеринбург", true, "Asia/Yekaterinburg")]
	[InlineData("екб", true, "Asia/Yekaterinburg")]
	[InlineData("Берлин", true, "Europe/Berlin")]
	[InlineData("London", true, "Europe/London")]
	[InlineData("New York", true, "America/New_York")]
	[InlineData("Токио", true, "Asia/Tokyo")]
	[InlineData("мск+2", true, "Asia/Yekaterinburg")]
	[InlineData("msk-1", true, "Europe/Kaliningrad")]
	[InlineData("+3", true, "Europe/Moscow")]
	[InlineData("-5", true, "America/New_York")]
	[InlineData("+5:30", true, "Asia/Kolkata")]
	[InlineData("неизвестный", false, "")]
	[InlineData("+25", false, "")]
	[InlineData("Invalid/Zone", false, "")]
	public void ParseInputIntoCanonicalIanaId(string input, bool expectedSuccess, string expectedIanaId)
	{
		var ok = TimeZoneCatalog.TryParseInput(input, out var ianaId);

		ok.ShouldBe(expectedSuccess);
		if (expectedSuccess)
		{
			ianaId.ShouldBe(expectedIanaId);
		}
	}
}
