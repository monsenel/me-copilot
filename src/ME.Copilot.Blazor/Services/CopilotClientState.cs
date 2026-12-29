using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ME.Copilot.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace ME.Copilot.Blazor.Services;

/// <summary>
/// Client state for the Copilot shell: layout persistence (Compact/Docked), fresh-session behavior,
/// lazy history loading with server-side pagination, SignalR streaming, and action confirm/cancel calls.
/// </summary>
public sealed class CopilotClientState : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IJSRuntime _js;
    private readonly NavigationManager _navigation;
    private readonly CopilotClientOptions _options;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly Uri _hubUri;
    private readonly HubConnection _hub;
    private readonly ILogger<CopilotClientState>? _logger;
    private IJSObjectReference? _jsModule;
    private CancellationTokenSource? _streamCts;
    private bool _initialized;

    public CopilotClientState(
        IJSRuntime js,
        NavigationManager navigation,
        CopilotClientOptions options,
        HttpClient? httpClient = null,
        ILogger<CopilotClientState>? logger = null)
    {
        _js = js;
        _navigation = navigation;
        _options = options;
        _logger = logger;

        var baseUri = ResolveBaseUri(navigation.BaseUri, options.ApiBaseUrl);
        if (httpClient is not null)
        {
            _http = httpClient;
            _http.BaseAddress ??= baseUri;
        }
        else
        {
            var handler = options.ApiHttpMessageHandlerFactory?.Invoke() ?? new HttpClientHandler();
            _http = new HttpClient(handler) { BaseAddress = baseUri };
            _ownsHttp = true;
        }

        _hubUri = new Uri(baseUri, options.HubPath.TrimStart('/'));
        _hub = new HubConnectionBuilder()
            .WithUrl(_hubUri, connection =>
            {
                if (options.HubHttpMessageHandlerFactory is not null)
                {
                    connection.HttpMessageHandlerFactory = options.HubHttpMessageHandlerFactory;
                }
            })
            .WithAutomaticReconnect()
            .Build();
    }

    public bool IsOpen { get; private set; }
    public CopilotLayoutMode Layout { get; private set; } = CopilotLayoutMode.Compact;
    public bool ShowHistory { get; private set; }
    public bool IsBusy { get; private set; }
    public bool LoadingThreads { get; private set; }
    public Guid? ActiveThreadId { get; private set; }
    public string? ActiveToolName { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string DraftInput { get; set; } = string.Empty;
    public string HistorySearch { get; set; } = string.Empty;
    public string PlanTier { get; private set; } = "Free";
    public Guid? OrganizationId { get; private set; }
    public CopilotPageContext PageContext { get; private set; } =
        new("/", null, null, null, null, "guided", "en");
    public IReadOnlyList<CopilotThreadSummaryDto> Threads { get; private set; } = Array.Empty<CopilotThreadSummaryDto>();
    public List<CopilotChatMessage> Messages { get; } = new();

    public event Action? OnChanged;

    public IReadOnlyList<string> GetSuggestedPrompts(CopilotStrings strings)
    {
        if (_options.SuggestedPromptsResolver is { } resolver)
        {
            var resolved = resolver(PageContext);
            if (resolved is { Count: > 0 })
                return resolved;
        }

        return strings.DefaultSuggestedPrompts;
    }

    public string GetPageLabel(CopilotStrings strings)
    {
        var resolved = _options.PageLabelResolver?.Invoke(PageContext);
        if (!string.IsNullOrWhiteSpace(resolved))
            return resolved;

        if (PageContext.Extra is not null
            && PageContext.Extra.TryGetValue("PageTitle", out var pageTitle)
            && !string.IsNullOrWhiteSpace(pageTitle))
        {
            return pageTitle;
        }

        var route = PageContext.Route?.Trim();
        if (string.IsNullOrEmpty(route) || route == "/")
            return strings.PageDefault;

        var segment = route.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (string.IsNullOrWhiteSpace(segment))
            return strings.PageDefault;

        return char.ToUpperInvariant(segment[0]) + segment[1..];
    }

    public async Task InitializeAsync()
    {
        if (_initialized)
            return;

        try
        {
            var module = await GetJsModuleAsync();
            var preference = await module.InvokeAsync<string>("getLayoutPreference");
            _initialized = true;
            Layout = string.Equals(preference, "docked", StringComparison.OrdinalIgnoreCase)
                ? CopilotLayoutMode.Docked
                : CopilotLayoutMode.Compact;
        }
        catch
        {
            Layout = CopilotLayoutMode.Compact;
        }

        Notify();
    }

    public void UpdatePageContext(CopilotPageContext context, string? planTier = null, Guid? organizationId = null)
    {
        var orgChanged = organizationId.HasValue
            && OrganizationId.HasValue
            && organizationId.Value != OrganizationId.Value;

        PageContext = context;
        if (!string.IsNullOrWhiteSpace(planTier))
            PlanTier = planTier;
        if (organizationId.HasValue)
            OrganizationId = organizationId;

        if (orgChanged)
        {
            CancelStream();
            ActiveThreadId = null;
            ShowHistory = false;
            ErrorMessage = null;
            Threads = Array.Empty<CopilotThreadSummaryDto>();
            Messages.Clear();
        }

        Notify();
    }

    public void Open()
    {
        if (IsOpen)
            return;
        IsOpen = true;
        ErrorMessage = null;
        Notify();
    }

    public void Close()
    {
        if (!IsOpen)
            return;
        IsOpen = false;
        Notify();
    }

    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
    }

    public async Task ToggleDockAsync()
    {
        _initialized = true;
        Layout = Layout == CopilotLayoutMode.Compact ? CopilotLayoutMode.Docked : CopilotLayoutMode.Compact;
        var mode = Layout == CopilotLayoutMode.Docked ? "docked" : "compact";
        try
        {
            var module = await GetJsModuleAsync();
            await module.InvokeVoidAsync("setLayoutPreference", mode);
        }
        catch
        {
            // Persisting the preference is best effort; the live layout already changed.
        }
        Notify();
    }

    public void CancelStream()
    {
        try
        {
            _streamCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Stream already ended.
        }
    }

    public void StartNewThread()
    {
        CancelStream();
        ActiveThreadId = null;
        ShowHistory = false;
        ErrorMessage = null;
        IsBusy = false;
        ActiveToolName = null;
        DraftInput = string.Empty;
        Messages.Clear();
        Notify();
    }

    public async Task ToggleHistoryAsync()
    {
        ShowHistory = !ShowHistory;
        Notify();
        if (ShowHistory)
            await LoadThreadsAsync();
    }

    public async Task LoadThreadsAsync(string? search = null, CancellationToken ct = default)
    {
        if (search is not null)
            HistorySearch = search;
        LoadingThreads = true;
        Notify();
        try
        {
            var query = $"threads?page=1&pageSize={Math.Clamp(_options.HistoryPageSize, 1, 100)}";
            if (!string.IsNullOrWhiteSpace(HistorySearch))
                query += $"&search={Uri.EscapeDataString(HistorySearch.Trim())}";
            using var request = CreateHttpRequest(HttpMethod.Get, $"{TrimPrefix()}/{query}");
            using var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                Threads = Array.Empty<CopilotThreadSummaryDto>();
                return;
            }
            var page = await response.Content.ReadFromJsonAsync<CopilotPagedThreadsDto>(JsonOptions, ct);
            Threads = page?.Items ?? Array.Empty<CopilotThreadSummaryDto>();
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation.
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to load Copilot threads.");
            Threads = Array.Empty<CopilotThreadSummaryDto>();
        }
        finally
        {
            LoadingThreads = false;
            Notify();
        }
    }

    public async Task OpenThreadAsync(Guid threadId, CancellationToken ct = default)
    {
        LoadingThreads = true;
        ErrorMessage = null;
        Notify();
        try
        {
            var detail = await FetchThreadAsync(threadId, ct);
            if (detail is null)
            {
                ErrorMessage = "Conversation not found.";
                return;
            }
            ActiveThreadId = detail.Id;
            ShowHistory = false;
            Messages.Clear();
            Messages.AddRange(detail.Messages.Select(MapMessage));
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation.
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to open Copilot thread {ThreadId}.", threadId);
            ErrorMessage = "Could not load the conversation.";
        }
        finally
        {
            LoadingThreads = false;
            Notify();
        }
    }

    public async Task DeleteThreadAsync(Guid threadId, CancellationToken ct = default)
    {
        try
        {
            using var request = CreateHttpRequest(HttpMethod.Delete, $"{TrimPrefix()}/threads/{threadId}");
            using var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return;
            Threads = Threads.Where(t => t.Id != threadId).ToList();
            if (ActiveThreadId == threadId)
                StartNewThread();
            else
                Notify();
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation.
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to delete Copilot thread {ThreadId}.", threadId);
        }
    }

    public async Task SendMessageAsync(string? text, CancellationToken ct = default)
    {
        var message = text?.Trim();
        if (IsBusy || string.IsNullOrEmpty(message))
            return;

        IsBusy = true;
        ErrorMessage = null;
        ActiveToolName = null;
        DraftInput = string.Empty;

        var userMessage = new CopilotChatMessage
        {
            Role = "user",
            Content = message,
            CreatedAtUtc = DateTime.UtcNow,
        };
        var assistantMessage = new CopilotChatMessage
        {
            Role = "assistant",
            CreatedAtUtc = DateTime.UtcNow,
        };
        Messages.Add(userMessage);
        Messages.Add(assistantMessage);
        Notify();

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _streamCts = linkedCts;
        var streamCt = linkedCts.Token;

        try
        {
            if (_hub.State == HubConnectionState.Disconnected)
                await _hub.StartAsync(streamCt);

            var request = new SendCopilotMessageRequest(ActiveThreadId, message, PageContext, OrganizationId);
            await foreach (var streamEvent in _hub
                .StreamAsync<CopilotStreamEvent>("StreamChat", request, streamCt)
                .WithCancellation(streamCt))
            {
                switch (streamEvent.Kind)
                {
                    case CopilotStreamEventKind.ThreadCreated:
                        if (streamEvent.ThreadId is { } createdId)
                            ActiveThreadId = createdId;
                        Notify();
                        break;

                    case CopilotStreamEventKind.TextDelta:
                        if (!string.IsNullOrEmpty(streamEvent.TextDelta))
                        {
                            assistantMessage.Content += streamEvent.TextDelta;
                            Notify();
                        }
                        break;

                    case CopilotStreamEventKind.ToolStarted:
                        ActiveToolName = streamEvent.ToolName;
                        Notify();
                        break;

                    case CopilotStreamEventKind.ToolFinished:
                        ActiveToolName = null;
                        Notify();
                        break;

                    case CopilotStreamEventKind.VisualBlock:
                    case CopilotStreamEventKind.ActionProposed:
                        if (streamEvent.VisualBlock is not null)
                        {
                            assistantMessage.Blocks.Add(streamEvent.VisualBlock);
                            Notify();
                        }
                        break;

                    case CopilotStreamEventKind.Completed:
                        if (streamEvent.ThreadId is { } completedThread)
                            ActiveThreadId = completedThread;
                        if (streamEvent.MessageId is { } messageId)
                            assistantMessage.Id = messageId;
                        Notify();
                        break;

                    case CopilotStreamEventKind.Error:
                        ErrorMessage = streamEvent.Error ?? "Copilot request failed.";
                        Notify();
                        break;
                }
            }

            if (ActiveThreadId is { } threadId && !streamCt.IsCancellationRequested)
            {
                var refreshed = await FetchThreadAsync(threadId, streamCt);
                if (refreshed is not null && refreshed.Messages.Count > 0)
                {
                    Messages.Clear();
                    Messages.AddRange(refreshed.Messages.Select(MapMessage));
                    Notify();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cancellation is normal (e.g. clicking Stop or closing the panel).
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Copilot streaming request failed for hub {HubUri}.", _hubUri);
            ErrorMessage = "Copilot request failed.";
        }
        finally
        {
            if (ReferenceEquals(_streamCts, linkedCts))
                _streamCts = null;
            IsBusy = false;
            ActiveToolName = null;
            if (Messages.Count > 0 && Messages[^1].Role == "assistant"
                && string.IsNullOrEmpty(Messages[^1].Content) && Messages[^1].Blocks.Count == 0)
            {
                Messages.RemoveAt(Messages.Count - 1);
            }
            Notify();
        }
    }

    public async Task<ConfirmActionResponse> ConfirmActionAsync(Guid actionId, CancellationToken ct = default)
    {
        try
        {
            using var content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
            using var request = CreateHttpRequest(HttpMethod.Post, $"{TrimPrefix()}/actions/{actionId}/confirm", content);
            using var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return ConfirmActionResponse.Fail("Action failed due to an internal error.");
            var result = await response.Content.ReadFromJsonAsync<ConfirmActionResponse>(JsonOptions, ct)
                ?? ConfirmActionResponse.Fail("Action failed due to an internal error.");
            ApplyActionStatus(actionId, result);
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to confirm Copilot action {ActionId}.", actionId);
            return ConfirmActionResponse.Fail("Action failed due to an internal error.");
        }
    }

    public async Task<ConfirmActionResponse> CancelActionAsync(Guid actionId, CancellationToken ct = default)
    {
        try
        {
            using var content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
            using var request = CreateHttpRequest(HttpMethod.Post, $"{TrimPrefix()}/actions/{actionId}/cancel", content);
            using var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return ConfirmActionResponse.Fail("Action failed due to an internal error.");
            var result = await response.Content.ReadFromJsonAsync<ConfirmActionResponse>(JsonOptions, ct)
                ?? ConfirmActionResponse.Fail("Action failed due to an internal error.");
            ApplyActionStatus(actionId, result);
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to cancel Copilot action {ActionId}.", actionId);
            return ConfirmActionResponse.Fail("Action failed due to an internal error.");
        }
    }

    public async Task ScrollMessagesToBottomAsync()
    {
        try
        {
            var module = await GetJsModuleAsync();
            await module.InvokeVoidAsync("scrollToBottom", "copilot-messages");
        }
        catch
        {
            // Scrolling is best effort.
        }
    }

    public async Task AttachDelegatedHandlersAsync()
    {
        try
        {
            var module = await GetJsModuleAsync();
            await module.InvokeVoidAsync("attachDelegatedHandlers");
        }
        catch
        {
            // Copy delegation is best effort.
        }
    }

    public async ValueTask DisposeAsync()
    {
        CancelStream();
        try
        {
            await _hub.DisposeAsync();
        }
        catch
        {
            // Ignore disposal failures.
        }

        if (_jsModule is not null)
        {
            try
            {
                await _jsModule.DisposeAsync();
            }
            catch
            {
                // Ignore JS module disposal failures.
            }
            _jsModule = null;
        }

        if (_ownsHttp)
            _http.Dispose();
    }

    private async ValueTask<IJSObjectReference> GetJsModuleAsync() =>
        _jsModule ??= await _js.InvokeAsync<IJSObjectReference>(
            "import", "./_content/ME.Copilot.Blazor/copilot.js?v=2");

    private async Task<CopilotThreadDetailDto?> FetchThreadAsync(Guid threadId, CancellationToken ct)
    {
        using var request = CreateHttpRequest(HttpMethod.Get, $"{TrimPrefix()}/threads/{threadId}");
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            return null;
        return await response.Content.ReadFromJsonAsync<CopilotThreadDetailDto>(JsonOptions, ct);
    }

    private HttpRequestMessage CreateHttpRequest(HttpMethod method, string relativeUri, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, relativeUri) { Content = content };
        if (OrganizationId is { } orgId)
            request.Headers.TryAddWithoutValidation("X-Organization-Id", orgId.ToString());
        return request;
    }

    private void ApplyActionStatus(Guid actionId, ConfirmActionResponse result)
    {
        foreach (var message in Messages)
        {
            for (var i = 0; i < message.Blocks.Count; i++)
            {
                if (message.Blocks[i] is not ActionCardBlock card || card.PendingActionId != actionId)
                    continue;
                var status = ParseActionStatus(result);
                message.Blocks[i] = card with
                {
                    Status = status,
                    ResultMessage = result.Message,
                    ResultHref = result.ResultHref,
                };
            }
        }
        Notify();
    }

    private static CopilotActionStatus ParseActionStatus(ConfirmActionResponse result)
    {
        if (result.Success && string.Equals(result.ActionStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return CopilotActionStatus.Cancelled;
        if (result.Success)
            return CopilotActionStatus.Confirmed;
        if (Enum.TryParse<CopilotActionStatus>(result.ActionStatus, ignoreCase: true, out var parsed))
            return parsed;
        return CopilotActionStatus.Failed;
    }

    private static CopilotChatMessage MapMessage(CopilotMessageDto message)
    {
        var mapped = new CopilotChatMessage
        {
            Id = message.Id,
            Role = message.Role,
            Content = message.Content,
            CreatedAtUtc = message.CreatedAtUtc,
        };
        mapped.Blocks.AddRange(message.Blocks ?? Array.Empty<CopilotVisualBlock>());
        return mapped;
    }

    private string TrimPrefix() => _options.ApiPrefix.Trim('/');

    public static Uri ResolveBaseUri(string navigationBaseUri, string? apiBaseUrl)
    {
        var trimmed = apiBaseUrl?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmed)
            && Uri.TryCreate(trimmed, UriKind.Absolute, out var absolute)
            && (absolute.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || absolute.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            return EnsureTrailingSlash(absolute);
        }

        var relative = string.IsNullOrWhiteSpace(trimmed) ? "/" : trimmed;
        var resolved = new Uri(new Uri(navigationBaseUri), relative);
        return EnsureTrailingSlash(resolved);
    }

    private static Uri EnsureTrailingSlash(Uri uri)
    {
        var value = uri.AbsoluteUri;
        return value.EndsWith('/') ? uri : new Uri(value + "/");
    }

    private void Notify() => OnChanged?.Invoke();
}
