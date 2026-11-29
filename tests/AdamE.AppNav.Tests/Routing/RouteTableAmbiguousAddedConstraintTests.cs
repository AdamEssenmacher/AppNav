using System.Globalization;
using System.Text.RegularExpressions;
using AdamE.AppNav.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Routing;

// Which text a constraint added with AddConstraint accepts cannot be known, so Build treats it as overlapping every
// constraint. Two templates that rank equally and differ only in such constraints are rejected: with a path when one
// is known that both match, found among the samples the built-in constraints are compared with, and without one
// otherwise, naming the constraints instead.
public sealed class RouteTableAmbiguousAddedConstraintTests
{
    private const string Ambiguous = "rank equally and both match the path";
    private const string MayOverlap = "rank equally and could both match a path";
    private const string TreatedAsOverlapping = "treated as overlapping every constraint";
    private const string GeneralAdvice = "Keep them apart at a required position";
    private const string OptionalAdvice = "never keep templates apart";

    // The remedies that an added constraint makes useless, which a message must not offer where one is involved.
    private const string ConstraintRemedy = "constraints there that no text satisfies together";
    private const string AlternativesConstraintRemedy = "giving the alternatives constraints that no text satisfies";
    private const string LiteralForAlternatives = "keeping the alternatives apart with a different literal";

    // The added constraints of these tests: slug accepts the sample 0 and the sample a, any accepts every text, and
    // upper and shout accept no sample.
    private static readonly (string Name, Func<string, bool> IsSatisfiedBy)[] Added =
    [
        ("slug", IsSlug),
        ("any", _ => true),
        ("upper", value => value.Length > 0 && value.All(char.IsAsciiLetterUpper)),
        ("shout", value => value.Length > 1 && value[^1] == '!'),
    ];

    // A text the sample 0 or a stands for in a path both templates match: an added constraint beside a built-in one
    // that shares a sample with it, or with itself.
    [Theory]
    [InlineData("/p/{x:slug}", "/p/{y:int}", "/p/0")]
    [InlineData("/p/{x:slug}", "/p/{y:decimal}", "/p/0")]
    [InlineData("/p/{x:slug}", "/p/{y:alpha}", "/p/a")]
    [InlineData("/p/{x:any}", "/p/{y:guid}", "/p/00000000-0000-0000-0000-000000000000")]
    [InlineData("/p/{x:any}", "/p/{y:bool}", "/p/true")]
    [InlineData("/p/{x:slug}", "/p/{y:any}", "/p/0")]
    [InlineData("/p/{a:slug}/{b:int}", "/p/{c:SLUG}/{d:long}", "/p/0/0")]
    public void AnAddedConstraintThatSharesASampleIsRejectedWithAPathBothMatch(
        string first,
        string second,
        string path)
    {
        foreach ((string earlier, string later) in new[] { (first, second), (second, first) })
        {
            string message = BuildMessage(earlier, later);

            Assert.Contains(Ambiguous, message, StringComparison.Ordinal);
            Assert.Contains($"'{path}'", message, StringComparison.Ordinal);
            Assert.Contains(GeneralAdvice, message, StringComparison.Ordinal);
            Assert.Contains(TreatedAsOverlapping, message, StringComparison.Ordinal);
            Assert.DoesNotContain(ConstraintRemedy, message, StringComparison.Ordinal);
            AssertMatchesAlone(earlier, path);
            AssertMatchesAlone(later, path);
        }
    }

    // Without a sample both accept, no path is invented: the message names the two constraints instead, and why an
    // added constraint keeps no templates apart.
    [Theory]
    [InlineData("/p/{x:upper}", "/p/{y:shout}", "upper", "shout")]
    [InlineData("/p/{x:upper}", "/p/{y:int}", "upper", "int")]
    [InlineData("/p/{x:shout}", "/p/{y:guid}", "shout", "guid")]
    [InlineData("/p/{x:upper}", "/p/{y:slug}", "upper", "slug")]
    public void AddedConstraintsWithNoSampleInCommonAreRejectedWithoutAPath(
        string first,
        string second,
        string firstConstraint,
        string secondConstraint)
    {
        foreach ((string earlier, string later, string x, string y) in new[]
                 {
                     (first, second, firstConstraint, secondConstraint),
                     (second, first, secondConstraint, firstConstraint),
                 })
        {
            string message = BuildMessage(earlier, later);

            Assert.Contains(MayOverlap, message, StringComparison.Ordinal);
            Assert.DoesNotContain("the path", message, StringComparison.Ordinal);
            Assert.DoesNotContain("'/p'", message, StringComparison.Ordinal);
            Assert.Contains($"the constraints '{x}' and '{y}'", message, StringComparison.Ordinal);
            Assert.Contains(TreatedAsOverlapping, message, StringComparison.Ordinal);
            Assert.Contains(GeneralAdvice, message, StringComparison.Ordinal);
            Assert.DoesNotContain(ConstraintRemedy, message, StringComparison.Ordinal);
            Assert.DoesNotContain(OptionalAdvice, message, StringComparison.Ordinal);
            AssertInOrder(message, $"'{earlier}'", $"'{later}'");
        }
    }

