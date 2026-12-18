using HospitalManagement.Data.DataModels;
using Xunit;

namespace HospitalManagement.Tests;

public sealed class EncounterTests
{
    private static readonly NoteInput Draft = new(7, 0, false, "History", "", "", "", null);

    [Fact]
    public void DraftCanBePartialButCannotBeEmptyOrOversized()
    {
        Draft.Validate(0, false);
        Assert.Throws<ArgumentException>(() => (Draft with { History = "  " }).Validate(0, false));
        Assert.Throws<ArgumentException>(() => (Draft with { Findings = new string('x', 4001) }).Validate(0, false));
    }

    [Fact]
    public void SigningRequiresHistoryAssessmentAndPlan()
    {
        var signed = Draft with { Sign = true, Assessment = "Review", Plan = "Follow-up" };
        signed.Validate(0, false);
        Assert.Throws<ArgumentException>(() => (signed with { History = "" }).Validate(0, false));
        Assert.Throws<ArgumentException>(() => (signed with { Plan = "" }).Validate(0, false));
        Assert.Throws<ArgumentException>(() => (signed with { Assessment = "" }).Validate(0, false));
    }

    [Fact]
    public void StaleRevisionsAndUnsignedAmendmentsAreRejected()
    {
        Assert.Throws<QueueConflictException>(() => Draft.Validate(1, false));
        var amended = Draft with { Revision = 2, Sign = true, Assessment = "Review", Plan = "Return" };
        Assert.Throws<ArgumentException>(() => amended.Validate(2, true));
        amended = amended with { AmendmentReason = "Updated follow-up" };
        amended.Validate(2, true);
        Assert.Throws<ArgumentException>(() => (amended with { Sign = false }).Validate(2, true));
    }
}
