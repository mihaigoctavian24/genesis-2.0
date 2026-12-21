namespace Genesis.Scheduling.Derivation;

/// <summary>Shape of a derived series.</summary>
public enum SeriesPattern
{
    /// <summary>Every week of the period.</summary>
    Weekly = 0,

    /// <summary>Every other week; the mask domain lists the admissible parities.</summary>
    Biweekly = 1,

    /// <summary>An explicit or spread mask.</summary>
    Custom = 2,
}
