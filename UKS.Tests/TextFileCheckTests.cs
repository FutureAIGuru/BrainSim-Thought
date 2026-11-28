using UKSWeb;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// UKSWeb's check of an uploaded text file: brackets must balance, except inside quotes and comments,
/// and a comment (# or //) starts only where the UKS parser starts one: outside brackets and quotes.
/// </summary>
public class TextFileCheckTests
{
    [Theory]
    [InlineData("[a->is->b]")]
    [InlineData("# a comment with [ a bracket\n[a->is->b]")]
    [InlineData("[a->is->b] # trailing comment [")]
    [InlineData("[a->is->b] // trailing comment [")]
    [InlineData("[t:1->is->C#4]")]
    [InlineData("[a->is->\"quoted [\"]")]
    [InlineData("[[a->is->b]->because->[c->is->d]]")]
    public void AcceptsWellFormedFiles(string content) => Assert.Null(TextFileCheck.Problem(content));

    [Theory]
    [InlineData("[a->is->b", "The text file has unmatched quotes or brackets.")]
    [InlineData("a->is->b]", "The text file has unmatched brackets.")]
    [InlineData("[a->is->\"b]", "The text file has unmatched quotes or brackets.")]
    [InlineData("   ", "Choose a nonempty text file no larger than 1 MB.")]
    public void RejectsMalformedFiles(string content, string message) => Assert.Equal(message, TextFileCheck.Problem(content));

    [Fact]
    public void RejectsDeepNesting() =>
        Assert.Equal("The text file is nested too deeply.", TextFileCheck.Problem(new string('[', 65) + new string(']', 65)));

    [Fact]
    public void RejectsLongLines() =>
        Assert.Equal("A text-file line is too long.", TextFileCheck.Problem("[a->is->" + new string('b', 9000) + "]"));
}
