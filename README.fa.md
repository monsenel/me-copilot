# ME.Copilot

[English](README.md) | فارسی

<div dir="rtl">

**ME.Copilot** یک چارچوب دستیار هوش مصنوعی (AI Copilot) مستقل از میزبان و با اولویت امنیت برای برنامه‌های **.NET 10**، **ASP.NET Core** و **Blazor** است. این پروژه قراردادهای تبادل داده، هماهنگ‌کننده (Orchestrator)، اندپوینت‌های ASP.NET Core و استریم SignalR، و رابط کاربری Blazor را در چهار کتابخانه مجزا تفکیک می‌کند تا تیم‌های نرم‌افزاری بتوانند یک کوپایلت استریم‌شونده، چندمستأجره (multi-tenant) و مجهز به فراخوانی ابزار، بلوک‌های بصری تایپ‌شده و تأیید دومرحله‌ای عملیات نوشتن (HITL) را در برنامه‌های خود ادغام کنند.

![پنل کنارصفحه ME.Copilot در داشبورد دمو که پاسخ استریم‌شده Markdown را همراه با نوار KPI، نمودار میله‌ای و لینک‌های ناوبری نمایش می‌دهد](docs/screenshots/dashboard-copilot.png)
*پنل متصل به کنار صفحه در اپلیکیشن دمو (`samples/ME.Copilot.Demo`) که خلاصه استریم‌شده را به همراه کامپوننت‌های `KpiStripBlock`، `ChartBlock` و `LinkListBlock` با استفاده از ترنسپورت داخلی بدون نیاز به کلید API نمایش می‌دهد.*

## قابلیت‌های کلیدی

- **هماهنگ‌سازی استریم‌شونده و محدودشده فراخوانی ابزار**: حلقه ابزار با سقف مشخص (`MaxToolIterations = 5`) اجرا می‌شود، رویدادهای تایپ‌شده (`IAsyncEnumerable<CopilotStreamEvent>`) را از طریق SignalR (`CopilotHub<TProfileMarker>`) استریم می‌کند، بلوک‌های بصری تکراری را هم در یک نوبت و هم در پیام‌های پیگیری بعدی حذف می‌کند و بلوک‌ها را پس از اتمام استریم متن زیر پاسخ نمایش می‌دهد تا صفحه نپرد.
- **بلوک‌های بصری تایپ‌شده (بدون HTML خام از LLM)**: ابزارهای بک‌اند رکوردهای چندریختی (`KpiStripBlock`، `ChartBlock` با نمودارهای میله‌ای/خطی/دایره‌ای چندرنگ، `TableBlock`، `FileDownloadBlock`، `ActionCardBlock`، `UpsellCardBlock`، `LinkListBlock`) برمی‌گردانند که توسط کامپوننت‌های کامپایل‌شده Blazor رندر می‌شوند. متن آزاد نیز از طریق `CopilotMarkdownRenderer` ایمن در برابر XSS (با پشتیبانی از سرتیتر، لیست، بلوک کد و جدول‌های GFM) رندر می‌شود و فقط لینک‌های نسبی امن (`/...`) یا `https://` را تولید می‌کند.
- **عملیات نوشتن دومرحله‌ای با تأیید انسان (HITL)**: ابزارهای نوشتن یک `CopilotPendingActionDraft` پیشنهاد می‌دهند. `CopilotOrchestrator` آن را با زمان انقضای ۱۰ دقیقه (`PendingActionTtlMinutes = 10`) ذخیره کرده و یک `ActionCardBlock` نمایش می‌دهد. اجرا تنها پس از تأیید صریح کاربر از طریق `ICopilotActionExecutor` انجام می‌شود.
- **امنیت چندلایه (Defense-in-Depth)**:
  - حذف خودکار اطلاعات حساس (`SecretRedactor`) از پیام‌های ورودی کاربر و خروجی ابزارها؛ شامل هدرهای `Authorization`/`Cookie`، اسرار در query string و JSON، توکن‌های Bearer، JWT، پیشوند کلیدهای متداول ارائه‌دهندگان و الگوهای سفارشی میزبان (`extraPatterns`).
  - جداسازی داده‌های غیرقابل‌اعتماد برای مقابله با prompt injection (`PromptSafetyWrapper.WrapUntrusted`) و پاک‌سازی نام فایل‌های دانلودی (`PromptSafetyWrapper.SanitizeFileName`).
  - فیلتر کردن ابزارها و عملیات بر اساس قابلیت‌ها (`ICopilotPolicy` و `ICopilotActionExecutor.RequiredCapability`).
  - جداسازی پروفایل‌ها با تزریق وابستگی کلیددار در .NET 10 (`AddCopilotProfile`).
