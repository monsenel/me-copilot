using ME.Copilot.Core.Dates;
using Xunit;

namespace ME.Copilot.Tests.Dates;

public sealed class JalaliDateRangeParserTests
{
    private static readonly DateTime FixedUtcNow = new(2026, 3, 25, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void FormatJalaliDate_ConvertsUtcToTehranJalaliDate()
    {
        // 2026-03-20T20:30:00Z is 2026-03-21 00:00:00 Tehran (1405/01/01)
        var tehranMidnightNowruz = new DateTime(2026, 3, 20, 20, 30, 0, DateTimeKind.Utc);
        var oneSecondBeforeNowruz = new DateTime(2026, 3, 20, 20, 29, 59, DateTimeKind.Utc);

        Assert.Equal("1405/01/01", JalaliDateRangeParser.FormatJalaliDate(tehranMidnightNowruz));
        Assert.Equal("1404/12/29", JalaliDateRangeParser.FormatJalaliDate(oneSecondBeforeNowruz));
    }

    [Fact]
    public void FormatJalaliDate_UnspecifiedKind_TreatedAsUtc()
    {
        var unspecified = new DateTime(2026, 3, 21, 0, 0, 0, DateTimeKind.Unspecified);

        Assert.Equal("1405/01/01", JalaliDateRangeParser.FormatJalaliDate(unspecified));
    }

    [Fact]
    public void TryParseRange_BothNull_DefaultsToLast14Days()
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            null, null, FixedUtcNow, out var startUtc, out var endUtcExclusive, out var label);

        Assert.True(ok);
        Assert.Equal(TimeSpan.FromDays(14), endUtcExclusive - startUtc);
        Assert.Equal(DateTimeKind.Utc, startUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, endUtcExclusive.Kind);
        Assert.Equal(
            $"{JalaliDateRangeParser.FormatJalaliDate(FixedUtcNow.AddDays(-13))} - {JalaliDateRangeParser.FormatJalaliDate(FixedUtcNow)}",
            label);
    }

    [Fact]
    public void TryParseRange_OnlyFromProvided_DefaultsToToday()
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            "1405/01/01", null, FixedUtcNow, out var startUtc, out var endUtcExclusive, out var label);

        Assert.True(ok);
        Assert.Equal(new DateTime(2026, 3, 20, 20, 30, 0, DateTimeKind.Utc), startUtc);
        Assert.Equal(new DateTime(2026, 3, 25, 20, 30, 0, DateTimeKind.Utc), endUtcExclusive);
        Assert.Equal("1405/01/01 - 1405/01/05", label);
    }

    [Fact]
    public void TryParseRange_ExplicitJalaliWithSlashAndDashAndPersianDigits_ParsesCorrectly()
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            "۱۴۰۵/۰۱/۰۱", "١٤٠٥-٠١-٠٣", FixedUtcNow, out var startUtc, out var endUtcExclusive, out var label);

        Assert.True(ok);
        Assert.Equal(new DateTime(2026, 3, 20, 20, 30, 0, DateTimeKind.Utc), startUtc);
        Assert.Equal(new DateTime(2026, 3, 23, 20, 30, 0, DateTimeKind.Utc), endUtcExclusive);
        Assert.Equal("1405/01/01 - 1405/01/03", label);
    }

    [Fact]
    public void TryParseRange_PersianMonthNamesWithYearAndArabicLetters_ParsesCorrectly()
    {
        // Use Arabic Yeh (\u064A) and ZWNJ (\u200C) in month name
        var ok = JalaliDateRangeParser.TryParseRange(
            "1 فروردين 1405", "10 ارديبهشت 1405", FixedUtcNow, out var startUtc, out var endUtcExclusive, out var label);

        Assert.True(ok);
        Assert.Equal("1405/01/01 - 1405/02/10", label);
        Assert.Equal(TimeSpan.FromDays(41), endUtcExclusive - startUtc);
    }

    [Fact]
    public void TryParseRange_MonthNamesWithoutYear_InfersYearAcrossYearBoundary()
    {
        // FixedUtcNow is in Jalali year 1405 (1405/01/05).
        // "20 اسفند" to "5 فروردین" -> toYear = 1405, fromYear = 1404.
        var ok = JalaliDateRangeParser.TryParseRange(
            "20 اسفند", "5 فروردین", FixedUtcNow, out var startUtc, out var endUtcExclusive, out var label);

        Assert.True(ok);
        Assert.Equal("1404/12/20 - 1405/01/05", label);
        Assert.True(endUtcExclusive > startUtc);
    }

    [Fact]
    public void TryParseRange_FromHasYearAndToOmitsYearAcrossBoundary_AdvancesToYear()
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            "25 اسفند 1404", "3 فروردین", FixedUtcNow, out _, out _, out var label);

        Assert.True(ok);
        Assert.Equal("1404/12/25 - 1405/01/03", label);
    }

    [Fact]
    public void TryParseRange_GregorianSeparated_ReturnsGregorianLabelAndTehranMidnightUtc()
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            "2026-03-01", "2026/03/05", FixedUtcNow, out var startUtc, out var endUtcExclusive, out var label);

        Assert.True(ok);
        Assert.Equal(new DateTime(2026, 2, 28, 20, 30, 0, DateTimeKind.Utc), startUtc);
        Assert.Equal(new DateTime(2026, 3, 5, 20, 30, 0, DateTimeKind.Utc), endUtcExclusive);
        Assert.Equal("2026-03-01 - 2026-03-05", label);
    }

    [Fact]
    public void TryParseRange_IsoDateTimeInputs_ParsesAsGregorianTehranDates()
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            "2026-03-01T10:00:00Z", "2026-03-02T12:00:00Z", FixedUtcNow,
            out var startUtc, out var endUtcExclusive, out var label);

        Assert.True(ok);
        Assert.Equal("2026-03-01 - 2026-03-02", label);
        Assert.Equal(TimeSpan.FromDays(2), endUtcExclusive - startUtc);
    }

    [Fact]
    public void TryParseRange_MixedJalaliAndGregorian_ReturnsFalse()
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            "1405/01/01", "2026-03-25", FixedUtcNow, out _, out _, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryParseRange_InvertedRange_ReturnsFalse()
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            "1405/01/10", "1405/01/05", FixedUtcNow, out _, out _, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryParseRange_Exceeds366Days_ReturnsFalse()
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            "2025-01-01", "2026-01-05", FixedUtcNow, out _, out _, out _);

        Assert.False(ok);
    }

    [Theory]
    [InlineData("1404/12/30", "1405/01/01")] // 1404 is not a leap year (Esfand has 29 days)
    [InlineData("1405/13/01", "1405/13/02")] // invalid month
    [InlineData("2026-02-30", "2026-03-01")] // invalid Gregorian day
    [InlineData("1800-01-01", "1800-01-02")] // Gregorian year < 1900
    [InlineData("10 ناهید", "12 ناهید")] // unknown month name
    [InlineData("not-a-date", "2026-03-01")] // garbage
    public void TryParseRange_InvalidInputs_ReturnsFalse(string from, string to)
    {
        var ok = JalaliDateRangeParser.TryParseRange(
            from, to, FixedUtcNow, out _, out _, out _);

        Assert.False(ok);
    }
}
