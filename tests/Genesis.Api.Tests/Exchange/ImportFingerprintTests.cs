using Genesis.Api.Modules.Exchange.Application;
using Genesis.Api.Modules.Exchange.Readers;

namespace Genesis.Api.Tests.Exchange;

/// <summary>SRS-DAT-06: the digest that tells a commit the data changed since the preview.</summary>
public sealed class ImportFingerprintTests
{
    private static readonly Guid Id = Guid.Parse("0190a6f2-0000-7000-8000-000000000001");

    private static string Of(params RowOutcome[] outcomes) =>
        ImportFingerprint.Compute(outcomes.Select((o, i) => (i + 2, "k", o)));

    [Fact]
    public void TheSameOutcomesGiveTheSameDigestWhateverTheOrderOfTheChanges()
    {
        var first = Of(RowOutcome.Updated(Id, [new ColumnChange("a", "1", "2"), new ColumnChange("b", "3", "4")]));
        var second = Of(RowOutcome.Updated(Id, [new ColumnChange("b", "3", "4"), new ColumnChange("a", "1", "2")]));

        second.Should().Be(first);
    }

    [Fact]
    public void ValuesThatContainTheSeparatorsCannotMakeTwoChangeSetsReadTheSame()
    {
        var one = Of(RowOutcome.Updated(Id, [new ColumnChange("a", "1", "2;b:3→4")]));
        var two = Of(RowOutcome.Updated(Id, [new ColumnChange("a", "1", "2"), new ColumnChange("b", "3", "4")]));

        one.Should().NotBe(two);
    }

    [Fact]
    public void ANullAndAnEmptyValueAreDifferent()
    {
        var empty = Of(RowOutcome.Updated(Id, [new ColumnChange("a", string.Empty, "x")]));
        var absent = Of(RowOutcome.Updated(Id, [new ColumnChange("a", null, "x")]));

        empty.Should().NotBe(absent);
    }

    [Fact]
    public void AnErrorRowIsDigestedByItsColumnsAndCodesNotItsMessages()
    {
        var first = Of(RowOutcome.Error(new RowIssue("a", ImportSeverity.Error, "x.code", "one message")));
        var second = Of(RowOutcome.Error(new RowIssue("a", ImportSeverity.Error, "x.code", "another message")));
        var other = Of(RowOutcome.Error(new RowIssue("a", ImportSeverity.Error, "y.code", "one message")));

        second.Should().Be(first);
        other.Should().NotBe(first);
    }
}
