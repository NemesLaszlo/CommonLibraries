using CommonLibraries.Administration.Models.Status;

namespace CommonLibraries.Tests.Administration.Status;

/// <summary>The form of the values. Frontends read it.</summary>
public class StatusLineTests
{
    private static readonly DateTime noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

    [Test]
    [SetCulture("hu-HU")]
    public void Values_have_the_same_form_on_every_computer() => Assert.Multiple(() =>
    {
        assertLine(StatusLine.Text("Shop", "Mode", "test", StatusState.Warning), "test", StatusValueType.Text, StatusState.Warning);
        assertLine(StatusLine.Number("Shop", "Orders", -1234567), "-1234567", StatusValueType.Number, StatusState.None);
        assertLine(StatusLine.Time("Shop", "Last", noon), "2026-05-01T12:00:00.0000000Z", StatusValueType.Time, StatusState.None);
        assertLine(StatusLine.Time("Shop", "Last", noon.ToLocalTime()), "2026-05-01T12:00:00.0000000Z", StatusValueType.Time, StatusState.None);
        assertLine(StatusLine.Time("Shop", "Last", DateTime.SpecifyKind(noon, DateTimeKind.Unspecified)), "2026-05-01T12:00:00.0000000Z",
            StatusValueType.Time, StatusState.None);
        assertLine(StatusLine.Time("Shop", "Last", null, StatusState.Error), "", StatusValueType.Time, StatusState.Error);
        assertLine(StatusLine.Duration("Shop", "Up", TimeSpan.FromHours(25.5)), "91800", StatusValueType.Duration, StatusState.None);
        assertLine(StatusLine.YesNo("Shop", "Open", true, StatusState.Ok), "true", StatusValueType.YesNo, StatusState.Ok);
    });

    private static void assertLine(StatusLine line, string value, StatusValueType type, StatusState state)
    {
        Assert.That(line.Section, Is.EqualTo("Shop"));
        Assert.That((line.Value, line.Type, line.State), Is.EqualTo((value, type, state)), line.Name);
    }
}
