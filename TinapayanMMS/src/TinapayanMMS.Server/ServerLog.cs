namespace TinapayanMMS.Server;

/// <summary>What MMS Server writes to its log, as source-generated messages.</summary>
internal static partial class ServerLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "MMS Server is starting; its certificate's fingerprint is {Fingerprint}")]
    public static partial void Starting(ILogger logger, string fingerprint);

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied {Count} database updates: {Updates}")]
    public static partial void DatabaseUpdated(ILogger logger, int count, string updates);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Method} {Path} failed")]
    public static partial void RequestFailed(ILogger logger, Exception exception, string method, string path);
}