    // An added constraint overlaps itself. Beside a position where the constraints differ, the first required position
    // where no text in common is known is the one named, whether the constraint has itself there or another.
    [Theory]
    [InlineData("/p/{a:upper}/{b:upper}", "/p/{c:upper}/{d:int}", "both have the constraint 'upper' at segment 2")]
    [InlineData("/p/{a:int}/{b:upper}", "/p/{c:long}/{d:upper}", "both have the constraint 'upper' at segment 3")]
    [InlineData("/p/{a:upper}/{b:shout}", "/p/{c:shout}/{d:shout}", "the constraints 'upper' and 'shout' at segment 2")]
    [InlineData("/p/{a:slug}/{b:upper}", "/p/{c:slug}/{d:int}", "the constraints 'upper' and 'int' at segment 3")]
    public void AnAddedConstraintWithItselfAtOnePositionAndAnotherAtAnotherIsRejected(
        string first,
        string second,
        string named)
    {
        string message = BuildMessage(first, second);

        Assert.Contains(MayOverlap, message, StringComparison.Ordinal);
        Assert.Contains(named, message, StringComparison.Ordinal);
        Assert.DoesNotContain("the path", message, StringComparison.Ordinal);
    }

    // The same constraint with itself and a common sample at one position, and two disjoint built-in constraints at
    // another, still keep the templates apart, as does a different literal.
    [Theory]
    [InlineData("/p/{a:slug}/{b:int}", "/p/{c:slug}/{d:alpha}")]
    [InlineData("/p/{a:upper}/{b:guid}", "/p/{c:shout}/{d:int}")]
    [InlineData("/p/{a:upper}/{b:bool}", "/p/{c:upper}/{d:long}")]
    [InlineData("/p/{a:upper}", "/q/{b:upper}")]
    [InlineData("/p/{a:any}/x", "/p/{b:int}/y")]
    public void ADisjointPairOrALiteralElsewhereStillKeepsTemplatesApart(string first, string second)
    {
        Assert.Equal(2, BuildTable(first, second).Definitions.Count);
        Assert.Equal(2, BuildTable(second, first).Definitions.Count);
    }

    // Optional parameters never keep templates apart, so when the required positions are the same, the advice for
    // optional parameters is given, with a path when the constraint there accepts a sample and without one otherwise.
    // It offers constraints for the alternatives only when their constraints are built in.
    [Fact]
    public void TheAdviceForOptionalParametersHoldsWithAddedConstraints()
    {
        string withPath = BuildMessage("/p/{a:slug}/{o:int?}", "/p/{b:SLUG}/{q:alpha?}");
        Assert.Contains(Ambiguous, withPath, StringComparison.Ordinal);
        Assert.Contains("'/p/0'", withPath, StringComparison.Ordinal);
        Assert.Contains(OptionalAdvice, withPath, StringComparison.Ordinal);
        Assert.Contains(AlternativesConstraintRemedy, withPath, StringComparison.Ordinal);
        Assert.DoesNotContain(GeneralAdvice, withPath, StringComparison.Ordinal);
        AssertMatchesAlone("/p/{a:slug}/{o:int?}", "/p/0");
        AssertMatchesAlone("/p/{b:SLUG}/{q:alpha?}", "/p/0");

        string withoutPath = BuildMessage("/p/{a:upper}/{o:int?}", "/p/{b:upper}/{q:alpha?}");
        Assert.Contains(MayOverlap, withoutPath, StringComparison.Ordinal);
        Assert.Contains("both have the constraint 'upper' at segment 2", withoutPath, StringComparison.Ordinal);
        Assert.Contains(OptionalAdvice, withoutPath, StringComparison.Ordinal);
        Assert.Contains(TreatedAsOverlapping, withoutPath, StringComparison.Ordinal);
        Assert.Contains(AlternativesConstraintRemedy, withoutPath, StringComparison.Ordinal);
        Assert.DoesNotContain(GeneralAdvice, withoutPath, StringComparison.Ordinal);
    }

