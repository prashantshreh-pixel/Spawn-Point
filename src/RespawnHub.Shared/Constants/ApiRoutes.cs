namespace RespawnHub.Shared.Constants;

public static class ApiRoutes
{
    public static class Pods
    {
        public const string Base = "/api/pods";
        public const string ByIdTemplate = "/api/pods/{id:guid}";
        public const string QrStateTemplate = "/api/pods/qr/{qrSlug}";
        public const string QrExtensionRequestsTemplate = "/api/pods/qr/{qrSlug}/extension-requests";

        public static string List(string? branchId = null) => AppendBranchQuery(Base, branchId);
        public static string ById(Guid id) => $"{Base}/{id:D}";
        public static string QrState(string qrSlug) => $"{Base}/qr/{Uri.EscapeDataString(qrSlug)}";
        public static string QrExtensionRequests(string qrSlug) => $"{Base}/qr/{Uri.EscapeDataString(qrSlug)}/extension-requests";
    }

    public static class Dashboard
    {
        public const string Base = "/api/dashboard";
        public static string Get(string? branchId = null) => AppendBranchQuery(Base, branchId);
    }

    public static class Sessions
    {
        public const string Base = "/api/sessions";
        public const string Start = "/api/sessions/start";
        public const string ExtendTemplate = "/api/sessions/{sessionId:guid}/extend";
        public const string EndTemplate = "/api/sessions/{sessionId:guid}/end";

        public static string Extend(Guid sessionId) => $"{Base}/{sessionId:D}/extend";
        public static string End(Guid sessionId) => $"{Base}/{sessionId:D}/end";
    }

    public static class ExtensionRequests
    {
        public const string Base = "/api/extension-requests";
        public const string ApproveTemplate = "/api/extension-requests/{id:guid}/approve";
        public const string DeclineTemplate = "/api/extension-requests/{id:guid}/decline";

        public static string List(string? branchId = null) => AppendBranchQuery(Base, branchId);
        public static string Approve(Guid id) => $"{Base}/{id:D}/approve";
        public static string Decline(Guid id) => $"{Base}/{id:D}/decline";
    }

    public static class Menu
    {
        public const string Base = "/api/menu";
        public static string List(string? branchId = null) => AppendBranchQuery(Base, branchId);
    }

    public static class Orders
    {
        public const string Base = "/api/orders";
        public const string UpdateStatusTemplate = "/api/orders/{orderId:guid}/status";

        public static string List(string? branchId = null) => AppendBranchQuery(Base, branchId);
        public static string UpdateStatus(Guid orderId) => $"{Base}/{orderId:D}/status";
    }

    public static string AppendBranchQuery(string baseUrl, string? branchId)
    {
        if (string.IsNullOrWhiteSpace(branchId) || branchId.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return baseUrl;
        }

        return $"{baseUrl}?branchId={Uri.EscapeDataString(branchId.Trim())}";
    }
}
