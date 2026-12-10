namespace NetSeal.Core.Models;

public static class IpcCommands
{
    public const string CheckServiceState = "CHECK_STATUS";
    public const string GetAppSettingsKeyValue = "GET";
    public const string SetAppSettingsKeyValue = "SET";
    public const string UpdateCredentials = "UPDATE_CREDENTIALS";
    public const string RasConnect = "RAS_CONNECT";
    public const string RasDisconnect = "RAS_DISCONNECT";
}