    // Two added constraints on the alternatives, with a path made of the required segments: the advice keeps the
    // alternatives apart with a literal, not with constraints, and says why.
    [Theory]
    [InlineData("/p/{o:upper?}", "/p/{q:shout?}", "/p")]
    [InlineData("/p/{a:int}/{o:slug?}", "/p/{b:INT}/{q:any?}", "/p/0")]
    [InlineData("/{o:any?}", "/{q:upper?}", "/")]
    public void TheAdviceForOptionalAlternativesWithAddedConstraintsOffersALiteral(
        string first,
        string second,
        string path)
    {
        foreach ((string earlier, string later) in new[] { (first, second), (second, first) })
        {
            string message = BuildMessage(earlier, later);

            Assert.Contains(Ambiguous, message, StringComparison.Ordinal);
            Assert.Contains($"'{path}'", message, StringComparison.Ordinal);
            Assert.Contains(OptionalAdvice, message, StringComparison.Ordinal);
            Assert.Contains(LiteralForAlternatives, message, StringComparison.Ordinal);
            Assert.Contains(TreatedAsOverlapping, message, StringComparison.Ordinal);
            Assert.DoesNotContain(AlternativesConstraintRemedy, message, StringComparison.Ordinal);
            Assert.DoesNotContain(GeneralAdvice, message, StringComparison.Ordinal);
            AssertMatchesAlone(earlier, path);
            AssertMatchesAlone(later, path);
        }
    }

