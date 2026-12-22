namespace Genesis.Api.Modules.Exchange.Templates;

/// <summary>How the cells of a column are interpreted by the template and, later, by the row handlers.</summary>
internal enum ColumnType
{
    /// <summary>Free text, written to the template with a text number format.</summary>
    Text,

    /// <summary>A whole number, optionally bounded by <see cref="ColumnDefinition.Min"/> and <see cref="ColumnDefinition.Max"/>.</summary>
    Integer,

    /// <summary>One of <see cref="ColumnDefinition.AllowedValues"/>.</summary>
    Choice,

    /// <summary>A yes/no flag; the template lists the allowed answers.</summary>
    Flag,

    /// <summary>An e-mail address.</summary>
    Email,
}

/// <summary>One column of an import template: its key, its bilingual header and the facts the template and the validators share.</summary>
/// <param name="Key">Stable snake_case key; readers hand the cell values to the row handlers under this key.</param>
/// <param name="HeaderRo">Romanian header text.</param>
/// <param name="HeaderEn">English header text.</param>
/// <param name="Type">The interpretation of the cells.</param>
/// <param name="Required">Whether every data row must fill the column; a file without the column is refused.</param>
internal sealed record ColumnDefinition(string Key, string HeaderRo, string HeaderEn, ColumnType Type, bool Required)
{
    /// <summary>The closed set of accepted values of a <see cref="ColumnType.Choice"/> or <see cref="ColumnType.Flag"/> column.</summary>
    public IReadOnlyList<string> AllowedValues { get; init; } = [];

    /// <summary>The longest accepted text, or null when the column is not length-bound.</summary>
    public int? MaxLength { get; init; }

    /// <summary>The smallest accepted number of an <see cref="ColumnType.Integer"/> column.</summary>
    public int? Min { get; init; }

    /// <summary>The largest accepted number of an <see cref="ColumnType.Integer"/> column.</summary>
    public int? Max { get; init; }

    /// <summary>A short Romanian remark for the instruction sheet.</summary>
    public string? NoteRo { get; init; }

    /// <summary>A short English remark for the instruction sheet.</summary>
    public string? NoteEn { get; init; }

    /// <summary>The text of the header cell: Romanian and English joined by a slash, or one text when both are equal.</summary>
    public string BilingualHeader =>
        string.Equals(HeaderRo, HeaderEn, StringComparison.OrdinalIgnoreCase) ? HeaderRo : $"{HeaderRo} / {HeaderEn}";
}

/// <summary>The columns of one import kind.</summary>
/// <param name="Kind">The kind key of the import route (<see cref="ImportKinds"/>).</param>
/// <param name="TitleRo">Romanian title of the instruction sheet.</param>
/// <param name="TitleEn">English title of the instruction sheet.</param>
/// <param name="Columns">The columns in template order.</param>
internal sealed record TemplateDefinition(string Kind, string TitleRo, string TitleEn, IReadOnlyList<ColumnDefinition> Columns)
{
    /// <summary>The name of the data sheet; equals the kind key, so a file that carries several sheets is read from the right one.</summary>
    public string SheetName => Kind;
}

/// <summary>The kind keys of the import routes.</summary>
internal static class ImportKinds
{
    public const string Rooms = "rooms";

    public const string Teachers = "teachers";

    public const string Curricula = "curricula";

    public const string Courses = "courses";

    public const string Groups = "groups";

    public const string Users = "users";

    /// <summary>Every kind, in the order the templates are listed.</summary>
    public static IReadOnlyList<string> All { get; } = [Rooms, Teachers, Curricula, Courses, Groups, Users];
}
