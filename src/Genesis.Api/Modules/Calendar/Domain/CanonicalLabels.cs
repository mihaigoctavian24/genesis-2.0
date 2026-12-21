namespace Genesis.Api.Modules.Calendar.Domain;

/// <summary>
/// The canonical Romanian texts stored in <c>delivery_period.label</c> and <c>planning_phase.name</c> (D-22). Sources:
/// the default periods <c>FULL</c>, <c>M1</c> and <c>M2</c> of SRS-CAL-04 and P08 §5.2 (Tabelul P08.16), labelled as in the
/// demo calendar (<c>Semestru întreg</c>, <c>Modulul 1</c>, <c>Modulul 2</c>); the phases 0 to 5 of SRS-CAL-08, UC-SG-01
/// step 6 and docs/05 §2, named as on the E2 and E2.1 screens. Translations come with the interface languages.
/// </summary>
internal static class CanonicalLabels
{
    private static readonly string[] Phases =
    [
        "Calendar & săli",
        "Date",
        "Cuplaje și ancore",
        "Generare",
        "Publicare",
        "Exploatare",
    ];

    /// <summary>The label of the default period <paramref name="code"/> (<c>FULL</c>, <c>M1</c> or <c>M2</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The code is not a default period.</exception>
    public static string Period(string code) => code switch
    {
        "FULL" => "Semestru întreg",
        "M1" => "Modulul 1",
        "M2" => "Modulul 2",
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Only FULL, M1 and M2 have a canonical label."),
    };

    /// <summary>The name of planning phase <paramref name="phaseNo"/> (0 to 5).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The phase is outside 0 to 5.</exception>
    public static string Phase(int phaseNo) =>
        phaseNo is >= 0 and < 6
            ? Phases[phaseNo]
            : throw new ArgumentOutOfRangeException(nameof(phaseNo), phaseNo, "Planning phases are numbered 0 to 5.");
}
