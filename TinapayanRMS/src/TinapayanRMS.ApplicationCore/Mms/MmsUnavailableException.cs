using Tinapayan.Shared.Core.Rules;

namespace TinapayanRMS.ApplicationCore.Mms;

/// <summary>
/// MMS Server couldn't be reached, didn't answer in time, wouldn't take the key, or isn't set up here. The message says which,
/// and what to check, for the screen to show as it is.
/// </summary>
public class MmsUnavailableException : UnavailableException
{
    public MmsUnavailableException()
    {
    }

    public MmsUnavailableException(string message)
        : base(message)
    {
    }

    public MmsUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>What answered has a certificate this PC hasn't accepted: the first time, or since MMS Server's changed.</summary>
public sealed class UntrustedMmsException : MmsUnavailableException
{
    public UntrustedMmsException()
    {
    }

    public UntrustedMmsException(string message)
        : base(message)
    {
    }

    public UntrustedMmsException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public UntrustedMmsException(string fingerprint, bool changed)
        : base(changed
            ? "MMS Server's certificate is not the one this computer accepted. If MMS Server was set up again or moved to another computer, check the new fingerprint in Settings → TinapayanMMS. Otherwise, do not accept it."
            : "This computer has not accepted MMS Server's certificate yet. Check its fingerprint in Settings → TinapayanMMS.")
    {
        Fingerprint = fingerprint;
        Changed = changed;
    }

    /// <summary>The fingerprint it showed.</summary>
    public string Fingerprint { get; } = string.Empty;

    /// <summary>Whether this PC had accepted another before.</summary>
    public bool Changed { get; }
}