- **رابط کاربری آماده Blazor و بومی‌سازی دوزبانه**: شامل `CopilotShell` با دو حالت پنجره شناور و پنل کنارصفحه قابل تغییر اندازه، تاریخچه گفتگو با جست‌وجو و صفحه‌بندی سمت سرور (`CopilotHistoryView`)، برچسب صفحه و پیشنهادهای متنی وابسته به مسیر (`PageLabelResolver`، `SuggestedPromptsResolver`)، قالب‌بندی با متغیرهای CSS (`copilot.css`)، پشتیبانی کامل RTL/LTR و رشته‌های پیش‌فرض انگلیسی و فارسی (`CopilotStrings.English`، `CopilotStrings.Persian`).
- **مبدل و تحلیل‌گر بازه تاریخ جلالی**: شامل کلاس `JalaliDateRangeParser` در `ME.Copilot.Core` برای پردازش تاریخ‌های شمسی/جلالی در کنار زمان‌های ISO.

## پیش‌نمایش محصول

تمامی تصاویر زیر به‌صورت مستقیم از اپلیکیشن محلی `samples/ME.Copilot.Demo` با داده‌های مصنوعی درون‌حافظه‌ای و بدون نیاز به کلید API خارجی گرفته شده‌اند.

### داشبورد فروشگاه (نمای اولیه)

![داشبورد تمیز دموی ME Commerce شامل درآمد خالص، سفارش‌های فعال، محصولات کمبود موجودی، مشتریان فعال، دکمه‌های پرسش سریع، جدول سفارش‌های اخیر و دکمه باز کردن کوپایلت](docs/screenshots/dashboard.png)
*نمای پیش‌فرض مسیر `/` پیش از باز کردن پنل کوپایلت. با کلیک روی دکمه گوشه پایین یا **Ask Copilot**، کامپوننت `CopilotShell` با بافت صفحه جاری باز می‌شود.*

### کاتالوگ محصولات همراه با جدول ابزار در پنل کنارصفحه

![صفحه کاتالوگ محصولات همراه با پنل کنارصفحه کوپایلت که پاسخ استریم‌شده، نوار KPI و جدول محصولات کمبود موجودی را نمایش می‌دهد](docs/screenshots/copilot-products-table.png)
*فراخوانی ابزار آگاه از صفحه (`search_products`) در مسیر `/products` که خلاصه Markdown، نوار `KpiStripBlock` سه‌تایی و جدول تایپ‌شده `TableBlock` با وضعیت موجودی برمی‌گرداند.*

### فیلتر سفارش‌ها در بستر صفحه

![صفحه سفارش‌های اخیر همراه با پنل کنارصفحه کوپایلت که سفارش‌های در حال پردازش را در قالب نوار KPI و جدول نمایش می‌دهد](docs/screenshots/orders-copilot.png)
*پرسش وابسته به صفحه (`list_orders`) در مسیر `/orders` که سفارش‌های مطابق و جمع مبالغ را در پنل کنارصفحه نمایش می‌دهد.*

### تاریخچه گفتگو و جست‌وجو

![صفحه دایرکتوری مشتریان همراه با پنل تاریخچه گفتگوی کوپایلت و فهرست گفتگوهای قابل جست‌وجو دسته‌بندی‌شده بر اساس امروز](docs/screenshots/copilot-history.png)
*کامپوننت `CopilotHistoryView` متصل به `/api/copilot/threads` با قابلیت جست‌وجو و صفحه‌بندی سمت سرور.*

### پشتیبانی از فارسی و چیدمان راست‌به‌چپ (RTL)