    // An added constraint overlaps both members of a group that the built-in constraints keep apart, so two earlier
    // templates conflict with it, and the earliest is the one reported, not the latest. Mapped in the order int, alpha,
    // added, with each of the earlier two in turn as the one mapped first.
    [Theory]
    [InlineData("int", "alpha", "/p/0")]
    [InlineData("alpha", "int", "/p/a")]
    public void TheEarliestTemplateAnAddedConstraintConflictsWithIsReported(
        string earliest,
        string between,
        string path)
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new RouteTableBuilder()
            .AddConstraint("any", _ => true)
            .Map($"/p/{{x:{earliest}}}", _ => new SettingsRoute())
            .Map($"/p/{{x:{between}}}", _ => new ProductRoute("p"))
            .Map("/p/{x:any}", _ => new FileRoute(null))
            .Build());

        Assert.Contains(Ambiguous, exception.Message, StringComparison.Ordinal);
        AssertInOrder(exception.Message, $"'/p/{{x:{earliest}}}'", "'/p/{x:any}'");
        AssertInOrder(exception.Message, $"'{nameof(SettingsRoute)}'", $"'{nameof(FileRoute)}'");
        Assert.DoesNotContain($"'/p/{{x:{between}}}'", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain($"'{nameof(ProductRoute)}'", exception.Message, StringComparison.Ordinal);
        Assert.Contains($"'{path}'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheEarliestTemplateIsReportedWhenNoPathIsKnown()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new RouteTableBuilder()
            .AddConstraint("upper", Added[2].IsSatisfiedBy)
            .Map("/p/{x:int}", _ => new SettingsRoute())
            .Map("/p/{x:alpha}", _ => new ProductRoute("p"))
            .Map("/p/{x:upper}", _ => new FileRoute(null))
            .Build());

        Assert.Contains(MayOverlap, exception.Message, StringComparison.Ordinal);
        AssertInOrder(exception.Message, "'/p/{x:int}'", "'/p/{x:upper}'");
        Assert.DoesNotContain("'/p/{x:alpha}'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("the constraints 'int' and 'upper'", exception.Message, StringComparison.Ordinal);
    }

    // The message without a path names the route types as the one with a path does.
    [Fact]
    public void SameNamedRouteTypesOfTwoNamespacesAreWrittenWithTheirNamespacesWhenNoPathIsKnown()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new RouteTableBuilder()
            .AddConstraint("upper", Added[2].IsSatisfiedBy)
            .Map("/p/{x:int}", _ => new Orders.DetailRoute())
            .Map("/p/{x:upper}", _ => new Catalog.DetailRoute())
            .Build());

        Assert.Contains(MayOverlap, exception.Message, StringComparison.Ordinal);
        AssertInOrder(exception.Message, $"'{RouteTypeNames.OrdersDetail}'", $"'{RouteTypeNames.CatalogDetail}'");
    }

    // Build asks the function about the samples the built-in constraints are compared with, and about nothing else.
    [Fact]
    public void BuildAsksTheFunctionOnlyAboutSamples()
    {
        var received = new HashSet<string>(StringComparer.Ordinal);
        RouteTableBuilder builder = new RouteTableBuilder()
            .AddConstraint("seen", value =>
            {
                received.Add(value);
                return false;
            })
            .Map("/p/{x:seen}", _ => new SettingsRoute())
            .Map("/p/{y:int}", _ => new SettingsRoute());

        Assert.Throws<InvalidOperationException>(builder.Build);
        Assert.Subset(
            new HashSet<string>(["0", "a", "true", "00000000-0000-0000-0000-000000000000"], StringComparer.Ordinal),
            received);
    }

    // A function that throws for text it does not expect, as a careless one that parses a number does. Which sample it
    // is asked about, and so what Build throws, does not depend on which template was mapped first: the function is
    // asked about the sample 'a' even when the constraint mapped earlier has already refused it.
    [Theory]
    [InlineData("/n/{x:odd}", "/n/{y:int}")]
    [InlineData("/n/{y:int}", "/n/{x:odd}")]
    public void AFunctionThatThrowsFailsBuildTheSameWayInEitherOrder(string earlier, string later)
    {
        RouteTableBuilder builder = new RouteTableBuilder()
            .AddConstraint("odd", value => long.Parse(value, CultureInfo.InvariantCulture) % 2 != 0)
            .Map(earlier, _ => new SettingsRoute())
            .Map(later, _ => new ProductRoute("p"));

        Assert.Throws<FormatException>(builder.Build);
    }

    // Each of two added constraints is asked about the same samples, in the same order, whichever was mapped first
    // and whatever the other answered, and asking stops at the first sample both accept. Build compares the pair more
    // than once, to find the conflict and to write its message, so everything the functions were asked is a whole
    // number of rounds, each exactly the one expected, and nothing else.
    [Theory]
    [InlineData("0", "a", new[] { "0", "a", "true", "00000000-0000-0000-0000-000000000000" })]
    [InlineData("a", "a", new[] { "0", "a" })]
    [InlineData("0", "0", new[] { "0" })]
    public void TwoAddedConstraintsAreAskedInTheSameOrderWhicheverWasMappedFirst(
        string firstAccepts,
        string secondAccepts,
        string[] samplesAsked)
    {
        string[] round = [.. samplesAsked.SelectMany(sample => new[] { $"first:{sample}", $"second:{sample}" })];
        var runs = new List<List<string>>();
        foreach ((string earlier, string later) in new[]
        {
            ("/n/{x:first}", "/n/{y:second}"),
            ("/n/{y:second}", "/n/{x:first}"),
        })
        {
            var asked = new List<string>();
            RouteTableBuilder builder = new RouteTableBuilder()
                .AddConstraint("first", value => Record(asked, "first", value) == firstAccepts)
                .AddConstraint("second", value => Record(asked, "second", value) == secondAccepts)
                .Map(earlier, _ => new SettingsRoute())
                .Map(later, _ => new ProductRoute("p"));

            Assert.Throws<InvalidOperationException>(builder.Build);

            Assert.NotEmpty(asked);
            Assert.Equal(0, asked.Count % round.Length);
            foreach (string[] chunk in asked.Chunk(round.Length))
                Assert.Equal(round, chunk);

            runs.Add(asked);
        }

        Assert.Equal(runs[0], runs[1]);
    }

    // A required position that keeps two templates apart without calling a function, two built-in constraints here,
    // settles the comparison before any function is asked, so a function that throws for a sample does not fail a
    // Build that needs no answer from it, in either order.
    [Theory]
    [InlineData("/n/{x:int}/{k:int}", "/n/{y:odd}/{k:alpha}")]
    [InlineData("/n/{y:odd}/{k:alpha}", "/n/{x:int}/{k:int}")]
    [InlineData("/n/{k:int}/{x:int}", "/n/{k:alpha}/{y:odd}")]
    [InlineData("/n/{x:odd}/{k:int}", "/n/{y:odd}/{k:alpha}")]
    public void APositionThatKeepsTemplatesApartIsFoundBeforeAnyFunctionIsAsked(string earlier, string later)
    {
        var asked = new List<string>();
        RouteTable table = new RouteTableBuilder()
            .AddConstraint("odd", value => IsOdd(Record(asked, "odd", value)))
            .Map(earlier, _ => new SettingsRoute())
            .Map(later, _ => new ProductRoute("p"))
            .Build();

        Assert.Empty(asked);
        Assert.Equal(2, table.Definitions.Count);
    }

    // The same holds for a pair declared disjoint at another position: the declaration is checked against the samples,
    // which asks its own two constraints, but the constraint at the other position is never asked.
    [Fact]
    public void ADeclaredPairElsewhereIsFoundBeforeAnyFunctionIsAsked()
    {
        var asked = new List<string>();
        new RouteTableBuilder()
            .AddConstraint("odd", value => IsOdd(Record(asked, "odd", value)))
            .AddConstraint("upper", Added[2].IsSatisfiedBy)
            .AddConstraint("shout", Added[3].IsSatisfiedBy)
            .DeclareDisjointConstraints("upper", "shout")
            .Map("/n/{x:int}/{k:upper}", _ => new SettingsRoute())
            .Map("/n/{y:odd}/{k:shout}", _ => new ProductRoute("p"))
            .Build();

        Assert.Empty(asked);
    }

    // A constraint that both templates have at a position is asked once about each sample, not once for each template.
    [Fact]
    public void AConstraintComparedWithItselfIsAskedOnceAboutEachSample()
    {
        var asked = new List<string>();
        RouteTableBuilder builder = new RouteTableBuilder()
            .AddConstraint("none", value => Record(asked, "none", value).Length < 0)
            .Map("/n/{x:none}/{k:int}", _ => new SettingsRoute())
            .Map("/n/{y:none}/{k:long}", _ => new ProductRoute("p"));

        Assert.Throws<InvalidOperationException>(builder.Build);

        Assert.Equal(
            ["none:0", "none:a", "none:true", "none:00000000-0000-0000-0000-000000000000"],
            asked);
    }

    // Throws for text that is not a number, as a careless function does.
    private static bool IsOdd(string value)
    {
        return long.Parse(value, CultureInfo.InvariantCulture) % 2 != 0;
    }

    private static string Record(List<string> asked, string name, string value)
    {
        asked.Add($"{name}:{value}");
        return value;
    }

    private static bool IsSlug(string value)
    {
        return value.Length > 0 && Regex.IsMatch(
            value,
            "^[a-z0-9-]+$",
            RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));
    }

    private static RouteTableBuilder Builder()
    {
        var builder = new RouteTableBuilder();
        foreach ((string name, Func<string, bool> isSatisfiedBy) in Added)
            builder.AddConstraint(name, isSatisfiedBy);

        return builder;
    }

    private static RouteTable BuildTable(params string[] templates)
    {
        RouteTableBuilder builder = Builder();
        foreach (string template in templates)
            builder.Map(template, _ => new SettingsRoute());

        return builder.Build();
    }

    private static string BuildMessage(string first, string second)
    {
        RouteTableBuilder builder = Builder()
            .Map(first, _ => new SettingsRoute())
            .Map(second, _ => new ProductRoute("p"));

        string message = Assert.Throws<InvalidOperationException>(builder.Build).Message;
        AssertInOrder(message, $"'{first}'", $"'{second}'");
        return message;
    }

    // The path the message gives matches the template in a table that holds only it, with the same constraints.
    private static void AssertMatchesAlone(string template, string path)
    {
        RouteTable alone = BuildTable(template);

        Assert.True(alone.Match(new Uri(path, UriKind.Relative)).IsSuccess, $"{template} against {path}");
        Assert.True(alone.Match(new Uri("https://example.com" + path)).IsSuccess, $"{template} against {path}");
    }

    private static void AssertInOrder(string message, string first, string second)
    {
        int firstIndex = message.IndexOf(first, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0, $"{first} is not in: {message}");
        Assert.True(
            message.IndexOf(second, firstIndex + first.Length, StringComparison.Ordinal) >= 0,
            $"{second} does not follow {first} in: {message}");
    }
}
