using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Satino.Models;

namespace Satino.Areas.Admin.Models
{
    /// <summary>
    /// The Shamsi date filter of the orders list and the sales reports. An unreadable date sets Error and
    /// matches no order, so a typing mistake never shows the sales of another period.
    /// </summary>
    public class OrderDateRange
    {
        private static readonly PersianCalendar Calendar = new();
        private readonly DateTime? _start, _end;

        public OrderDateRange(string from, string to)
        {
            (From, _start) = Read(from);
            (To, _end) = Read(to);
            if (Error == null && _start > _end) Error = "تاریخ شروع بعد از تاریخ پایان است.";
        }

        /// <summary>The normalized date (1405/01/05), or the text as typed when it is not a date.</summary>
        public string From { get; }
        public string To { get; }
        public string Error { get; private set; }

        public static OrderDateRange Day(string date)
        {
            var day = string.IsNullOrWhiteSpace(date) ? Format(DateTime.Today) : date;
            return new OrderDateRange(day, day);
        }

        /// <summary>Without any date: from the first day of this Shamsi month until today.</summary>
        public static OrderDateRange Month(string from, string to) =>
            string.IsNullOrWhiteSpace(from) && string.IsNullOrWhiteSpace(to)
                ? new OrderDateRange(Format(MonthStart(DateTime.Today)), Format(DateTime.Today))
                : new OrderDateRange(from, to);

        public static DateTime MonthStart(DateTime date) => date.Date.AddDays(1 - Calendar.GetDayOfMonth(date));

        public static string Format(DateTime date) =>
            $"{Calendar.GetYear(date):0000}/{Calendar.GetMonth(date):00}/{Calendar.GetDayOfMonth(date):00}";

        public IQueryable<FactorMain> Apply(IQueryable<FactorMain> orders)
        {
            if (Error != null) return orders.Where(f => false);
            if (_start is { } start) orders = orders.Where(f => f.DateCreateDatetime >= start);
            if (_end is { } end)
            {
                var nextDay = end.AddDays(1);
                orders = orders.Where(f => f.DateCreateDatetime < nextDay);
            }
            return orders;
        }

        private (string Text, DateTime? Date) Read(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return (null, null);
            var match = Regex.Match(CompositeAttributeParser.ToLatinDigits(value).Trim(), "^(1[34][0-9]{2})[/.-]([0-9]{1,2})[/.-]([0-9]{1,2})$");
            if (match.Success)
            {
                int year = int.Parse(match.Groups[1].Value), month = int.Parse(match.Groups[2].Value), day = int.Parse(match.Groups[3].Value);
                if (month is >= 1 and <= 12 && day >= 1 && day <= Calendar.GetDaysInMonth(year, month))
                {
                    var date = Calendar.ToDateTime(year, month, day, 0, 0, 0, 0);
                    return (Format(date), date);
                }
            }
            Error = $"تاریخ «{value.Trim()}» معتبر نیست. تاریخ را مثل 1405/01/05 وارد کنید.";
            return (value.Trim(), null);
        }
    }
}