![داشبورد دموی فارسی با چیدمان راست‌به‌چپ و پنل کوپایلت چسبیده به سمت چپ که به پرسش فارسی درباره موجودی پاسخ می‌دهد](docs/screenshots/copilot-persian-rtl.png)
*با تغییر زبان دمو به فارسی، ویژگی `dir="rtl"` فعال می‌شود، رشته‌های `CopilotStrings` به فارسی تغییر می‌کنند، پنل در لبه انتهای خط قرار می‌گیرد و پرسش‌های فارسی از همان خط لوله ابزارها پردازش می‌شوند.*

## معماری و ساختار مخزن

</div>

```text
ME.Copilot.slnx
├── Directory.Build.props                # Shared net10.0, Nullable, TreatWarningsAsErrors, lock files
├── src/
│   ├── ME.Copilot.Contracts/            # Wire DTOs, stream events, page context, visual block types
│   ├── ME.Copilot.Core/                 # CopilotOrchestrator, host abstractions, security, Jalali dates
│   ├── ME.Copilot.AspNetCore/           # Keyed DI profiles, Minimal API endpoints, SignalR CopilotHub
│   └── ME.Copilot.Blazor/               # Razor Class Library: CopilotShell, block views, CSS/JS assets
├── samples/
│   └── ME.Copilot.Demo/                 # Standalone InteractiveServer demo app (in-memory, zero-key)
├── tests/
│   └── ME.Copilot.Tests/                # xUnit test suite (105 tests)
├── scripts/
│   └── screenshots/                     # Minimal playwright-core script to refresh README screenshots
└── docs/
    ├── INTEGRATION_GUIDE.md             # Backend, frontend, tool authoring & security checklist
    └── screenshots/                     # Captured PNG previews referenced by README.md and README.fa.md
```

<div dir="rtl">

### پشته فناوری

| لایه | فناوری |
| --- | --- |
| زمان اجرا و زبان | .NET 10 (`net10.0`)، C# (`latest`، `Nullable` فعال، `TreatWarningsAsErrors`) |
| هسته و میزبان بک‌اند | `Microsoft.Extensions.Logging.Abstractions` 10.0.16، ASP.NET Core Minimal APIs و SignalR (`Microsoft.AspNetCore.App`) |
| کتابخانه فرانت‌اند | Blazor Razor Class Library (`Microsoft.AspNetCore.Components.Web` 10.0.16، `Microsoft.AspNetCore.SignalR.Client` 10.0.16) |
| اپلیکیشن دمو | ASP.NET Core Blazor Web App (`InteractiveServer`) با ذخیره‌ساز درون‌حافظه‌ای و ترنسپورت دوحالته LLM |
| آزمون‌ها | xUnit (`xunit` 2.9.3، `Microsoft.NET.Test.Sdk` 17.14.1) |
| خودکارسازی تصاویر | `playwright-core` (ابزار صرفاً توسعه‌ای در مسیر `scripts/screenshots/`) |

## پیش‌نیازها

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (تأییدشده با .NET SDK `10.0.401` با هدف `net10.0`)
- اختیاری (فقط برای تولید مجدد تصاویر README): Node.js و npm (تأییدشده با Node `v24.24.0` و npm `11.21.3`) به‌علاوه مرورگر Chromium (نصب‌شده توسط Playwright یا نسخه محلی موجود).

## شروع سریع

دستورهای زیر در همین نسخه از مخزن اجرا و تأیید شده‌اند.

### ساخت و اجرای آزمون‌ها

</div>

```bash
dotnet build samples/ME.Copilot.Demo/ME.Copilot.Demo.csproj --no-restore
dotnet test ME.Copilot.slnx --no-restore
```

<div dir="rtl">

اگر وابستگی‌ها در یک کلون تازه هنوز بازیابی نشده‌اند، این دستورها را اجرا کنید:

</div>

```bash
dotnet restore ME.Copilot.slnx
dotnet build ME.Copilot.slnx
dotnet test ME.Copilot.slnx
```

<div dir="rtl">

نتیجه اجرای فعلی مجموعه آزمون‌های واحد: **105 موفق، 0 ناموفق، 0 ردشده**.

### اجرای اپلیکیشن دمو

</div>

```bash
dotnet run --project samples/ME.Copilot.Demo
```

<div dir="rtl">

آدرس `http://localhost:5088` را در مرورگر باز کنید (تنظیم‌شده در `samples/ME.Copilot.Demo/Properties/launchSettings.json`). در حالت پیش‌فرض هیچ پایگاه داده، کانتینر Docker یا کلید API لازم نیست:

