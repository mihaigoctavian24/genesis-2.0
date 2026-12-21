namespace Genesis.Scheduling.Derivation;

/// <summary>How the weeks of a component's series are chosen (P08 recurrence policy values).</summary>
public enum RecurrencePolicy
{
    /// <summary>Derived from the session count and the period (P10.1).</summary>
    Derived = 0,

    /// <summary>One weekly series on the whole period.</summary>
    Weekly = 1,

    /// <summary>One biweekly series.</summary>
    Biweekly = 2,

    /// <summary>One series on an explicit mask.</summary>
    Custom = 3,
}
