namespace ME.Copilot.Blazor.Services;

/// <summary>
/// Customizable localized string bag. Hosts supply their own copy (e.g. from resx) so the RCL stays
/// locale-agnostic. English is the safe fallback.
/// </summary>
public sealed class CopilotStrings
{
    public string Title { get; init; } = "Copilot";
    public string ToggleAria { get; init; } = "Toggle Copilot";
    public string BadgeFree { get; init; } = "Guide • Free";
    public string BadgePro { get; init; } = "Pro";
    public string NewChat { get; init; } = "New conversation";
    public string History { get; init; } = "Conversation history";
    public string HistorySearch { get; init; } = "Search conversations...";
    public string HistoryEmpty { get; init; } = "No conversations yet";
    public string HistoryToday { get; init; } = "Today";
    public string HistoryThisWeek { get; init; } = "Last week";
    public string HistoryOlder { get; init; } = "Older";
    public string Dock { get; init; } = "Dock to side";
    public string Undock { get; init; } = "Switch to compact box";
    public string Resize { get; init; } = "Drag to resize (double-click to reset)";
    public string Close { get; init; } = "Close";
    public string InputPlaceholder { get; init; } = "Ask a question or give a command...";
    public string PrivacyNote { get; init; } = "Token protection active";
    public string Send { get; init; } = "Send";
    public string Stop { get; init; } = "Stop";
    public string Thinking { get; init; } = "Thinking...";
    public string Loading { get; init; } = "Loading...";
    public string ProjectLabel { get; init; } = "Project";
    public string PageLabel { get; init; } = "Page";
    public string PageDefault { get; init; } = "Overview";
    public string ActionConfirmTitle { get; init; } = "Confirm action";
    public string ActionConfirmBtn { get; init; } = "Confirm & run";
    public string ActionCancelBtn { get; init; } = "Cancel";
    public string ActionUntrustedWarn { get; init; } =
        "This action was proposed after reading external data; review target and parameters before confirming.";
    public string ActionExpiresInPrefix { get; init; } = "Expires in";
    public string ActionExpired { get; init; } = "Expired";
    public string ActionPending { get; init; } = "Pending";
    public string ActionExecuting { get; init; } = "Executing";
    public string ActionConfirmed { get; init; } = "Confirmed";
    public string ActionCancelled { get; init; } = "Cancelled";
    public string ActionFailed { get; init; } = "Failed";
    public string ActionOpenResult { get; init; } = "Open result";
    public string FileCopy { get; init; } = "Copy";
    public string FileCopied { get; init; } = "Copied";
    public string FileDownload { get; init; } = "Download .md";
    public string FilePreview { get; init; } = "Preview";
    public string FileHidePreview { get; init; } = "Hide preview";
    public string UpsellTitle { get; init; } = "Automated actions, live charts & exportable reports in Pro";
    public string UpsellDescription { get; init; } = "Upgrade to Pro to unlock live analytics, downloadable Markdown reports, and confirmed operational actions.";
    public string UpsellCta { get; init; } = "Upgrade to Pro";
    public string EmptyTitle { get; init; } = "How can I help?";
    public string You { get; init; } = "You";
    public string Assistant { get; init; } = "Copilot";
    public string ErrorGeneric { get; init; } = "Copilot request failed.";

    public IReadOnlyList<string> DefaultSuggestedPrompts { get; init; } =
    [
        "Summarize what I'm looking at on this page",
        "Show key metrics and recent activity",
        "What can you help me with here?",
    ];

    public string ActionStatusLabel(string status) => status switch
    {
        "Pending" => ActionPending,
        "Executing" => ActionExecuting,
        "Confirmed" => ActionConfirmed,
        "Cancelled" => ActionCancelled,
        "Expired" => ActionExpired,
        _ => ActionFailed,
    };

    public static CopilotStrings English => new();

    public static CopilotStrings Persian => new()
    {
        Title = "کوپایلت",
        ToggleAria = "باز کردن کوپایلت",
        BadgeFree = "راهنما • رایگان",
        BadgePro = "Pro",
        NewChat = "شروع گفتگوی جدید",
        History = "تاریخچه گفتگوها",
        HistorySearch = "جست‌وجو در گفتگوها...",
        HistoryEmpty = "هنوز گفتگویی ندارید",
        HistoryToday = "امروز",
        HistoryThisWeek = "هفته گذشته",
        HistoryOlder = "قدیمی‌تر",
        Dock = "باز کردن در کنار صفحه",
        Undock = "کوچک کردن پنجره",
        Resize = "تغییر عرض پنل (دبل‌کلیک برای بازنشانی)",
        Close = "بستن",
        InputPlaceholder = "سؤال بپرسید یا دستور دهید...",
        PrivacyNote = "حفاظت از توکن فعال",
        Send = "ارسال",
        Stop = "توقف",
        Thinking = "در حال بررسی...",
        Loading = "در حال بارگذاری...",
        ProjectLabel = "پروژه",
        PageLabel = "صفحه",
        PageDefault = "نمای کلی",
        ActionConfirmTitle = "تأیید عملیات اجرایی",
        ActionConfirmBtn = "تأیید و اجرا",
        ActionCancelBtn = "انصراف",
        ActionUntrustedWarn = "این پیشنهاد پس از بررسی داده‌های خارجی ساخته شده؛ قبل از تأیید، مقصد و پارامترها را کنترل کنید.",
        ActionExpiresInPrefix = "انقضا تا",
        ActionExpired = "منقضی شده",
        ActionPending = "در انتظار تأیید",
        ActionExecuting = "در حال اجرا",
        ActionConfirmed = "تأیید شد",
        ActionCancelled = "لغو شد",
        ActionFailed = "ناموفق",
        ActionOpenResult = "باز کردن نتیجه",
        FileCopy = "کپی",
        FileCopied = "کپی شد",
        FileDownload = "دانلود فایل .md",
        FilePreview = "پیش‌نمایش",
        FileHidePreview = "بستن پیش‌نمایش",
        UpsellTitle = "عملیات خودکار، نمودارهای زنده و گزارش‌های قابل دانلود در پلن Pro",
        UpsellDescription = "با ارتقا به پلن Pro، تحلیل‌های زنده، گزارش‌های قابل دانلود Markdown و عملیات اجرایی با تأیید امن فعال می‌شوند.",
        UpsellCta = "ارتقا به پلن Pro",
        EmptyTitle = "چطور کمکت کنم؟",
        You = "شما",
        Assistant = "کوپایلت",
        ErrorGeneric = "درخواست کوپایلت ناموفق بود.",
        DefaultSuggestedPrompts =
        [
            "اطلاعات این صفحه را خلاصه کن",
            "شاخص‌های کلیدی و فعالیت‌های اخیر را نشان بده",
            "در این بخش چه کمک‌هایی می‌توانی بکنی؟",
        ],
    };
}
