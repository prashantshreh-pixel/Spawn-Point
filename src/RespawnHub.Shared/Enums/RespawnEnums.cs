namespace RespawnHub.Shared.Enums;

public enum PodStatus
{
    Available = 0,
    Active = 1,
    EndingSoon = 2,
    Maintenance = 3
}

public enum ConsoleType
{
    PS5 = 0,
    XboxSeriesX = 1,
    NintendoSwitch = 2,
    GamingPC = 3
}

public enum SessionStatus
{
    Active = 0,
    Completed = 1,
    Cancelled = 2
}

public enum OrderStatus
{
    Pending = 0,
    Preparing = 1,
    Delivered = 2,
    Cancelled = 3
}

public enum ExtensionRequestStatus
{
    Pending = 0,
    Approved = 1,
    Declined = 2
}