- **صفحات دمو**: `/` (داشبورد)، `/products` (کاتالوگ محصولات)، `/orders` (سفارش‌های اخیر)، `/customers` (دایرکتوری مشتریان).
- **ابزارهای دمو**: `get_dashboard_summary`، `search_products`، `list_orders`، `get_customer_stats`، `render_chart`.
- **احراز هویت در دمو**: از `DemoAuthenticationHandler` استفاده می‌کند تا اندپوینت‌های `[Authorize]` بدون صفحه ورود کار کنند. پیش از استقرار در محیط اشتراکی یا عملیاتی، آن را با احراز هویت واقعی جایگزین کنید.

### حالت اختیاری استریم سازگار با OpenAI / OpenRouter

`DemoLlmTransport` از یک کلاینت استریم سازگار با OpenAI در بخش `Copilot:OpenAi` فایل `samples/ME.Copilot.Demo/appsettings.json` (`BaseUrl` پیش‌فرض `https://openrouter.ai/api/v1`، `ApiKey`، `Model`) پشتیبانی می‌کند. برای فعال ماندن مسیریاب داخلی انگلیسی/فارسی، مقدار `ApiKey` را خالی بگذارید.

> **هشدار امنیتی**: هرگز کلیدهای واقعی API را در `appsettings.json` ذخیره و کامیت نکنید. کلید محلی را در `samples/ME.Copilot.Demo/appsettings.Development.json` (که در `.gitignore` است)، `dotnet user-secrets` یا متغیرهای محیطی (مانند `Copilot__OpenAi__ApiKey`) قرار دهید.

## اندپوینت‌ها و ادغام

متد `MapCopilotEndpoints<TProfileMarker>(apiPrefix, hubPath, corsPolicy, authPolicy)` در فایل `src/ME.Copilot.AspNetCore/Endpoints/CopilotEndpointExtensions.cs` مسیرهای زیر را ثبت می‌کند:

| متد / پروتکل | مسیر (نسبت به `apiPrefix`) | کاربرد |
| --- | --- | --- |
| `GET` | `/threads?page=&pageSize=&search=` | دریافت فهرست صفحه‌بندی‌شده گفتگوهای کاربر |
| `GET` | `/threads/{threadId:guid}` | دریافت جزئیات یک گفتگو و تاریخچه پیام‌ها/بلوک‌ها |
| `DELETE` | `/threads/{threadId:guid}` | حذف یک گفتگو از طریق `ICopilotStore` |
| `POST` | `/actions/{actionId:guid}/confirm` | تأیید و اجرای یک عملیات در انتظار (HITL) |
| `POST` | `/actions/{actionId:guid}/cancel` | لغو یک عملیات در انتظار (HITL) |
| SignalR Hub | `hubPath` (مثلاً `/hubs/copilot`) | متد `StreamChat` با خروجی `IAsyncEnumerable<CopilotStreamEvent>` |

تمام اندپوینت‌ها و هاب SignalR به‌صورت پیش‌فرض نیازمند احراز هویت هستند. شناسه سازمان می‌تواند از طریق هدر `X-Organization-Id` یا پارامتر کوئری `organizationId` ارسال شود و توسط `ICopilotPrincipalResolver` اعتبارسنجی می‌گردد.

برای جزئیات کامل پیاده‌سازی این موارد به [`docs/INTEGRATION_GUIDE.md`](docs/INTEGRATION_GUIDE.md) مراجعه کنید:

- پیاده‌سازی انتزاع‌های مورد نیاز میزبان (`ICopilotPrincipalResolver`، `ICopilotPolicy`، `ICopilotStore`، `ICopilotLlmTransport`، `ICopilotAuditSink`، `ICopilotTool` و `ICopilotActionExecutor` اختیاری).
- ثبت پروفایل‌های مجزا با `AddCopilotProfile`.
- اتصال `<CopilotShell>` و متغیرهای CSS (`--copilot-*`) در Blazor.
- راهنمای ساخت ابزارها و چک‌لیست امنیتی.

## دستورهای توسعه

