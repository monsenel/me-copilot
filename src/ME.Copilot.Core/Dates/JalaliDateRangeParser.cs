using System.Globalization;
using System.Text.RegularExpressions;

namespace ME.Copilot.Core.Dates;

/// <summary>
/// Deterministic Jalali/Gregorian date-range parser. All bounds are UTC half-open intervals
/// [StartUtc, EndUtcExclusive) computed from Tehran midnight (UTC+03:30) using <see cref="PersianCalendar"/>.
/// </summary>
public static class JalaliDateRangeParser
{
    private static readonly TimeSpan TehranOffset = TimeSpan.FromMinutes(210);
    private static readonly PersianCalendar Persian = new();
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly string[] MonthNames =
    [
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند",
    ];

    private static readonly Regex JalaliOrGregorianSeparated = new(
        @"^(\d{4})[/-](\d{1,2})[/-](\d{1,2})$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex MonthNamePattern = new(
        @"^(\d{1,2})\s*([^\d\s]+)(?:\s*(\d{4}))?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex IsoDateTimePrefix = new(
        @"^\d{4}-\d{2}-\d{2}[T\s]", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool TryParseRange(
        string? fromInput,
        string? toInput,
        DateTime utcNow,
        out DateTime startUtc,
        out DateTime endUtcExclusive,
        out string normalizedLabel)
    {
        startUtc = default;
        endUtcExclusive = default;
        normalizedLabel = string.Empty;

        var hasFrom = !string.IsNullOrWhiteSpace(fromInput);
        var hasTo = !string.IsNullOrWhiteSpace(toInput);
        if (!hasFrom && !hasTo)
        {
            fromInput = FormatJalaliDate(utcNow.AddDays(-13));
            toInput = FormatJalaliDate(utcNow);
            hasFrom = hasTo = true;
        }
        else if (!hasTo)
        {
            toInput = FormatJalaliDate(utcNow);
            hasTo = true;
        }
        else if (!hasFrom)
        {
            fromInput = FormatJalaliDate(utcNow.AddDays(-13));
            hasFrom = true;
        }

        if (!hasFrom || !hasTo)
            return false;

        if (!TryParseSingle(fromInput!, utcNow, out var fromPart, out var fromIsGregorian, out var fromGregorian)
            || !TryParseSingle(toInput!, utcNow, out var toPart, out var toIsGregorian, out var toGregorian))
            return false;

        if (fromIsGregorian || toIsGregorian)
        {
            if (!fromIsGregorian || !toIsGregorian)
                return false;

            var fromDate = fromGregorian;
            var toDate = toGregorian;
            return BuildRange(fromDate, toDate, jalaliLabel: false, out startUtc, out endUtcExclusive, out normalizedLabel);
        }

        var currentJalaliYear = GetTehranJalaliDate(utcNow).Year;
        int toYear;
        int fromYear;

        if (toPart.Year.HasValue)
        {
            toYear = toPart.Year.Value;
        }
        else if (fromPart.Year.HasValue)
        {
            toYear = fromPart.Year.Value;
            if (toPart.Month < fromPart.Month || (toPart.Month == fromPart.Month && toPart.Day < fromPart.Day))
                toYear += 1;
        }
        else
        {
            toYear = currentJalaliYear;
        }

        if (fromPart.Year.HasValue)
        {
            fromYear = fromPart.Year.Value;
        }
        else
        {
            fromYear = toYear;
            if (fromPart.Month > toPart.Month || (fromPart.Month == toPart.Month && fromPart.Day > toPart.Day))
                fromYear -= 1;
        }

        if (!TryCreateJalali(fromYear, fromPart.Month, fromPart.Day, out var fromJalali)
            || !TryCreateJalali(toYear, toPart.Month, toPart.Day, out var toJalali))
            return false;

        return BuildRange(fromJalali, toJalali, jalaliLabel: true, out startUtc, out endUtcExclusive, out normalizedLabel);
    }

    public static string FormatJalaliDate(DateTime utcDate)
    {
        var utc = utcDate.Kind switch
        {
            DateTimeKind.Utc => utcDate,
            DateTimeKind.Local => utcDate.ToUniversalTime(),
            _ => DateTime.SpecifyKind(utcDate, DateTimeKind.Utc),
        };
        var date = GetTehranJalaliDate(utc);
        return $"{date.Year:0000}/{date.Month:00}/{date.Day:00}";
    }

    private static bool BuildRange(
        DateOnly from,
        DateOnly to,
        bool jalaliLabel,
        out DateTime startUtc,
        out DateTime endUtcExclusive,
        out string normalizedLabel)
    {
        startUtc = default;
        endUtcExclusive = default;
        normalizedLabel = string.Empty;

        if (from > to)
            return false;

        var start = ToTehranMidnightUtc(from);
        var endExclusive = ToTehranMidnightUtc(to).AddDays(1);
        if ((endExclusive - start) > TimeSpan.FromDays(366))
            return false;

        startUtc = start;
        endUtcExclusive = endExclusive;
        normalizedLabel = jalaliLabel
            ? $"{FormatAsJalali(from)} - {FormatAsJalali(to)}"
            : $"{from:yyyy-MM-dd} - {to:yyyy-MM-dd}";
        return true;
    }

    private static string FormatAsJalali(DateOnly gregorianDate)
    {
        var date = new DateTime(gregorianDate.Year, gregorianDate.Month, gregorianDate.Day, 0, 0, 0, DateTimeKind.Unspecified);
        return $"{Persian.GetYear(date):0000}/{Persian.GetMonth(date):00}/{Persian.GetDayOfMonth(date):00}";
    }

    private static bool TryParseSingle(
        string input,
        DateTime utcNow,
        out DatePart part,
        out bool isGregorian,
        out DateOnly gregorianDate)
    {
        part = default;
        isGregorian = false;
        gregorianDate = default;

        var normalized = Normalize(input);
        if (string.IsNullOrWhiteSpace(normalized))
            return false;

        if (IsoDateTimePrefix.IsMatch(normalized)
            && DateTime.TryParse(normalized, Invariant, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedIso))
        {
            var tehran = DateTime.SpecifyKind(parsedIso.ToUniversalTime() + TehranOffset, DateTimeKind.Unspecified);
            isGregorian = true;
            gregorianDate = DateOnly.FromDateTime(tehran);
            return true;
        }

        var separated = JalaliOrGregorianSeparated.Match(normalized);
        if (separated.Success)
        {
            var year = int.Parse(separated.Groups[1].Value, Invariant);
            var month = int.Parse(separated.Groups[2].Value, Invariant);
            var day = int.Parse(separated.Groups[3].Value, Invariant);

            if (year >= 1700)
            {
                if (!TryCreateGregorian(year, month, day, out gregorianDate))
                    return false;
                isGregorian = true;
                return true;
            }

            part = new DatePart(year, month, day);
            return true;
        }

        var monthMatch = MonthNamePattern.Match(normalized);
        if (monthMatch.Success)
        {
            var day = int.Parse(monthMatch.Groups[1].Value, Invariant);
            var monthName = monthMatch.Groups[2].Value;
            var monthIndex = Array.IndexOf(MonthNames, monthName);
            if (monthIndex < 0)
                return false;

            int? year = monthMatch.Groups[3].Success
                ? int.Parse(monthMatch.Groups[3].Value, Invariant)
                : null;
            part = new DatePart(year, monthIndex + 1, day);
            return true;
        }

        // A bare Jalali date is never matched here; reject anything else cleanly.
        _ = utcNow;
        return false;
    }

    private static bool TryCreateJalali(int year, int month, int day, out DateOnly date)
    {
        date = default;
        if (year < 1 || year > 9378 || month is < 1 or > 12 || day < 1)
            return false;

        try
        {
            var dt = Persian.ToDateTime(year, month, day, 0, 0, 0, 0);
            if (Persian.GetYear(dt) != year || Persian.GetMonth(dt) != month || Persian.GetDayOfMonth(dt) != day)
                return false;
            date = DateOnly.FromDateTime(dt);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static bool TryCreateGregorian(int year, int month, int day, out DateOnly date)
    {
        date = default;
        if (year < 1900 || year > 2200 || month is < 1 or > 12 || day < 1)
            return false;

        try
        {
            date = new DateOnly(year, month, day);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static DateOnly GetTehranJalaliDate(DateTime utc)
    {
        var tehran = DateTime.SpecifyKind(utc + TehranOffset, DateTimeKind.Unspecified);
        return new DateOnly(
            Persian.GetYear(tehran),
            Persian.GetMonth(tehran),
            Persian.GetDayOfMonth(tehran));
    }

    private static DateTime ToTehranMidnightUtc(DateOnly gregorianDate)
    {
        var localMidnight = new DateTime(
            gregorianDate.Year, gregorianDate.Month, gregorianDate.Day, 0, 0, 0, DateTimeKind.Unspecified);
        return DateTime.SpecifyKind(localMidnight - TehranOffset, DateTimeKind.Utc);
    }

    private static string Normalize(string input)
    {
        var chars = input.Trim().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            chars[i] = c switch
            {
                >= '\u06F0' and <= '\u06F9' => (char)(c - '\u06F0' + '0'),
                >= '\u0660' and <= '\u0669' => (char)(c - '\u0660' + '0'),
                '\u064A' or '\u0649' => '\u06CC',
                '\u0643' => '\u06A9',
                '\u200C' => ' ',
                _ => c,
            };
        }

        var text = new string(chars);
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(' ', parts);
    }

    private readonly record struct DatePart(int? Year, int Month, int Day);
}
