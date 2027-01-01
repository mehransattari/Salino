using System.Collections.Generic;
using Satino.Models;

namespace Satino.ViewModels
{
    /// <summary>One name, tone and icon per order status for the whole admin panel. Unknown values never throw.</summary>
    public static class OrderStatusUi
    {
        public static readonly IReadOnlyList<StatusAllTypeFactorsEnum> All = new[]
        {
            StatusAllTypeFactorsEnum.Pending, StatusAllTypeFactorsEnum.Preparing, StatusAllTypeFactorsEnum.Sending,
            StatusAllTypeFactorsEnum.CompleteSubmission, StatusAllTypeFactorsEnum.Returns, StatusAllTypeFactorsEnum.error
        };

        public static string Label(StatusAllTypeFactorsEnum status) => status switch
        {
            StatusAllTypeFactorsEnum.Pending => "درحال بررسی",
            StatusAllTypeFactorsEnum.Preparing => "درحال آماده‌سازی",
            StatusAllTypeFactorsEnum.Sending => "درحال ارسال",
            StatusAllTypeFactorsEnum.CompleteSubmission => "تکمیل ارسال",
            StatusAllTypeFactorsEnum.Returns => "مرجوعی",
            StatusAllTypeFactorsEnum.error => "ایراد فنی",
            _ => "نامشخص"
        };

        /// <summary>Suffix of the fm-pill--* class.</summary>
        public static string Tone(StatusAllTypeFactorsEnum status) => status switch
        {
            StatusAllTypeFactorsEnum.Pending => "warn",
            StatusAllTypeFactorsEnum.Preparing or StatusAllTypeFactorsEnum.Sending => "accent",
            StatusAllTypeFactorsEnum.CompleteSubmission => "ok",
            StatusAllTypeFactorsEnum.Returns or StatusAllTypeFactorsEnum.error => "danger",
            _ => "muted"
        };

        /// <summary>Suffix of the Font Awesome class.</summary>
        public static string Icon(StatusAllTypeFactorsEnum status) => status switch
        {
            StatusAllTypeFactorsEnum.Pending => "clock-o",
            StatusAllTypeFactorsEnum.Preparing => "archive",
            StatusAllTypeFactorsEnum.Sending => "truck",
            StatusAllTypeFactorsEnum.CompleteSubmission => "check",
            StatusAllTypeFactorsEnum.Returns => "undo",
            StatusAllTypeFactorsEnum.error => "exclamation-triangle",
            _ => "question"
        };
    }
}
