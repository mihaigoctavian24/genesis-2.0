namespace Genesis.Scheduling.Derivation;

/// <summary>Fixed parity of the didactic weeks for a biweekly series (BR-09).</summary>
public enum ParityChoice
{
    /// <summary>No fixed parity.</summary>
    Free = 0,

    /// <summary>Odd didactic weeks 1, 3, 5...</summary>
    Odd = 1,

    /// <summary>Even didactic weeks 2, 4, 6...</summary>
    Even = 2,
}
