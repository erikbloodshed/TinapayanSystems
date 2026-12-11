namespace TinapayanBMS.Domain.Enums;

/// <summary>QA's decision on an order referred to it because a high-risk product falls outside its limits (step 3).</summary>
public enum QaDecision
{
    /// <summary>Not referred, or not decided yet.</summary>
    None,
    Accept,
    AcceptWithConditions,
    Decline,
}
