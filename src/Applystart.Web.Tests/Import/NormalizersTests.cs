using Applystart.Web.Features.Import;

namespace Applystart.Web.Tests.Import;

public class NormalizersTests
{
    [Theory]
    [InlineData(" a-1001 ", "A-1001")]
    [InlineData("A-1001", "A-1001")]
    [InlineData("  ", null)]
    public void CaseRef(string? input, string? expected) => Assert.Equal(expected, Normalizers.CaseRef(input));

    [Theory]
    [InlineData("S001", "S-001")]
    [InlineData("S-001", "S-001")]
    [InlineData("s-1", "S-001")]
    [InlineData("S-012", "S-012")]
    [InlineData(null, null)]
    public void StudentRef(string? input, string? expected) => Assert.Equal(expected, Normalizers.StudentRef(input));

    [Fact] public void Email_is_lowercased() => Assert.Equal("maya.sen@example.test", Normalizers.Email(" MAYA.SEN@EXAMPLE.TEST "));

    [Theory]
    [InlineData("Boston Univ.", "boston univ")]
    [InlineData("University of Michigan - Ann Arbor", "university of michigan ann arbor")]
    [InlineData("UW", "uw")]
    public void ProgramKey(string input, string expected) => Assert.Equal(expected, Normalizers.ProgramKey(input));

    [Theory]
    [InlineData("2027-01-09", 2027, 1, 9)]
    [InlineData("11 Jan 2027", 2027, 1, 11)]
    [InlineData("Apr 10, 2027", 2027, 4, 10)]
    [InlineData("Jan 22, 2027", 2027, 1, 22)]
    [InlineData("01/13/2027", 2027, 1, 13)]          // day > 12: only one valid reading
    [InlineData("13/01/2027", 2027, 1, 13)]
    [InlineData("2027-01-10 14:40", 2027, 1, 10)]
    [InlineData("14 Jan 2027 13:15", 2027, 1, 14)]
    public void Dates_with_one_valid_reading_parse(string input, int y, int m, int d) =>
        Assert.Equal(new DateOnly(y, m, d), Normalizers.ParseDate(input).Date);

    [Fact] public void Excel_date_cells_parse() => Assert.Equal(new DateOnly(2027, 3, 15), Normalizers.ParseDate(new DateTime(2027, 3, 15)).Date);

    [Theory]
    [InlineData("2027-02-30")]   // impossible date
    [InlineData("02/03/2027")]   // ambiguous: Feb 3 or Mar 2
    [InlineData("soon")]
    public void Invalid_or_ambiguous_dates_fail_rather_than_guess(string input)
    {
        var r = Normalizers.ParseDate(input);
        Assert.True(r.Failed);
        Assert.Null(r.Date);
    }

    [Fact] public void Empty_date_is_empty_not_a_failure() => Assert.True(Normalizers.ParseDate(null).IsEmpty);

    [Fact]
    public void Note_timestamps_are_utc_so_npgsql_accepts_them() =>
        Assert.Equal(TimeSpan.Zero, Normalizers.ParseDate("2027-01-10 14:40").Utc!.Value.Offset);

    [Fact]
    public void Documents_split_on_newlines() =>
        Assert.Equal(["A-1001.pdf", "A-1001-Transcript.pdf"], Normalizers.SplitFilenames("A-1001.pdf\nA-1001-Transcript.pdf"));
}
