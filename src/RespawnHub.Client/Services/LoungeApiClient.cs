using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RespawnHub.Shared.Constants;
using RespawnHub.Shared.Dtos;

namespace RespawnHub.Client.Services;

public sealed class LoungeApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;

    public LoungeApiClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<AdminDashboardDto> GetDashboardAsync(string? branchId = null, CancellationToken ct = default)
    {
        var response = await _http.GetAsync(ApiRoutes.Dashboard.Get(branchId), ct);
        return await ReadRequiredJsonAsync<AdminDashboardDto>(response, ct);
    }

    public async Task<List<PodDto>> GetPodsAsync(string? branchId = null, CancellationToken ct = default)
    {
        var response = await _http.GetAsync(ApiRoutes.Pods.List(branchId), ct);
        return await ReadRequiredJsonAsync<List<PodDto>>(response, ct);
    }

    public async Task<PodDto?> GetPodByIdAsync(Guid id, CancellationToken ct = default)
    {
        var response = await _http.GetAsync(ApiRoutes.Pods.ById(id), ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        return await ReadRequiredJsonAsync<PodDto>(response, ct);
    }

    public async Task<PodDto> CreatePodAsync(CreatePodRequest request, CancellationToken ct = default)
    {
        var response = await _http.PostAsJsonAsync(ApiRoutes.Pods.Base, request, JsonOptions, ct);
        return await ReadRequiredJsonAsync<PodDto>(response, ct);
    }

    public async Task<PodDto> UpdatePodAsync(Guid id, UpdatePodRequest request, CancellationToken ct = default)
    {
        var response = await _http.PutAsJsonAsync(ApiRoutes.Pods.ById(id), request, JsonOptions, ct);
        return await ReadRequiredJsonAsync<PodDto>(response, ct);
    }

    public async Task DeletePodAsync(Guid id, CancellationToken ct = default)
    {
        var response = await _http.DeleteAsync(ApiRoutes.Pods.ById(id), ct);
        await EnsureSuccessAsync(response, ct);
    }

    public async Task<PodQrStateDto?> GetPodQrStateAsync(string qrSlug, CancellationToken ct = default)
    {
        var response = await _http.GetAsync(ApiRoutes.Pods.QrState(qrSlug), ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        return await ReadRequiredJsonAsync<PodQrStateDto>(response, ct);
    }

    public async Task<ExtensionRequestDto> CreateQrExtensionRequestAsync(
        string qrSlug,
        CreateExtensionRequestDto request,
        CancellationToken ct = default)
    {
        var response = await _http.PostAsJsonAsync(
            ApiRoutes.Pods.QrExtensionRequests(qrSlug),
            request,
            JsonOptions,
            ct);
        return await ReadRequiredJsonAsync<ExtensionRequestDto>(response, ct);
    }

    public async Task<ActiveSessionDto> StartSessionAsync(StartSessionRequest request, CancellationToken ct = default)
    {
        var response = await _http.PostAsJsonAsync(ApiRoutes.Sessions.Start, request, JsonOptions, ct);
        return await ReadRequiredJsonAsync<ActiveSessionDto>(response, ct);
    }

    public async Task<ActiveSessionDto> ExtendSessionAsync(
        Guid sessionId,
        ExtendSessionRequest request,
        CancellationToken ct = default)
    {
        var response = await _http.PostAsJsonAsync(ApiRoutes.Sessions.Extend(sessionId), request, JsonOptions, ct);
        return await ReadRequiredJsonAsync<ActiveSessionDto>(response, ct);
    }

    public async Task<ActiveSessionDto> EndSessionAsync(
        Guid sessionId,
        EndSessionRequest? request = null,
        CancellationToken ct = default)
    {
        var payload = request ?? new EndSessionRequest { Cancel = false };
        var response = await _http.PostAsJsonAsync(ApiRoutes.Sessions.End(sessionId), payload, JsonOptions, ct);
        return await ReadRequiredJsonAsync<ActiveSessionDto>(response, ct);
    }

    public async Task<List<ExtensionRequestDto>> GetExtensionRequestsAsync(
        string? branchId = null,
        CancellationToken ct = default)
    {
        var response = await _http.GetAsync(ApiRoutes.ExtensionRequests.List(branchId), ct);
        return await ReadRequiredJsonAsync<List<ExtensionRequestDto>>(response, ct);
    }

    public async Task<ExtensionRequestDto> ApproveExtensionRequestAsync(Guid id, CancellationToken ct = default)
    {
        var response = await _http.PostAsync(ApiRoutes.ExtensionRequests.Approve(id), null, ct);
        return await ReadRequiredJsonAsync<ExtensionRequestDto>(response, ct);
    }

    public async Task<ExtensionRequestDto> DeclineExtensionRequestAsync(Guid id, CancellationToken ct = default)
    {
        var response = await _http.PostAsync(ApiRoutes.ExtensionRequests.Decline(id), null, ct);
        return await ReadRequiredJsonAsync<ExtensionRequestDto>(response, ct);
    }

    public async Task<List<MenuItemDto>> GetMenuAsync(string? branchId = null, CancellationToken ct = default)
    {
        var response = await _http.GetAsync(ApiRoutes.Menu.List(branchId), ct);
        return await ReadRequiredJsonAsync<List<MenuItemDto>>(response, ct);
    }

    public async Task<List<PodOrderDto>> GetOrdersAsync(string? branchId = null, CancellationToken ct = default)
    {
        var response = await _http.GetAsync(ApiRoutes.Orders.List(branchId), ct);
        return await ReadRequiredJsonAsync<List<PodOrderDto>>(response, ct);
    }

    public async Task<PodOrderDto> CreateOrderAsync(CreateOrderRequest request, CancellationToken ct = default)
    {
        var response = await _http.PostAsJsonAsync(ApiRoutes.Orders.Base, request, JsonOptions, ct);
        return await ReadRequiredJsonAsync<PodOrderDto>(response, ct);
    }

    public async Task<PodOrderDto> UpdateOrderStatusAsync(
        Guid orderId,
        UpdateOrderStatusRequest request,
        CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(request, JsonOptions);
        using var message = new HttpRequestMessage(HttpMethod.Patch, ApiRoutes.Orders.UpdateStatus(orderId))
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

        var response = await _http.SendAsync(message, ct);
        return await ReadRequiredJsonAsync<PodOrderDto>(response, ct);
    }

    private static async Task<T> ReadRequiredJsonAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        await EnsureSuccessAsync(response, ct);
        var result = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
        if (result is null)
        {
            throw new InvalidOperationException($"Empty JSON response received for {typeof(T).Name}.");
        }

        return result;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string? errorMessage = null;
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!string.IsNullOrWhiteSpace(body))
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    if (doc.RootElement.TryGetProperty("error", out var errProp))
                    {
                        errorMessage = errProp.GetString();
                    }
                    else if (doc.RootElement.TryGetProperty("title", out var titleProp))
                    {
                        errorMessage = titleProp.GetString();
                    }
                }
                else
                {
                    errorMessage = body;
                }
            }
        }
        catch
        {
            // Ignore malformed error body and fall back to status code message.
        }

        throw new HttpRequestException(
            string.IsNullOrWhiteSpace(errorMessage)
                ? $"Request failed with status {(int)response.StatusCode} ({response.ReasonPhrase})."
                : errorMessage,
            null,
            response.StatusCode);
    }
}
