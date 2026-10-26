using AgilePlanner.ApiService.Services;

namespace AgilePlanner.Tests;

/// <summary>
/// How a project key is derived and how a collision is resolved.
/// </summary>
/// <remarks>
/// These were private to ProjectService until the create dialog needed the same answer before
/// anything was created. That is the point worth defending: the dialog now PROMISES a key, so a
/// second implementation of these rules - in TypeScript, say - would eventually promise one the
/// server did not honour. There is one implementation, and this is what pins it.
/// </remarks>
public class ProjectKeysTests
{
    [Theory]
    [InlineData("Agile Planner", "AP")]
    [InlineData("My Great Big Project Name", "MGBP")] // at most four initials
    [InlineData("Checkout", "CHE")]                   // one word keeps its opening letters
    [InlineData("", ProjectKeys.Fallback)]
    [InlineData("!!! ???", ProjectKeys.Fallback)]     // nothing usable in it at all
    public void ANameBecomesInitialsOrItsOpeningLetters(string name, string expected)
    {
        Assert.Equal(expected, ProjectKeys.Derive(requested: null, name));
    }

    [Theory]
    [InlineData("agp", "AGP")]
    [InlineData("a-g p!", "AGP")]                     // punctuation and spaces are not key material
    [InlineData("abcdefghij", "ABCDEF")]              // capped
    public void ARequestedKeyIsSanitisedRatherThanRejected(string requested, string expected)
    {
        Assert.Equal(expected, ProjectKeys.Derive(requested, name: "Some Project"));
    }

    [Fact]
    public void ARequestedKeyWinsOverTheName()
    {
        Assert.Equal("ZZZ", ProjectKeys.Derive("zzz", "Agile Planner"));
    }

    [Fact]
    public void AFreeKeyIsLeftAlone()
    {
        Assert.Equal("AGP", ProjectKeys.NextAvailable("AGP", ["OTHER", "THING"]));
    }

    [Fact]
    public void ATakenKeyGetsTheFirstFreeNumber()
    {
        // It happens even when the key was typed by hand, which is why the create dialog shows
        // the key a project will actually get.
        Assert.Equal("AGP2", ProjectKeys.NextAvailable("AGP", ["AGP"]));
        Assert.Equal("AGP4", ProjectKeys.NextAvailable("AGP", ["AGP", "AGP2", "AGP3"]));
    }

    [Fact]
    public void KeysCollideRegardlessOfCase()
    {
        // They are displayed uppercase everywhere, so "agp" and "AGP" are the same key to anyone
        // reading a card ref.
        Assert.Equal("AGP2", ProjectKeys.NextAvailable("AGP", ["agp"]));
    }
}
