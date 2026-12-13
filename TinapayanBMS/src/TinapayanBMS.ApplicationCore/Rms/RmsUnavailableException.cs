using Tinapayan.Shared.Core.Rules;

namespace TinapayanBMS.ApplicationCore.Rms;

/// <summary>
/// TinapayanRMS's Recipe API couldn't be reached, didn't answer in time, wouldn't take the key, or answered with something
/// that isn't the Recipe API. The message says which, and what to check, for the screen to show as it is.
/// </summary>
public sealed class RmsUnavailableException : UnavailableException
{
    public RmsUnavailableException()
    {
    }

    public RmsUnavailableException(string message)
        : base(message)
    {
    }

    public RmsUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
