using Tinapayan.Shared.Core.Rules;

namespace TinapayanBMS.ApplicationCore.Sms;

/// <summary>
/// TinapayanSMS's Sales Order API couldn't be reached, didn't answer in time, wouldn't take the key, or answered with
/// something that isn't the Sales Order API. The message says which, and what to check, for the screen to show as it is.
/// </summary>
public sealed class SmsUnavailableException : UnavailableException
{
    public SmsUnavailableException()
    {
    }

    public SmsUnavailableException(string message)
        : base(message)
    {
    }

    public SmsUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
