using TheBook.Core.Bills;

namespace TheBook.Core.Tests.Bills;

public sealed class BillAllocationTypeTests
{
    [Theory]
    [InlineData(BillAllocationType.NewRef, "NewRef", "New Ref")]
    [InlineData(BillAllocationType.AgainstRef, "AgainstRef", "Against Ref")]
    [InlineData(BillAllocationType.OnAccount, "OnAccount", "On Account")]
    public void CodesAndLabels_RoundTrip(BillAllocationType type, string expectedCode, string expectedLabel)
    {
        Assert.Equal(expectedCode, BillAllocationTypeCodes.Code(type));
        Assert.Equal(expectedLabel, BillAllocationTypeCodes.DisplayLabel(type));
        Assert.True(BillAllocationTypeCodes.TryParseCode(expectedCode, out var parsed));
        Assert.Equal(type, parsed);
        Assert.Equal(type, BillAllocationTypeCodes.ParseCode(expectedCode));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("newref")]
    [InlineData("NEWREF")]
    [InlineData("Advance")]
    public void TryParseCode_IsCaseSensitiveAndRejectsUnknown(string? code)
    {
        Assert.False(BillAllocationTypeCodes.TryParseCode(code, out _));
    }

    [Fact]
    public void ParseCode_ThrowsOnUnknown_AndNull()
    {
        Assert.Throws<FormatException>(() => BillAllocationTypeCodes.ParseCode("new_ref"));
        Assert.Throws<ArgumentNullException>(() => BillAllocationTypeCodes.ParseCode(null!));
    }

    [Fact]
    public void UnknownEnum_ThrowsOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BillAllocationTypeCodes.Code((BillAllocationType)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => BillAllocationTypeCodes.DisplayLabel((BillAllocationType)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => BillAgeingBuckets.DisplayLabel((BillAgeingBucket)99));
    }

    [Theory]
    [InlineData(BillAgeingBucket.NotDue, "Not Due")]
    [InlineData(BillAgeingBucket.Days0To30, "0-30")]
    [InlineData(BillAgeingBucket.Days31To60, "31-60")]
    [InlineData(BillAgeingBucket.Days61To90, "61-90")]
    [InlineData(BillAgeingBucket.Over90Days, "90+")]
    public void AgeingBucketLabels_MatchDesign(BillAgeingBucket bucket, string expected)
    {
        Assert.Equal(expected, BillAgeingBuckets.DisplayLabel(bucket));
    }
}