| کار | دستور | وضعیت |
| --- | --- | --- |
| ساخت پروژه دمو | `dotnet build samples/ME.Copilot.Demo/ME.Copilot.Demo.csproj --no-restore` | تأییدشده (0 هشدار، 0 خطا) |
| اجرای آزمون‌های واحد | `dotnet test ME.Copilot.slnx --no-restore` | تأییدشده (105 موفق) |
| اجرای اپلیکیشن دمو | `dotnet run --project samples/ME.Copilot.Demo` | تأییدشده روی `http://127.0.0.1:5099` توسط اسکریپت (پیش‌فرض `launchSettings.json`: `http://localhost:5088`) |
| به‌روزرسانی تصاویر | `npm --prefix scripts/screenshots run docs:screenshots` | تأییدشده (6 تصویر PNG تولید شد) |

## به‌روزرسانی تصاویر README (با Playwright)

تصاویر پوشه `docs/screenshots/` به‌صورت تکرارپذیر توسط اسکریپت `scripts/screenshots/capture.mjs` و با استفاده از `playwright-core` از اپلیکیشن محلی `samples/ME.Copilot.Demo` (داده‌های مصنوعی، نمای دسکتاپ ثابت `1440×900`، مقیاس `deviceScaleFactor: 2`، منطقه زمانی UTC و انیمیشن‌های غیرفعال) گرفته می‌شوند.

</div>

```bash
# 1. Install the isolated dev-only dependency (does not modify .NET lockfiles)
npm --prefix scripts/screenshots install

# 2. Ensure the demo app is built
dotnet build samples/ME.Copilot.Demo/ME.Copilot.Demo.csproj --no-restore

# 3. Capture all 6 screenshots (starts the demo on http://127.0.0.1:5099 by default)
npm --prefix scripts/screenshots run docs:screenshots
```

<div dir="rtl">

متغیرهای محیطی اختیاری پشتیبانی‌شده در `capture.mjs`:

- `DEMO_BASE_URL`: تغییر آدرس محلی دمو (پیش‌فرض: `http://127.0.0.1:5099`).
- `SKIP_SERVER=1`: اتصال به نمونه در حال اجرای دمو بدون راه‌اندازی فرآیند جدید.
- `PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH`: تعیین مسیر دقیق باینری Chromium در صورت نبودن آن در `~/.cache/ms-playwright/`.

اگر هیچ نسخه کش‌شده‌ای از Chromium وجود ندارد، با این دستور آن را نصب کنید:

</div>

```bash
npx --prefix scripts/screenshots playwright-core install chromium
```

<div dir="rtl">

## نکات امنیتی

- اپلیکیشن دمو (`samples/ME.Copilot.Demo`) از `DemoAuthenticationHandler`، ذخیره‌ساز درون‌حافظه‌ای و داده‌های مصنوعی فروشگاه (`DemoCatalogStore.cs`) استفاده می‌کند و صرفاً برای توسعه محلی و پیش‌نمایش مستندات طراحی شده است.
- هیچ اطلاعات محرمانه، آدرس خصوصی یا داده واقعی کاربر در تصاویر یا مستندات وجود ندارد.
- در زمان ادغام در برنامه واقعی، `DemoAuthenticationHandler` را جایگزین کنید، کنترل دسترسی کاربر و مستأجر را در `ICopilotPrincipalResolver` و `ICopilotStore` اعمال نمایید، کلیدهای API را خارج از مخزن کد نگه دارید و خروجی ابزارهای غیرقابل‌اعتماد را پیش از تأیید عملیات نوشتن بازبینی کنید.

## مشارکت

فایل `CONTRIBUTING.md` یا خط‌مشی رسمی مشارکت در این مخزن یافت نشد. پیش از ارسال تغییرات، اطمینان حاصل کنید که `dotnet build ME.Copilot.slnx` و `dotnet test ME.Copilot.slnx` بدون خطا اجرا می‌شوند (توجه کنید که در `Directory.Build.props` گزینه‌های `TreatWarningsAsErrors` و `EnforceCodeStyleInBuild` فعال هستند).

## مجوز (License)

این مخزن تحت مجوز **MIT + NO CLAUDE License (MITNC-1.0)** منتشر شده است — متن کامل در [`LICENSE`](LICENSE) موجود است.

> توجه: به دلیل بند استثنای MITNC-1.0، این مجوز در دسته Source-Available قرار می‌گیرد و یک مجوز تأییدشده OSI نیست.

</div>
